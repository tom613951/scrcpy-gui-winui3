using System.Diagnostics;
using System.Text.Json;
using ScrcpyGui.Models;
using ScrcpyGui.Services;

internal static class Program
{
    private static int _passed;
    private static readonly List<string> Failures = new();

    private static int Main(string[] args)
    {
        // When launched by a quoting check, echo exactly what .NET parsed.
        if (args.Length > 0)
        {
            Console.WriteLine(JsonSerializer.Serialize(args));
            return 0;
        }

        Run("default mirror arguments", () =>
        {
            var settings = new ScrcpySettings();
            var arguments = settings.GetArguments("ABC123");
            Check(arguments.Contains("-s \"ABC123\""), "serial is forwarded");
            Check(arguments.Contains("--hwdec=auto"), "default hardware decoding is preserved");
            Check(!arguments.Contains("--vd-name"), "empty virtual display name is omitted");
        });

        Run("desktop mode emits v5.1 --vd-name only when valid", () =>
        {
            var settings = new ScrcpySettings { SessionMode = "desktop" };
            var withoutName = settings.GetArguments("SERIAL");
            Check(withoutName.Contains("--new-display=1920x1080/420"), "virtual display size/dpi");
            Check(!withoutName.Contains("--vd-name"), "blank name keeps scrcpy default");

            settings.VdName = "  Work-Desk_01  ";
            var withName = settings.GetArguments("SERIAL");
            Check(withName.Contains("\"--vd-name=Work-Desk_01\""), "name is trimmed and quoted as one argument");
            Check(ScrcpySettings.IsValidVirtualDisplayName("工作屏"), "Unicode names are allowed by scrcpy");
            Check(new ScrcpySettings { SessionMode = "Desktop" }.GetArguments("SERIAL").Contains("--new-display"),
                "legacy mixed-case session mode still works");
        });

        Run("v5.1 server-forbidden characters are rejected for vd-name", () =>
        {
            Check(ScrcpySettings.IsValidVirtualDisplayName("Work-Desk_01"), "letters, digits, hyphen, underscore");
            Check(ScrcpySettings.IsValidVirtualDisplayName("工作屏"), "non-ASCII names are not in the forbidden set");

            const string forbidden = " ;'\"*$?&`#\\|<>[]{}()!~\r\n";
            foreach (var c in forbidden)
            {
                Check(!ScrcpySettings.IsValidVirtualDisplayName("Desk" + c + "Name"), $"U+{(int)c:X4} must be rejected");
            }

            var settings = new ScrcpySettings { SessionMode = "desktop", VdName = "Work Desk" };
            Check(!settings.GetArguments("SERIAL").Contains("--vd-name"), "invalid name falls back to scrcpy default instead of failing");
        });

        Run("--vd-name survives Windows command-line parsing", () =>
        {
            var settings = new ScrcpySettings
            {
                SessionMode = "desktop",
                VdName = "工作屏_A-1"
            };
            var parsed = LaunchAndEcho(settings.GetArguments("SERIAL"));
            var expected = "--vd-name=工作屏_A-1";
            Check(parsed.Contains(expected), $"exact argument parsed, got: {string.Join(" | ", parsed)}");
        });

        Run("QuoteArgument round-trips Windows special characters", () =>
        {
            const string tricky = "My \"Desk\" \\ Test\\";
            var parsed = LaunchAndEcho("--probe " + ScrcpySettings.QuoteArgument(tricky));
            Check(parsed.Length == 2 && parsed[0] == "--probe" && parsed[1] == tricky,
                $"got: {string.Join(" | ", parsed)}");
        });

        Run("vd-name is suppressed outside desktop mode", () =>
        {
            var camera = new ScrcpySettings { SessionMode = "camera", VdName = "CameraShouldNotGetIt" };
            Check(!camera.GetArguments("SERIAL").Contains("--vd-name"), "camera mode rejects --vd-name upstream");

            var mirror = new ScrcpySettings { SessionMode = "mirror", VdName = "MirrorShouldNotGetIt" };
            Check(!mirror.GetArguments("SERIAL").Contains("--vd-name"), "mirror mode without new display omits it");

            var otg = new ScrcpySettings { OtgMode = true, VdName = "OtgShouldNotGetIt" };
            Check(!otg.GetArguments("SERIAL").Contains("--vd-name"), "OTG mode omits video options");
        });

        Run("desktop mode supports UHID, camera mode suppresses it", () =>
        {
            var desktop = new ScrcpySettings { SessionMode = "desktop", HidKeyboard = true, HidMouse = true };
            var desktopArgs = desktop.GetArguments("SERIAL");
            Check(desktopArgs.Contains("--keyboard=uhid") && desktopArgs.Contains("--mouse=uhid"), "desktop display supports UHID");

            var camera = new ScrcpySettings { SessionMode = "camera", HidKeyboard = true, HidMouse = true };
            var cameraArgs = camera.GetArguments("SERIAL");
            Check(!cameraArgs.Contains("--keyboard=uhid") && !cameraArgs.Contains("--mouse=uhid"), "camera disables input forwarding");
        });

        Run("background color is general and validated", () =>
        {
            Check(ScrcpySettings.IsValidHexColor("#222222"), "6-digit with #");
            Check(ScrcpySettings.IsValidHexColor("abc"), "3-digit without #");
            Check(!ScrcpySettings.IsValidHexColor("red"), "named colors are rejected");
            Check(!ScrcpySettings.IsValidHexColor("12345"), "5 digits are rejected");

            var settings = new ScrcpySettings { SessionMode = "mirror", BackgroundColor = " #123456 " };
            Check(settings.GetArguments("SERIAL").Contains("--background-color=#123456"), "valid color applies to mirror mode");
            settings.BackgroundColor = "#12";
            Check(!settings.GetArguments("SERIAL").Contains("--background-color"), "invalid color is not emitted");
        });

        Run("codec is normalized and restricted to scrcpy values", () =>
        {
            var settings = new ScrcpySettings { Codec = " H265 " };
            Check(settings.GetArguments("SERIAL").Contains("--video-codec=h265"), "trim + lowercase");
            settings.Codec = "h264;calc";
            Check(!settings.GetArguments("SERIAL").Contains("--video-codec"), "unsupported value is ignored");
        });

        Run("recording format extension", () =>
        {
            var settings = new ScrcpySettings { RecordScreen = true, RecordFormat = "mkv" };
            var arguments = settings.GetArguments("SERIAL");
            Check(arguments.Contains("--record \"") && arguments.Contains(".mkv\""), "mkv extension");
            settings.RecordFormat = "something-else";
            Check(settings.GetArguments("SERIAL").Contains(".mp4\""), "unknown format falls back to mp4");
        });

        Run("ADB no permissions state (tab)", () =>
        {
            var output = "List of devices attached\n" +
                "0123456789abcdef\tno permissions (missing udev rules? user is in the plugdev group); see " +
                "[http://developer.android.com/tools/device.html] usb:1-4 transport_id:3\n";
            var devices = AdbDeviceParser.Parse(output);
            Check(devices.Count == 1, "one device parsed");
            Check(devices[0].Serial == "0123456789abcdef", "serial");
            Check(devices[0].Status == "no permissions", "two-word state preserved");
            Check(devices[0].ListedModel == null, "no model");
        });

        Run("ADB no permissions state (spaces and semicolon)", () =>
        {
            var spaces = AdbDeviceParser.Parse(
                "List of devices attached\n" +
                "0123456789abcdef       no permissions (missing udev rules? user is in the plugdev group); see " +
                "[http://developer.android.com/tools/device.html] usb:1-4 transport_id:3\n");
            Check(spaces.Count == 1 && spaces[0].Status == "no permissions", "spaces variant");

            var semicolon = AdbDeviceParser.Parse(
                "List of devices attached\n" +
                "0123456789abcdef       no permissions; see [http://developer.android.com/tools/device.html] usb:1-4 transport_id:3\n");
            Check(semicolon.Count == 1 && semicolon[0].Serial == "0123456789abcdef" &&
                  semicolon[0].Status == "no permissions", "semicolon variant");
        });

        Run("ADB serial containing 'no permissions' is not misparsed", () =>
        {
            var output = "List of devices attached\n" +
                "adb-no permissions (2)._adb-tls-connect._tcp device model:Pixel_10_Pro transport_id:3\n" +
                "0123456789abcdef permissions\nno permissions\n";
            var devices = AdbDeviceParser.Parse(output);
            Check(devices.Count == 1, "only valid device");
            Check(devices[0].Serial == "adb-no permissions (2)._adb-tls-connect._tcp", "serial with spaces");
            Check(devices[0].Status == "device", "state");
            Check(devices[0].ListedModel == "Pixel_10_Pro", "model");
        });

        Run("ADB serial with spaces and normal statuses", () =>
        {
            var output = "List of devices attached\r\n" +
                "adb-0123456789AB-CDdefg (2)._adb-tls-connect._tcp device product:blazer model:Pixel_10_Pro device:blazer transport_id:3\r\n" +
                "12345678               device 3-1 product:manet model:23117RK66C device:manet transport_id:2\r\n" +
                "emulator-5554          unauthorized transport_id:4\r\n" +
                "192.168.1.50:5555      offline transport_id:5\r\n";
            var devices = AdbDeviceParser.Parse(output);
            Check(devices.Count == 4, $"four devices, got {devices.Count}");
            Check(devices[0].Serial == "adb-0123456789AB-CDdefg (2)._adb-tls-connect._tcp" && devices[0].ListedModel == "Pixel_10_Pro", "first");
            Check(devices[1].Serial == "12345678" && devices[1].Status == "device" && devices[1].ListedModel == "23117RK66C", "second");
            Check(devices[2].Status == "unauthorized", "unauthorized");
            Check(devices[3].Serial == "192.168.1.50:5555" && devices[3].Status == "offline", "wireless offline");
        });

        Run("ADB output noise and missing header", () =>
        {
            Check(AdbDeviceParser.Parse("").Count == 0, "empty");
            Check(AdbDeviceParser.Parse("0123456789abcdef\tdevice model:Pixel\n").Count == 0, "missing header is ignored");

            var noisy = AdbDeviceParser.Parse(
                "* daemon not running; starting now at tcp:5037\n" +
                "adb server version (41) doesn't match this client (39); killing...\n" +
                "List of devices attached\n" +
                "0123456789abcdef\tdevice model:Pixel_9 transport_id:1\n" +
                "garbage line\n");
            Check(noisy.Count == 1 && noisy[0].Serial == "0123456789abcdef" && noisy[0].ListedModel == "Pixel_9", "noise skipped");
        });

        Run("mDNS wireless debugging serials are recognized and shortened", () =>
        {
            const string mdns = "adb-9d4bdfce-JMUH36._adb-tls-connect._tcp";
            Check(AdbDeviceParser.IsMdnsEndpoint(mdns), "mDNS suffix recognized");
            Check(AdbDeviceParser.IsMdnsEndpoint(mdns + "."), "trailing DNS dot tolerated");
            Check(!AdbDeviceParser.IsMdnsEndpoint("9d4bdfce"), "USB serial is not mDNS");
            Check(!AdbDeviceParser.IsMdnsEndpoint("192.168.0.69:33773"), "IP endpoint is not mDNS");
            Check(AdbDeviceParser.GetDisplaySerial(mdns) == "9d4bdfce", "mDNS instance displays hardware serial");
            Check(AdbDeviceParser.GetDisplaySerial("adb-0123456789AB-CDdefg (2)._adb-tls-connect._tcp") == "0123456789AB",
                "upstream mDNS instance with duplicate suffix shortened");
            Check(AdbDeviceParser.GetDisplaySerial("adb-1234-5678-XXXXXX._adb-tls-connect._tcp") == "1234-5678",
                "hyphenated hardware serial keeps its full value");
            Check(AdbDeviceParser.GetDisplaySerial("192.168.0.69:33773") == "192.168.0.69:33773", "IP endpoint unchanged");
            Check(AdbDeviceParser.IsMdnsAliasOf(mdns, "9d4bdfce"), "alias matched to hardware serial");
            Check(!AdbDeviceParser.IsMdnsAliasOf(mdns, "otherserial"), "different device does not match");
            Check(!AdbDeviceParser.IsMdnsAliasOf("adb-1234-5678-XXXXXX._adb-tls-connect._tcp", "1234"),
                "hyphenated serial is not confused with its numeric prefix");
        });

        Run("mDNS alias is hidden when authorized USB/IP transport exists", () =>
        {
            const string mdns = "adb-9d4bdfce-JMUH36._adb-tls-connect._tcp";
            var redundant = AdbDeviceParser.FindRedundantMdnsAliases(new[]
            {
                new AdbEndpoint("9d4bdfce", "device", "9d4bdfce"),
                new AdbEndpoint("192.168.0.69:33773", "device", "9d4bdfce"),
                new AdbEndpoint(mdns, "device", null)
            });
            Check(redundant.Count == 1 && redundant.Contains(mdns), "mDNS alias collapsed into explicit transports");
        });

        Run("explicit USB and wireless transports are both preserved", () =>
        {
            var redundant = AdbDeviceParser.FindRedundantMdnsAliases(new[]
            {
                new AdbEndpoint("9d4bdfce", "device", "9d4bdfce"),
                new AdbEndpoint("192.168.0.69:33773", "device", "9d4bdfce")
            });
            Check(redundant.Count == 0, "no non-mDNS transport is removed");
        });

        Run("mDNS-only wireless debugging device remains available", () =>
        {
            const string mdns = "adb-9d4bdfce-JMUH36._adb-tls-connect._tcp";
            var onlyMdns = AdbDeviceParser.FindRedundantMdnsAliases(new[]
            {
                new AdbEndpoint(mdns, "device", null)
            });
            Check(onlyMdns.Count == 0, "single mDNS endpoint stays visible");

            var unauthorizedUsb = AdbDeviceParser.FindRedundantMdnsAliases(new[]
            {
                new AdbEndpoint("9d4bdfce", "unauthorized", "9d4bdfce"),
                new AdbEndpoint(mdns, "device", null)
            });
            Check(unauthorizedUsb.Count == 0, "authorized mDNS is not hidden behind unusable USB entry");
        });

        Run("multiple authorized mDNS aliases keep one and unrelated devices stay", () =>
        {
            const string mdns = "adb-9d4bdfce-JMUH36._adb-tls-connect._tcp";
            const string otherMdns = "adb-0123456789AB-CDdefg._adb-tls-connect._tcp";
            var redundant = AdbDeviceParser.FindRedundantMdnsAliases(new[]
            {
                new AdbEndpoint("9d4bdfce", "device", "9d4bdfce"),
                new AdbEndpoint(mdns, "device", null),
                new AdbEndpoint(otherMdns, "device", null)
            });
            Check(redundant.Count == 1 && redundant.Contains(mdns) && !redundant.Contains(otherMdns),
                "only the alias of the already-addressable device is removed");

            var duplicateMdns = AdbDeviceParser.FindRedundantMdnsAliases(new[]
            {
                new AdbEndpoint(mdns, "device", null),
                new AdbEndpoint("adb-9d4bdfce-ZZZZZZ._adb-tls-connect._tcp", "device", null)
            });
            Check(duplicateMdns.Count == 1 && duplicateMdns.Contains("adb-9d4bdfce-ZZZZZZ._adb-tls-connect._tcp"),
                "duplicate mDNS-only entries keep one per physical device");
        });

        if (Failures.Count > 0)
        {
            Console.Error.WriteLine($"FAILED: {Failures.Count} check(s)");
            foreach (var failure in Failures)
            {
                Console.Error.WriteLine(" - " + failure);
            }
            return 1;
        }

        Console.WriteLine($"All {_passed} checks passed.");
        return 0;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"PASS  {name}");
        }
        catch (Exception ex)
        {
            Failures.Add($"{name}: {ex.Message}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }

        _passed++;
    }

    private static string[] LaunchAndEcho(string arguments)
    {
        var processPath = Environment.ProcessPath ?? throw new InvalidOperationException("Process path unavailable");
        var startInfo = new ProcessStartInfo
        {
            FileName = processPath,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start self");
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Echo process failed ({process.ExitCode}): {error}");
        }

        return JsonSerializer.Deserialize<string[]>(output) ?? Array.Empty<string>();
    }
}
