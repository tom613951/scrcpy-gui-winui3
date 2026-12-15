using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using ScrcpyGui.Models;
using ScrcpyGui.Services;

namespace ScrcpyGui.ViewModels
{
    public partial class DeviceViewModel : ObservableObject
    {
        private readonly AdbService _adbService;
        private readonly ScrcpyService _scrcpyService;
        private readonly SettingsService _settingsService;
        private readonly PathService _pathService;
        private Process? _scrcpyProcess;
        private const int MaxLogLength = 100_000;

        private ObservableCollection<AdbDevice> _devices = new();
        private AdbDevice? _selectedDevice;
        private bool _isRefreshing = false;
        private string _logOutput = string.Empty;
        private string _wirelessIpAddress = string.Empty;
        private double _wirelessPort = 5555;
        private string _pairingCode = string.Empty;
        private string _wirelessStatusMessage = string.Empty;
        private InfoBarSeverity _wirelessStatusSeverity = InfoBarSeverity.Informational;
        private string _pairingStatusMessage = string.Empty;
        private InfoBarSeverity _pairingStatusSeverity = InfoBarSeverity.Informational;
        private string _deviceAttentionMessage = string.Empty;
        private bool _isBinariesMissing = false;
        private bool _isMirroring = false;
        private string _terminalInput = string.Empty;
        private double _pairingPort = double.NaN;

        public ObservableCollection<AdbDevice> Devices
        {
            get => _devices;
            set => SetProperty(ref _devices, value);
        }

        public AdbDevice? SelectedDevice
        {
            get => _selectedDevice;
            set
            {
                if (SetProperty(ref _selectedDevice, value))
                {
                    NotifyMirroringCommandStates();
                    UpdateDeviceAttention();
                }
            }
        }

        public bool IsRefreshing
        {
            get => _isRefreshing;
            set
            {
                if (SetProperty(ref _isRefreshing, value))
                {
                    OnPropertyChanged(nameof(IsNotRefreshing));
                }
            }
        }

        public bool IsNotRefreshing => !IsRefreshing;

        public string LogOutput
        {
            get => _logOutput;
            set => SetProperty(ref _logOutput, value);
        }

        public string WirelessIpAddress
        {
            get => _wirelessIpAddress;
            set => SetProperty(ref _wirelessIpAddress, value);
        }

        public double WirelessPort
        {
            get => _wirelessPort;
            set => SetProperty(ref _wirelessPort, value);
        }

        public string PairingCode
        {
            get => _pairingCode;
            set => SetProperty(ref _pairingCode, value);
        }

        public string WirelessStatusMessage
        {
            get => _wirelessStatusMessage;
            set
            {
                if (SetProperty(ref _wirelessStatusMessage, value))
                {
                    OnPropertyChanged(nameof(HasWirelessStatus));
                }
            }
        }

        public InfoBarSeverity WirelessStatusSeverity
        {
            get => _wirelessStatusSeverity;
            set => SetProperty(ref _wirelessStatusSeverity, value);
        }

        public bool HasWirelessStatus => !string.IsNullOrWhiteSpace(WirelessStatusMessage);

        public string PairingStatusMessage
        {
            get => _pairingStatusMessage;
            set
            {
                if (SetProperty(ref _pairingStatusMessage, value))
                {
                    OnPropertyChanged(nameof(HasPairingStatus));
                }
            }
        }

        public InfoBarSeverity PairingStatusSeverity
        {
            get => _pairingStatusSeverity;
            set => SetProperty(ref _pairingStatusSeverity, value);
        }

        public bool HasPairingStatus => !string.IsNullOrWhiteSpace(PairingStatusMessage);

        public double PairingPort
        {
            get => _pairingPort;
            set => SetProperty(ref _pairingPort, value);
        }

        public string DeviceAttentionMessage
        {
            get => _deviceAttentionMessage;
            set
            {
                if (SetProperty(ref _deviceAttentionMessage, value))
                {
                    OnPropertyChanged(nameof(HasDeviceAttention));
                }
            }
        }

        public bool HasDeviceAttention => !string.IsNullOrWhiteSpace(DeviceAttentionMessage);

        public bool IsBinariesMissing
        {
            get => _isBinariesMissing;
            set
            {
                if (SetProperty(ref _isBinariesMissing, value))
                {
                    NotifyMirroringCommandStates();
                }
            }
        }

        public bool IsMirroring
        {
            get => _isMirroring;
            set
            {
                if (SetProperty(ref _isMirroring, value))
                {
                    NotifyMirroringCommandStates();
                }
            }
        }

        public string TerminalInput
        {
            get => _terminalInput;
            set => SetProperty(ref _terminalInput, value);
        }

        // AI Feature Properties
        private ObservableCollection<UiChatMessage> _aiChatHistory = new();
        private string _aiInputMessage = string.Empty;
        private string _aiLogOutput = string.Empty;
        private bool _isAiThinking = false;

        public ObservableCollection<UiChatMessage> AiChatHistory
        {
            get => _aiChatHistory;
            set => SetProperty(ref _aiChatHistory, value);
        }

        public string AiInputMessage
        {
            get => _aiInputMessage;
            set => SetProperty(ref _aiInputMessage, value);
        }

        public string AiLogOutput
        {
            get => _aiLogOutput;
            set => SetProperty(ref _aiLogOutput, value);
        }

        public bool IsAiThinking
        {
            get => _isAiThinking;
            set
            {
                if (SetProperty(ref _isAiThinking, value))
                {
                    OnPropertyChanged(nameof(IsNotAiThinking));
                    SendToAiCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        public bool IsNotAiThinking => !IsAiThinking;

        public IAsyncRelayCommand RefreshDevicesCommand { get; }
        public IAsyncRelayCommand StartMirroringCommand { get; }
        public IAsyncRelayCommand WirelessConnectCommand { get; }
        public IAsyncRelayCommand WirelessPairCommand { get; }
        public IRelayCommand ClearLogCommand { get; }
        public IAsyncRelayCommand KillAdbCommand { get; }
        public IAsyncRelayCommand RunTerminalCommand { get; }
        public IAsyncRelayCommand StopMirroringCommand { get; }
        public IAsyncRelayCommand SendToAiCommand { get; }

        private readonly AiService _aiService;

        public DeviceViewModel(
            AdbService adbService, 
            ScrcpyService scrcpyService, 
            SettingsService settingsService,
            PathService pathService,
            AiService aiService)
        {
            _adbService = adbService;
            _scrcpyService = scrcpyService;
            _settingsService = settingsService;
            _pathService = pathService;
            _aiService = aiService;

            RefreshDevicesCommand = new AsyncRelayCommand(() => RefreshDevicesAsync(clearWirelessStatus: true));
            StartMirroringCommand = new AsyncRelayCommand(StartMirroringAsync, CanStartMirroring);
            StopMirroringCommand = new AsyncRelayCommand(StopMirroringAsync, () => IsMirroring);
            WirelessConnectCommand = new AsyncRelayCommand(WirelessConnectAsync);
            WirelessPairCommand = new AsyncRelayCommand(WirelessPairAsync);
            ClearLogCommand = new RelayCommand(() => LogOutput = string.Empty);
            KillAdbCommand = new AsyncRelayCommand(KillAdbAsync);
            RunTerminalCommand = new AsyncRelayCommand(RunTerminalCommandAsync);
            SendToAiCommand = new AsyncRelayCommand(SendToAiAsync, () => !IsAiThinking && SelectedDevice != null);

            // Initial verification of binaries
            CheckBinaries();

            // Refresh on start
            _ = RefreshDevicesAsync();
        }

        public void CheckBinaries()
        {
            IsBinariesMissing = !_pathService.BinariesExist;
            NotifyMirroringCommandStates();
            UpdateDeviceAttention();
        }

        private async Task RefreshDevicesAsync(bool clearWirelessStatus = false)
        {
            if (clearWirelessStatus)
            {
                ClearWirelessStatusMessages();
            }

            IsRefreshing = true;
            CheckBinaries();
            
            try
            {
                var previousSerial = SelectedDevice?.Serial;
                var list = await _adbService.GetDevicesAsync();
                if (list.Count == 0)
                {
                    await Task.Delay(400);
                    list = await _adbService.GetDevicesAsync();
                }

                var dispatcher = App.MainWindowInstance?.DispatcherQueue;
                if (dispatcher != null && !dispatcher.HasThreadAccess)
                {
                    dispatcher.TryEnqueue(() => ApplyRefreshedDevices(list, previousSerial));
                }
                else
                {
                    ApplyRefreshedDevices(list, previousSerial);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"设备检测错误: {ex.Message}");
            }
            finally
            {
                IsRefreshing = false;
            }
        }

        private void ApplyRefreshedDevices(System.Collections.Generic.List<AdbDevice> list, string? previousSerial)
        {
            Devices.Clear();
            AdbDevice? matchedDevice = null;
            foreach (var device in list)
            {
                Devices.Add(device);
                if (!string.IsNullOrEmpty(previousSerial) && device.Serial == previousSerial)
                {
                    matchedDevice = device;
                }
            }

            if (matchedDevice != null)
            {
                SelectedDevice = matchedDevice;
            }
            else if (Devices.Count > 0)
            {
                SelectedDevice = Devices[0];
            }
            else
            {
                SelectedDevice = null;
            }

            UpdateDeviceAttention();
        }

        private async Task StartMirroringAsync()
        {
            if (!CanStartMirroring()) return;

            AppendLog("----------------------------------------");
            AppendLog($"正在启动设备投屏: {SelectedDevice!.Model}");
            
            var process = await _scrcpyService.StartMirroringAsync(
                SelectedDevice,
                _settingsService.Settings,
                output =>
                {
                    // Dispatch output log back to the UI thread
                    App.MainWindowInstance?.DispatcherQueue.TryEnqueue(() =>
                    {
                        AppendLog(output);
                    });
                },
                exitCode =>
                {
                    App.MainWindowInstance?.DispatcherQueue.TryEnqueue(() =>
                    {
                        AppendLog($"scrcpy 进程已退出，退出代码: {exitCode}");
                        ClearMirroringProcess();
                    });
                }
            );

            if (process != null)
            {
                _scrcpyProcess = process;
                IsMirroring = true;
            }
        }

        private bool CanStartMirroring()
        {
            if (SelectedDevice == null || IsBinariesMissing || IsMirroring)
            {
                return false;
            }

            // OTG drives USB directly and does not require ADB authorization.
            if (_settingsService.Settings.OtgMode)
            {
                return SelectedDevice.ConnectionType.Equals("USB", StringComparison.OrdinalIgnoreCase);
            }

            return SelectedDevice.IsAuthorized;
        }

        private async Task StopMirroringAsync()
        {
            var process = _scrcpyProcess;
            if (process == null)
            {
                ClearMirroringProcess();
                return;
            }

            try
            {
                if (process.HasExited)
                {
                    ClearMirroringProcess();
                    return;
                }

                AppendLog("正在请求 scrcpy 正常退出...");
                if (process.CloseMainWindow())
                {
                    var exited = await Task.Run(() =>
                    {
                        try
                        {
                            return process.WaitForExit(3000);
                        }
                        catch
                        {
                            return true;
                        }
                    });

                    if (exited)
                    {
                        return;
                    }

                    AppendLog("scrcpy 未在 3 秒内退出，正在结束进程...");
                }
                else
                {
                    AppendLog("未找到可关闭的 scrcpy 窗口，正在结束进程...");
                }

                if (ReferenceEquals(_scrcpyProcess, process) && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"停止 scrcpy 失败: {ex.Message}");
                ClearMirroringProcess();
            }
        }

        public void Shutdown()
        {
            var process = _scrcpyProcess;
            if (process == null)
            {
                return;
            }

            try
            {
                if (!process.HasExited)
                {
                    process.CloseMainWindow();
                    if (!process.WaitForExit(1500) && !process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
            }
            catch
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                }
            }
            finally
            {
                ClearMirroringProcess();
            }
        }

        private void ClearMirroringProcess()
        {
            _scrcpyProcess?.Dispose();
            _scrcpyProcess = null;
            IsMirroring = false;
        }

        private async Task WirelessConnectAsync()
        {
            if (string.IsNullOrWhiteSpace(WirelessIpAddress))
            {
                SetWirelessStatus("请输入设备 IP 地址，例如 192.168.1.100。", InfoBarSeverity.Warning);
                return;
            }

            if (!TryGetWirelessPort(out var port))
            {
                return;
            }

            SetWirelessStatus("正在连接...", InfoBarSeverity.Informational);
            var result = await _adbService.ConnectWirelessAsync(WirelessIpAddress.Trim(), port);
            if (string.IsNullOrWhiteSpace(result))
            {
                result = "ADB 未返回连接结果，请检查 IP、端口与网络后重试。";
            }

            var succeeded = result.Contains("connected to", StringComparison.OrdinalIgnoreCase) &&
                            !result.Contains("failed", StringComparison.OrdinalIgnoreCase) &&
                            !result.Contains("unable", StringComparison.OrdinalIgnoreCase) &&
                            !result.Contains("cannot", StringComparison.OrdinalIgnoreCase);
            SetWirelessStatus(result, succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error);

            await RefreshDevicesAsync();
        }

        private async Task WirelessPairAsync()
        {
            if (string.IsNullOrWhiteSpace(WirelessIpAddress) || string.IsNullOrWhiteSpace(PairingCode))
            {
                SetPairingStatus("请输入上方 IP 地址、设备显示的配对端口和配对码。", InfoBarSeverity.Warning);
                return;
            }

            if (!TryGetPairingPort(out var port))
            {
                return;
            }

            SetPairingStatus("正在配对...", InfoBarSeverity.Informational);
            var result = await _adbService.PairWirelessAsync(WirelessIpAddress.Trim(), port, PairingCode.Trim());
            if (string.IsNullOrWhiteSpace(result))
            {
                result = "ADB 未返回配对结果，请确认配对码与端口后重试。";
            }

            var succeeded = result.Contains("successfully paired", StringComparison.OrdinalIgnoreCase) ||
                            (result.Contains("paired to", StringComparison.OrdinalIgnoreCase) &&
                             !result.Contains("failed", StringComparison.OrdinalIgnoreCase));
            SetPairingStatus(result, succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error);
        }

        private bool TryGetWirelessPort(out int port)
        {
            port = 0;

            if (double.IsNaN(WirelessPort) || double.IsInfinity(WirelessPort) ||
                WirelessPort < 1 || WirelessPort > 65535 || WirelessPort != Math.Floor(WirelessPort))
            {
                SetWirelessStatus("请输入 1-65535 之间的整数端口（默认 5555）。", InfoBarSeverity.Warning);
                return false;
            }

            port = (int)WirelessPort;
            return true;
        }

        private bool TryGetPairingPort(out int port)
        {
            port = 0;

            if (double.IsNaN(PairingPort) || double.IsInfinity(PairingPort) ||
                PairingPort < 1 || PairingPort > 65535 || PairingPort != Math.Floor(PairingPort))
            {
                SetPairingStatus("请输入设备无线调试页面显示的配对端口（1-65535）。", InfoBarSeverity.Warning);
                return false;
            }

            port = (int)PairingPort;
            return true;
        }

        private void SetWirelessStatus(string message, InfoBarSeverity severity)
        {
            WirelessStatusSeverity = severity;
            WirelessStatusMessage = message;
        }

        private void SetPairingStatus(string message, InfoBarSeverity severity)
        {
            PairingStatusSeverity = severity;
            PairingStatusMessage = message;
        }

        private void ClearWirelessStatusMessages()
        {
            WirelessStatusSeverity = InfoBarSeverity.Informational;
            WirelessStatusMessage = string.Empty;
            PairingStatusSeverity = InfoBarSeverity.Informational;
            PairingStatusMessage = string.Empty;
        }

        public async Task PushFileOrInstallApkAsync(string filePath)
        {
            if (SelectedDevice == null)
            {
                AppendLog("拖拽操作失败：未选择设备！");
                return;
            }

            try
            {
                if (filePath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"正在安装 APK: {filePath}");
                    var result = await _adbService.InstallApkAsync(SelectedDevice.Serial, filePath);
                    AppendLog($"安装结果: {result}");
                }
                else
                {
                    AppendLog($"正在推送文件: {filePath}");
                    var result = await _adbService.PushFileAsync(SelectedDevice.Serial, filePath);
                    AppendLog($"推送结果: {result}");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"传输错误: {ex.Message}");
            }
        }

        private async Task KillAdbAsync()
        {
            ClearWirelessStatusMessages();
            IsRefreshing = true;
            AppendLog("正在重启 ADB 服务...");

            try
            {
                await _adbService.StopServerAsync();
                AppendLog("ADB 服务已停止。");
                await Task.Delay(1200);

                var startResult = await _adbService.StartServerAsync();
                if (!string.IsNullOrWhiteSpace(startResult))
                {
                    AppendLog(startResult);
                }
                else
                {
                    AppendLog("ADB 服务已启动。");
                }

                await Task.Delay(1500);
            }
            finally
            {
                IsRefreshing = false;
            }

            await RefreshDevicesAsync();
        }

        private Task RunTerminalCommandAsync()
        {
            var command = TerminalInput?.Trim();
            if (string.IsNullOrEmpty(command)) return Task.CompletedTask;

            // Clear input
            TerminalInput = string.Empty;

            AppendLog($"\n> {command}");

            try
            {
                var workingDir = !string.IsNullOrWhiteSpace(_pathService.ScrcpyDirectory) && System.IO.Directory.Exists(_pathService.ScrcpyDirectory)
                    ? _pathService.ScrcpyDirectory
                    : PathService.AppDataDirectory;

                var startInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    WorkingDirectory = workingDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                // Prepend scrcpy & adb directories to PATH so users can easily run `scrcpy` and `adb`
                var pathList = new System.Collections.Generic.List<string>();
                if (!string.IsNullOrEmpty(_pathService.ScrcpyDirectory) && System.IO.Directory.Exists(_pathService.ScrcpyDirectory))
                {
                    pathList.Add(_pathService.ScrcpyDirectory);
                }
                if (!string.IsNullOrEmpty(_pathService.AdbPath))
                {
                    var adbDir = System.IO.Path.GetDirectoryName(_pathService.AdbPath);
                    if (!string.IsNullOrEmpty(adbDir) && System.IO.Directory.Exists(adbDir) && !pathList.Contains(adbDir))
                    {
                        pathList.Add(adbDir);
                    }
                }
                var curPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                if (!string.IsNullOrEmpty(curPath)) pathList.Add(curPath);
                startInfo.EnvironmentVariables["PATH"] = string.Join(System.IO.Path.PathSeparator, pathList);

                if (!string.IsNullOrEmpty(_pathService.AdbPath) && System.IO.File.Exists(_pathService.AdbPath))
                {
                    startInfo.EnvironmentVariables["ADB"] = _pathService.AdbPath;
                }

                startInfo.ArgumentList.Add("-NoProfile");
                startInfo.ArgumentList.Add("-Command");
                startInfo.ArgumentList.Add($"[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; {command}");

                var process = new Process
                {
                    StartInfo = startInfo,
                    EnableRaisingEvents = true
                };

                process.OutputDataReceived += (s, e) =>
                {
                    if (e.Data != null)
                    {
                        AppendLog(e.Data);
                    }
                };

                process.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data != null)
                    {
                        AppendLog(e.Data);
                    }
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                _ = MonitorTerminalProcessAsync(process);
            }
            catch (Exception ex)
            {
                AppendLog($"执行命令失败: {ex.Message}");
            }

            return Task.CompletedTask;
        }

        private async Task MonitorTerminalProcessAsync(Process process)
        {
            try
            {
                await process.WaitForExitAsync();
                var exitCode = process.ExitCode;
                AppendLog($"命令已退出，退出代码: {exitCode}");
            }
            catch (Exception ex)
            {
                AppendLog($"命令状态监控失败: {ex.Message}");
            }
            finally
            {
                process.Dispose();
            }
        }

        private void AppendLog(string message)
        {
            var dispatcher = App.MainWindowInstance?.DispatcherQueue;
            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() => SafeAppendLog(message));
            }
            else
            {
                SafeAppendLog(message);
            }
        }

        private void SafeAppendLog(string message)
        {
            LogOutput += $"[{DateTime.Now:HH:mm:ss}] {message}\n";
            if (LogOutput.Length > MaxLogLength)
            {
                LogOutput = LogOutput[^MaxLogLength..];
            }
        }

        private void NotifyMirroringCommandStates()
        {
            StartMirroringCommand.NotifyCanExecuteChanged();
            StopMirroringCommand.NotifyCanExecuteChanged();
            SendToAiCommand?.NotifyCanExecuteChanged();
        }

        private void UpdateDeviceAttention()
        {
            if (_settingsService.Settings.OtgMode)
            {
                DeviceAttentionMessage = SelectedDevice != null &&
                    !SelectedDevice.ConnectionType.Equals("USB", StringComparison.OrdinalIgnoreCase)
                    ? "OTG 模式仅支持 USB 设备：请选择 USB 设备，或关闭 OTG 模式后再使用无线投屏。"
                    : string.Empty;
                return;
            }

            var noPermissions = Devices.FirstOrDefault(d => d.Status.Equals("no permissions", StringComparison.OrdinalIgnoreCase));
            if (noPermissions != null)
            {
                DeviceAttentionMessage = $"设备“{noPermissions.Model}”缺少 ADB 访问权限：请检查 USB 驱动并重新插拔设备；Linux 需配置 udev 规则或将用户加入 plugdev 组。";
                return;
            }

            var unauthorized = Devices.FirstOrDefault(d => d.Status.Equals("unauthorized", StringComparison.OrdinalIgnoreCase));
            if (unauthorized != null)
            {
                DeviceAttentionMessage = $"设备“{unauthorized.Model}”尚未授权：请在设备上确认 USB 调试授权，然后刷新设备列表。";
                return;
            }

            var offline = Devices.FirstOrDefault(d => d.Status.Equals("offline", StringComparison.OrdinalIgnoreCase));
            DeviceAttentionMessage = offline != null
                ? $"设备“{offline.Model}”已离线：请重新连接 USB，或重新执行无线连接。"
                : string.Empty;
        }

        private void AppendAiLog(string message)
        {
            App.MainWindowInstance?.DispatcherQueue.TryEnqueue(() => 
            {
                AiLogOutput += $"[{DateTime.Now:HH:mm:ss}] {message}\n";
            });
        }

        private async Task ExecuteRpaActionsAsync(System.Collections.Generic.List<RpaAction> actions)
        {
            if (SelectedDevice == null) return;
            
            var res = await _adbService.GetScreenResolutionAsync(SelectedDevice.Serial);
            int screenW = res?.width ?? 1080;
            int screenH = res?.height ?? 2400;

            if (res.HasValue)
            {
                AppendAiLog($"设备分辨率：{screenW}x{screenH}");
            }
            else
            {
                AppendAiLog($"获取设备分辨率失败，使用默认基准：{screenW}x{screenH}");
            }

            int ToScreenX(double x)
            {
                if (x <= 1.0) return (int)(x * screenW);
                if (x > 1000) return (int)x;
                return (int)(x * screenW / 1000.0);
            }

            int ToScreenY(double y)
            {
                if (y <= 1.0) return (int)(y * screenH);
                if (y > 1000) return (int)y;
                return (int)(y * screenH / 1000.0);
            }

            foreach (var action in actions)
            {
                AppendAiLog($"正在执行: {action.Action} {action.Position?.X},{action.Position?.Y} '{action.Text}'");

                string? adbCommand = null;
                switch (action.Action.ToLower())
                {
                    case "tap":
                        if (action.Position != null)
                        {
                            int x = ToScreenX(action.Position.X);
                            int y = ToScreenY(action.Position.Y);
                            adbCommand = $"-s {SelectedDevice.Serial} shell input tap {x} {y}";
                        }
                        break;
                    case "swipe":
                        if (action.Position != null && action.TargetPosition != null)
                        {
                            int x1 = ToScreenX(action.Position.X);
                            int y1 = ToScreenY(action.Position.Y);
                            int x2 = ToScreenX(action.TargetPosition.X);
                            int y2 = ToScreenY(action.TargetPosition.Y);
                            adbCommand = $"-s {SelectedDevice.Serial} shell input swipe {x1} {y1} {x2} {y2}";
                        }
                        break;
                    case "input_text":
                        if (!string.IsNullOrEmpty(action.Text))
                        {
                            var escaped = action.Text
                                .Replace("\\", "\\\\")
                                .Replace("'", "\\'")
                                .Replace("\"", "\\\"")
                                .Replace("&", "\\&")
                                .Replace("<", "\\<")
                                .Replace(">", "\\>")
                                .Replace(";", "\\;")
                                .Replace("|", "\\|")
                                .Replace(" ", "%s");
                            adbCommand = $"-s {SelectedDevice.Serial} shell input text \"{escaped}\"";
                        }
                        break;
                    case "keyevent":
                        if (!string.IsNullOrEmpty(action.Text))
                        {
                            adbCommand = $"-s {SelectedDevice.Serial} shell input keyevent {action.Text}";
                        }
                        break;
                }

                if (!string.IsNullOrEmpty(adbCommand))
                {
                    var executeResult = await _adbService.ExecuteCommandAsync(adbCommand, 5000);
                    if (!string.IsNullOrWhiteSpace(executeResult))
                    {
                        AppendAiLog($"ADB 输出: {executeResult}");
                    }
                }
                
                await Task.Delay(1000);
            }
        }

        private void AddAiChatMessage(string role, string text)
        {
            var dispatcher = App.MainWindowInstance?.DispatcherQueue;
            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() => AiChatHistory.Add(new UiChatMessage { Role = role, Text = text }));
            }
            else
            {
                AiChatHistory.Add(new UiChatMessage { Role = role, Text = text });
            }
        }

        private async Task SendToAiAsync()
        {
            if (string.IsNullOrWhiteSpace(AiInputMessage)) return;
            if (SelectedDevice == null)
            {
                AddAiChatMessage("System", "请先连接并选择一台设备。");
                return;
            }

            var userText = AiInputMessage;
            AiInputMessage = string.Empty;
            AddAiChatMessage("User", userText);
            IsAiThinking = true;

            try
            {
                AppendAiLog("正在截取屏幕...");
                var base64Image = await _adbService.CaptureScreenAsBase64Async(SelectedDevice.Serial);

                if (string.IsNullOrEmpty(base64Image))
                {
                    AddAiChatMessage("System", "截图失败，请确保设备在线。");
                    return;
                }

                AppendAiLog($"截图成功，请求 AI...");
                var response = await _aiService.AnalyzeScreenAndPlanAsync(
                    base64Image, 
                    userText, 
                    _settingsService.Settings.AiBaseUrl, 
                    _settingsService.Settings.AiModelName,
                    _settingsService.Settings.AiApiKey);

                AddAiChatMessage("Agent", response.Explanation);

                if (response.Actions != null && response.Actions.Count > 0)
                {
                    AppendAiLog($"获取到 {response.Actions.Count} 个动作，开始执行...");
                    await ExecuteRpaActionsAsync(response.Actions);
                    AppendAiLog("动作执行完成。");
                }
            }
            catch (Exception ex)
            {
                AddAiChatMessage("System", $"AI 服务出错: {ex.Message}");
                AppendAiLog($"AI 请求异常: {ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                var dispatcher = App.MainWindowInstance?.DispatcherQueue;
                if (dispatcher != null && !dispatcher.HasThreadAccess)
                {
                    dispatcher.TryEnqueue(() => IsAiThinking = false);
                }
                else
                {
                    IsAiThinking = false;
                }
            }
        }

    }
}
