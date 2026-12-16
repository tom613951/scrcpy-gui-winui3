using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading.Tasks;
using ScrcpyGui.Models;

namespace ScrcpyGui.Services
{
    public class AdbService
    {
        public readonly record struct AdbShellResult(string Output, int ExitCode)
        {
            public bool IsSuccess =>
                ExitCode == 0 &&
                !Output.StartsWith("Error:", StringComparison.OrdinalIgnoreCase) &&
                !Output.StartsWith("Error running ADB command:", StringComparison.OrdinalIgnoreCase);
        }

        private readonly PathService _pathService;
        private readonly object _unicodeToolLock = new();
        private readonly HashSet<string> _unicodeToolReady = new(StringComparer.Ordinal);

        public AdbService(PathService pathService)
        {
            _pathService = pathService;
        }

        private async Task<string> RunAdbCommandAsync(int timeoutMs, params string[] arguments)
        {
            var result = await RunAdbCommandDetailedAsync(timeoutMs, arguments);
            return result.CombinedOutput;
        }

        public async Task<string> ExecuteCommandAsync(string arguments, int timeoutMs = 10000)
        {
            var argsList = ParseCommandLine(arguments);
            return await RunAdbCommandAsync(timeoutMs, argsList);
        }

        public static string[] ParseCommandLine(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) return Array.Empty<string>();

            var list = new List<string>();
            var current = new StringBuilder();
            bool inSingleQuote = false;
            bool inDoubleQuote = false;

            for (int i = 0; i < commandLine.Length; i++)
            {
                char c = commandLine[i];

                // Escaped quote: \" or \'
                if (c == '\\' && i + 1 < commandLine.Length && (commandLine[i + 1] == '"' || commandLine[i + 1] == '\''))
                {
                    current.Append(commandLine[i + 1]);
                    i++;
                    continue;
                }

                if (c == '\'' && !inDoubleQuote)
                {
                    inSingleQuote = !inSingleQuote;
                    continue;
                }

                if (c == '"' && !inSingleQuote)
                {
                    inDoubleQuote = !inDoubleQuote;
                    continue;
                }

                if (char.IsWhiteSpace(c) && !inSingleQuote && !inDoubleQuote)
                {
                    if (current.Length > 0)
                    {
                        list.Add(current.ToString());
                        current.Clear();
                    }
                    continue;
                }

                current.Append(c);
            }

            if (current.Length > 0)
            {
                list.Add(current.ToString());
            }

            return list.ToArray();
        }

        private async Task<AdbCommandResult> RunAdbCommandDetailedAsync(int timeoutMs, params string[] arguments)
        {
            if (!File.Exists(_pathService.AdbPath))
            {
                return AdbCommandResult.FromError(arguments, "Error: adb.exe not found.");
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = _pathService.AdbPath,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                foreach (var argument in arguments)
                {
                    startInfo.ArgumentList.Add(argument);
                }

                using var process = new Process
                {
                    StartInfo = startInfo
                };

                process.Start();

                var readOutputTask = process.StandardOutput.ReadToEndAsync();
                var readErrorTask = process.StandardError.ReadToEndAsync();

                try
                {
                    using var timeout = new System.Threading.CancellationTokenSource(timeoutMs);
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                        await process.WaitForExitAsync();
                    }
                    catch
                    {
                        // The process may have exited between the timeout and Kill().
                    }

                    var command = string.Join(" ", arguments.Select(QuoteForLog));
                    return AdbCommandResult.FromError(arguments, $"Error: adb command timed out after {timeoutMs / 1000.0:0.#}s: adb {command}");
                }

                var output = (await readOutputTask).Trim();
                var error = (await readErrorTask).Trim();
                return new AdbCommandResult(arguments, output, error, process.ExitCode);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error running ADB command: {ex.Message}");
                return AdbCommandResult.FromError(arguments, $"Error running ADB command: {ex.Message}");
            }
        }

        private static string QuoteForLog(string value)
        {
            return value.Any(char.IsWhiteSpace) ? $"\"{value.Replace("\"", "\\\"")}\"" : value;
        }

        public async Task<List<AdbDevice>> GetDevicesAsync()
        {
            var devices = new List<AdbDevice>();
            // Try query devices directly first for snappy UI response
            var result = await RunAdbCommandDetailedAsync(5000, "devices", "-l");
            if (IsRecoverableAdbFailure(result))
            {
                KillResidualProcesses();
                await Task.Delay(800);
                await StartServerWithRecoveryAsync();
                result = await RunAdbCommandDetailedAsync(8000, "devices", "-l");
            }

            var output = result.Stdout;

            if (string.IsNullOrEmpty(output) || IsAdbErrorOutput(output))
            {
                return devices;
            }

            var deviceTasks = new List<Task<AdbDevice?>>();
            foreach (var entry in AdbDeviceParser.Parse(output))
            {
                deviceTasks.Add(GetDeviceDetailsAsync(entry.Serial, entry.Status, entry.ListedModel));
            }

            var results = await Task.WhenAll(deviceTasks);
            foreach (var dev in results)
            {
                if (dev != null)
                {
                    if (!AdbDeviceParser.IsMdnsEndpoint(dev.Serial) && !IsNetworkSerial(dev.Serial))
                    {
                        dev.HardwareSerial = dev.Serial;
                    }

                    devices.Add(dev);
                }
            }

            if (devices.Any(d => AdbDeviceParser.IsMdnsEndpoint(d.Serial)))
            {
                var lookups = devices
                    .Where(d => d.IsAuthorized && IsNetworkSerial(d.Serial) && !AdbDeviceParser.IsMdnsEndpoint(d.Serial))
                    .Select(async d =>
                    {
                        var hardwareSerial = await TryGetHardwareSerialAsync(d.Serial);
                        if (!string.IsNullOrEmpty(hardwareSerial))
                        {
                            d.HardwareSerial = hardwareSerial;
                        }
                    });
                await Task.WhenAll(lookups);

                var redundantAliases = AdbDeviceParser.FindRedundantMdnsAliases(
                    devices.Select(d => new AdbEndpoint(d.Serial, d.Status, d.HardwareSerial)));
                if (redundantAliases.Count > 0)
                {
                    devices.RemoveAll(d => redundantAliases.Contains(d.Serial));
                }
            }

            return devices;
        }

        private static bool IsNetworkSerial(string serial)
        {
            return serial.Contains('.') || serial.Contains(':');
        }

        private async Task<string?> TryGetHardwareSerialAsync(string serial)
        {
            var result = await RunAdbCommandDetailedAsync(1500, "-s", serial, "shell", "getprop", "ro.serialno");
            if (result.ExitCode != 0 || IsAdbErrorOutput(result.Stdout))
            {
                return null;
            }

            var value = result.Stdout.Trim();
            return value.Length is > 0 and <= 128 && !value.Any(char.IsWhiteSpace) ? value : null;
        }

        private async Task<AdbDevice?> GetDeviceDetailsAsync(string serial, string status, string? listedModel)
        {
            var model = string.IsNullOrWhiteSpace(listedModel) ? null : listedModel.Replace('_', ' ');
            var device = new AdbDevice
            {
                Serial = serial,
                Model = model ?? GetDefaultModel(status),
                Status = status,
                ConnectionType = IsNetworkSerial(serial) ? "Wireless" : "USB"
            };

            if (status.Equals("device", StringComparison.OrdinalIgnoreCase) && model == null)
            {
                var modelResult = await RunAdbCommandDetailedAsync(1000, "-s", serial, "shell", "getprop", "ro.product.model");
                if (!string.IsNullOrEmpty(modelResult.Stdout) && !IsAdbErrorOutput(modelResult.Stdout))
                {
                    device.Model = modelResult.Stdout.Trim();
                }
            }

            return device;
        }

        private static string GetDefaultModel(string status)
        {
            return status.ToLowerInvariant() switch
            {
                "device" => "Android 设备",
                "unauthorized" => "未授权设备",
                "no permissions" => "无权限设备",
                "offline" => "离线设备",
                _ => "未知设备"
            };
        }

        private static bool IsAdbErrorOutput(string output)
        {
            return output.StartsWith("Error:", StringComparison.OrdinalIgnoreCase)
                || output.StartsWith("Error running ADB command:", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<string> CaptureScreenAsBase64Async(string serial)
        {
            if (!File.Exists(_pathService.AdbPath)) return string.Empty;

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = _pathService.AdbPath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                startInfo.ArgumentList.Add("-s");
                startInfo.ArgumentList.Add(serial);
                startInfo.ArgumentList.Add("exec-out");
                startInfo.ArgumentList.Add("screencap");
                startInfo.ArgumentList.Add("-p");

                using var process = new Process { StartInfo = startInfo };
                process.Start();

                using var timeout = new System.Threading.CancellationTokenSource(10000);
                using var ms = new MemoryStream();
                await process.StandardOutput.BaseStream.CopyToAsync(ms, timeout.Token);
                await process.WaitForExitAsync(timeout.Token);

                if (ms.Length > 100)
                {
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error capturing screen: {ex.Message}");
            }
            
            return string.Empty;
        }

        public async Task<(int width, int height)?> GetScreenResolutionAsync(string serial)
        {
            var result = await RunAdbCommandDetailedAsync(5000, "-s", serial, "shell", "wm", "size");
            var output = result.Stdout;
            if (string.IsNullOrWhiteSpace(output)) return null;

            var match = Regex.Match(output, @"size:\s*(\d+)x(\d+)", RegexOptions.IgnoreCase | RegexOptions.RightToLeft);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int width) && int.TryParse(match.Groups[2].Value, out int height))
            {
                return (width, height);
            }
            return null;
        }

        public async Task<bool> IsScreenOnAsync(string serial)
        {
            var result = await RunAdbCommandDetailedAsync(3000, "-s", serial, "shell", "dumpsys", "power");
            var output = result.Stdout;
            if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            {
                return false;
            }

            var wakefulness = Regex.Match(output, @"mWakefulness=(\w+)");
            if (wakefulness.Success)
            {
                var state = wakefulness.Groups[1].Value;
                if (state.Equals("Asleep", StringComparison.OrdinalIgnoreCase) ||
                    state.Equals("Dozing", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            if (Regex.IsMatch(output, @"mScreenOn=false") ||
                Regex.IsMatch(output, @"mInteractive=false"))
            {
                return false;
            }

            return true;
        }

        public async Task WakeScreenAsync(string serial)
        {
            await RunAdbCommandDetailedAsync(3000, "-s", serial, "shell", "input", "keyevent", "KEYCODE_WAKEUP");
            await RunAdbCommandDetailedAsync(3000, "-s", serial, "shell", "wm", "dismiss-keyguard");
        }

        public async Task<bool> IsKeyguardLockedAsync(string serial)
        {
            var result = await RunAdbCommandDetailedAsync(3000, "-s", serial, "shell", "dumpsys", "window");
            var output = result.Stdout;
            if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            {
                // Unknown state is treated as locked, so callers never assume an
                // unlock succeeded just because dumpsys failed.
                return true;
            }

            return Regex.IsMatch(output, @"mDreamingLockscreen=true") ||
                   Regex.IsMatch(output, @"mShowingLockscreen=true") ||
                   Regex.IsMatch(output, @"isKeyguardShowing=true");
        }

        public async Task<bool> TryUnlockDeviceAsync(string serial, string? credential)
        {
            await RunShellAsync(serial, "input", "keyevent", "KEYCODE_WAKEUP");
            await RunShellAsync(serial, "wm", "dismiss-keyguard");
            await Task.Delay(400);
            if (!await IsKeyguardLockedAsync(serial))
            {
                return true;
            }

            var resolution = await GetScreenResolutionAsync(serial);
            var width = resolution?.width ?? 1080;
            var height = resolution?.height ?? 2400;
            var centerX = (width / 2).ToString();
            var startY = (int)(height * 0.9);
            var endY = (int)(height * 0.2);
            await RunShellAsync(
                serial,
                "input", "swipe",
                centerX, startY.ToString(), centerX, endY.ToString(), "150");
            await Task.Delay(600);

            if (!await IsKeyguardLockedAsync(serial))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(credential))
            {
                return false;
            }

            if (!RpaActionSafety.ContainsNonAscii(credential) &&
                RpaActionSafety.TryPrepareInputText(credential, out var asciiQuoted, out _))
            {
                await RunShellAsync(serial, "input", "text", asciiQuoted);
            }
            else
            {
                await InputTextAsync(serial, credential);
            }
            await RunShellAsync(serial, "input", "keyevent", "KEYCODE_ENTER");
            await Task.Delay(1800);
            return !await IsKeyguardLockedAsync(serial);
        }

        public async Task<AdbUiSnapshot?> DumpUiAsync(string serial)
        {
            var remotePath = $"/data/local/tmp/scrcpy_ui_{DateTime.Now:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.xml";
            var dumped = false;
            for (var attempt = 0; attempt < 2 && !dumped; attempt++)
            {
                var dump = await RunAdbCommandDetailedAsync(
                    12000,
                    "-s", serial,
                    "shell", "uiautomator", "dump", remotePath);
                var dumpOutput = dump.CombinedOutput;
                dumped = dump.ExitCode == 0 &&
                         dumpOutput.Contains("dumped", StringComparison.OrdinalIgnoreCase) &&
                         !dumpOutput.Contains("ERROR:", StringComparison.OrdinalIgnoreCase);
                if (!dumped && attempt == 0)
                {
                    await Task.Delay(500);
                }
            }

            if (!dumped)
            {
                await RunAdbCommandDetailedAsync(3000, "-s", serial, "shell", "rm", "-f", remotePath);
                return null;
            }

            var read = await RunAdbCommandDetailedAsync(8000, "-s", serial, "exec-out", "cat", remotePath);
            await RunAdbCommandDetailedAsync(3000, "-s", serial, "shell", "rm", "-f", remotePath);
            if (read.ExitCode != 0 || string.IsNullOrWhiteSpace(read.Stdout) ||
                read.Stdout.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return AdbUiParser.Parse(read.Stdout);
        }

        public async Task<AdbShellResult> RunShellAsync(string serial, params string[] arguments)
        {
            if (string.IsNullOrWhiteSpace(serial))
            {
                return new AdbShellResult("Error: device serial is empty.", -1);
            }

            var fullArguments = new List<string> { "-s", serial, "shell" };
            fullArguments.AddRange(arguments);
            var result = await RunAdbCommandDetailedAsync(6000, fullArguments.ToArray());
            return new AdbShellResult(result.CombinedOutput, result.ExitCode ?? -1);
        }

        public Task<AdbShellResult> TapAsync(string serial, int x, int y)
        {
            return RunShellAsync(serial, "input", "tap", x.ToString(), y.ToString());
        }

        public Task<AdbShellResult> SwipeAsync(string serial, int x1, int y1, int x2, int y2)
        {
            return RunShellAsync(
                serial,
                "input", "swipe",
                x1.ToString(), y1.ToString(), x2.ToString(), y2.ToString());
        }

        public Task<AdbShellResult> KeyEventAsync(string serial, string key)
        {
            if (!RpaActionSafety.IsValidKeyEvent(key))
            {
                return Task.FromResult(new AdbShellResult($"Error: invalid key event '{key}'.", -1));
            }

            return RunShellAsync(serial, "input", "keyevent", RpaActionSafety.NormalizeKeyEvent(key));
        }

        public Task<AdbShellResult> InputTextAsync(string serial, string text)
        {
            if (!RpaActionSafety.TryQuoteUnicodeText(text, out var unicodeQuoted, out var quoteError))
            {
                return Task.FromResult(new AdbShellResult($"Error: {quoteError}.", -1));
            }

            return InputUnicodeTextAsync(serial, text, unicodeQuoted);
        }

        private async Task<AdbShellResult> InputUnicodeTextAsync(
            string serial,
            string text,
            string quoted)
        {
            string? unicodeError = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var tool = await EnsureUnicodeToolAsync(serial, force: attempt > 0);
                if (!tool.Success)
                {
                    unicodeError = tool.Error;
                    break;
                }

                var result = await RunUnicodeInputAsync(serial, quoted);
                if (IsUnicodeInputSuccess(result))
                {
                    return result;
                }

                unicodeError = $"yadb failed: exit {result.ExitCode}, output: {result.Output.Trim()}";
                InvalidateUnicodeTool(serial);
            }

            if (RpaActionSafety.ContainsNonAscii(text))
            {
                return new AdbShellResult(
                    $"Error: Unicode input failed. {unicodeError}",
                    -1);
            }

            if (!RpaActionSafety.TryPrepareInputText(text, out var asciiQuoted, out var asciiError))
            {
                return new AdbShellResult($"Error: {asciiError}.", -1);
            }

            return await RunShellAsync(serial, "input", "text", asciiQuoted);
        }

        private Task<AdbShellResult> RunUnicodeInputAsync(string serial, string quoted)
        {
            return RunShellAsync(
                serial,
                "app_process",
                "-Djava.class.path=/data/local/tmp/yadb",
                "/data/local/tmp",
                "com.ysbing.yadb.Main",
                "-keyboard",
                quoted);
        }

        private static bool IsUnicodeInputSuccess(AdbShellResult result)
        {
            return result.ExitCode == 0 &&
                   !result.Output.Contains("MainException", StringComparison.OrdinalIgnoreCase) &&
                   !result.Output.Contains("Exception:", StringComparison.OrdinalIgnoreCase) &&
                   !result.Output.Contains("Copy text:false", StringComparison.OrdinalIgnoreCase);
        }

        private void InvalidateUnicodeTool(string serial)
        {
            lock (_unicodeToolLock)
            {
                _unicodeToolReady.Remove(serial);
            }
        }

        private async Task<(bool Success, string Error)> EnsureUnicodeToolAsync(string serial, bool force)
        {
            lock (_unicodeToolLock)
            {
                if (!force && _unicodeToolReady.Contains(serial))
                {
                    return (true, string.Empty);
                }
            }

            var localPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Tools", "yadb");
            if (!File.Exists(localPath))
            {
                return (false, $"Unicode input helper not found: {localPath}");
            }

            var push = await RunAdbCommandDetailedAsync(
                15000,
                "-s", serial,
                "push", localPath, "/data/local/tmp/yadb");
            if (push.ExitCode != 0 || IsAdbErrorOutput(push.Stdout))
            {
                return (false, $"adb push yadb failed: {push.CombinedOutput.Trim()}");
            }

            lock (_unicodeToolLock)
            {
                _unicodeToolReady.Add(serial);
            }
            return (true, string.Empty);
        }

        private sealed class AdbCommandResult
        {
            public AdbCommandResult(string[] arguments, string stdout, string stderr, int? exitCode)
            {
                Arguments = arguments;
                Stdout = stdout;
                Stderr = stderr;
                ExitCode = exitCode;
            }

            public string[] Arguments { get; }
            public string Stdout { get; }
            public string Stderr { get; }
            public int? ExitCode { get; }

            public string CombinedOutput
            {
                get
                {
                    if (string.IsNullOrWhiteSpace(Stderr))
                    {
                        return Stdout;
                    }

                    if (string.IsNullOrWhiteSpace(Stdout))
                    {
                        return Stderr;
                    }

                    return $"{Stdout}{Environment.NewLine}{Stderr}";
                }
            }

            public static AdbCommandResult FromError(string[] arguments, string error)
            {
                return new AdbCommandResult(arguments, string.Empty, error, null);
            }
        }

        public async Task<string> ConnectWirelessAsync(string ipAddress, int port = 5555)
        {
            var output = await RunAdbCommandAsync(5000, "connect", $"{ipAddress}:{port}");
            return output.Trim();
        }

        public async Task<string> PairWirelessAsync(string ipAddress, int port, string pairingCode)
        {
            var output = await RunAdbCommandAsync(5000, "pair", $"{ipAddress}:{port}", pairingCode);
            return output.Trim();
        }

        public async Task<string> KillServerAsync()
        {
            return await RunAdbCommandAsync(5000, "kill-server");
        }

        public async Task StopServerAsync()
        {
            await RunAdbCommandDetailedAsync(5000, "kill-server");
            KillResidualProcesses();
        }

        public void KillResidualProcesses()
        {
            if (string.IsNullOrWhiteSpace(_pathService.AdbPath))
            {
                return;
            }

            string configuredAdbPath;
            try
            {
                configuredAdbPath = Path.GetFullPath(_pathService.AdbPath);
            }
            catch
            {
                return;
            }

            foreach (var process in Process.GetProcessesByName("adb"))
            {
                try
                {
                    string? processPath = null;
                    try
                    {
                        processPath = process.MainModule?.FileName;
                    }
                    catch
                    {
                        // Ignore permission/architecture mismatches
                    }

                    if (processPath != null && !string.Equals(processPath, configuredAdbPath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(2000);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to kill residual adb process: {ex.Message}");
                }
                finally
                {
                    process.Dispose();
                }
            }
        }

        public async Task<string> StartServerAsync()
        {
            var result = await StartServerWithRecoveryAsync();
            return result.CombinedOutput;
        }

        private async Task<AdbCommandResult> StartServerWithRecoveryAsync()
        {
            var result = await RunAdbCommandDetailedAsync(12000, "start-server");
            if (!IsRecoverableAdbFailure(result))
            {
                return result;
            }

            KillResidualProcesses();
            await Task.Delay(1500);

            return await RunAdbCommandDetailedAsync(12000, "start-server");
        }

        private static bool IsRecoverableAdbFailure(AdbCommandResult result)
        {
            var output = result.CombinedOutput;
            return result.ExitCode != 0
                || output.Contains("timed out", StringComparison.OrdinalIgnoreCase)
                || output.Contains("failed to read response from server", StringComparison.OrdinalIgnoreCase)
                || output.Contains("protocol fault", StringComparison.OrdinalIgnoreCase)
                || output.Contains("connection reset", StringComparison.OrdinalIgnoreCase)
                || output.Contains("cannot connect to daemon", StringComparison.OrdinalIgnoreCase)
                || output.Contains("failed to start daemon", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<string> PushFileAsync(string serial, string localFilePath, string remotePath = "/sdcard/Download/")
        {
            // Increase timeout for file transfers (e.g., 60 seconds)
            return await RunAdbCommandAsync(60000, "-s", serial, "push", localFilePath, remotePath);
        }

        public async Task<string> InstallApkAsync(string serial, string apkFilePath)
        {
            // Increase timeout for apk installation, support reinstall with -r
            return await RunAdbCommandAsync(60000, "-s", serial, "install", "-r", apkFilePath);
        }

        public async Task<string> GetAdbVersionAsync()
        {
            var result = await RunAdbCommandDetailedAsync(3000, "version");
            return result.Stdout;
        }
    }
}
