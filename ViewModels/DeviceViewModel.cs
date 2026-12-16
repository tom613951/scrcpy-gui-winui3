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
        private const int MaxAiLogLength = 100_000;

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
        private CancellationTokenSource? _aiCancellation;
        private string _unlockFailureSerial = string.Empty;
        private DateTime _unlockFailureAt = DateTime.MinValue;
        private static readonly TimeSpan UnlockRetryCooldown = TimeSpan.FromMinutes(1);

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
                    StopAiCommand?.NotifyCanExecuteChanged();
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
        public IRelayCommand StopAiCommand { get; }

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
            StopAiCommand = new RelayCommand(StopAi, () => IsAiThinking);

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
                if (AiLogOutput.Length > MaxAiLogLength)
                {
                    AiLogOutput = AiLogOutput[^MaxAiLogLength..];
                }
            });
        }

        private async Task<(int Executed, int Failed)> ExecuteRpaActionsAsync(
            System.Collections.Generic.List<RpaAction> actions,
            string serial,
            string? coordinateSpace = null,
            AdbUiSnapshot? snapshot = null,
            CancellationToken cancellationToken = default)
        {
            (int width, int height)? res = null;
            if (snapshot?.Width is not > 0 || snapshot?.Height is not > 0)
            {
                res = await _adbService.GetScreenResolutionAsync(serial);
            }
            int screenW = snapshot?.Width is > 0 ? snapshot.Width : res?.width ?? 1080;
            int screenH = snapshot?.Height is > 0 ? snapshot.Height : res?.height ?? 2400;

            if (snapshot?.Width is > 0 && snapshot.Height is > 0)
            {
                AppendAiLog($"DOM 界面尺寸：{screenW}x{screenH}");
            }
            else if (res.HasValue)
            {
                AppendAiLog($"设备分辨率：{screenW}x{screenH}");
            }
            else
            {
                AppendAiLog($"获取设备分辨率失败，使用默认基准：{screenW}x{screenH}");
            }

            if (!string.IsNullOrWhiteSpace(coordinateSpace))
            {
                AppendAiLog($"坐标空间：{coordinateSpace}");
            }

            var explicitSpace = coordinateSpace?.Trim().ToLowerInvariant();
            bool explicitPixel = explicitSpace is "pixel" or "pixels" or "absolute";
            bool explicitRatio = explicitSpace is "ratio" or "proportional";
            bool explicitNormalized = explicitSpace is "normalized" or "normalised" or "0-1000";

            static bool HasFraction(double value) =>
                value is > -1 and < 1 && value != Math.Truncate(value);

            bool UsesRatio(RpaAction action)
            {
                if (explicitRatio) return true;
                if (explicitPixel || explicitNormalized) return false;
                return HasFraction(action.Position?.X ?? 0) ||
                       HasFraction(action.Position?.Y ?? 0) ||
                       HasFraction(action.TargetPosition?.X ?? 0) ||
                       HasFraction(action.TargetPosition?.Y ?? 0);
            }

            bool UsesPixel(RpaAction action)
            {
                if (explicitPixel) return true;
                if (explicitNormalized || explicitRatio) return false;
                return Math.Abs(action.Position?.X ?? 0) > 1000 ||
                       Math.Abs(action.Position?.Y ?? 0) > 1000 ||
                       Math.Abs(action.TargetPosition?.X ?? 0) > 1000 ||
                       Math.Abs(action.TargetPosition?.Y ?? 0) > 1000;
            }

            int ToScreenX(double x, bool pixelMode, bool ratioMode)
            {
                if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
                var pixel = pixelMode
                    ? (int)x
                    : ratioMode ? (int)(x * screenW) : (int)(x * screenW / 1000.0);
                return Math.Clamp(pixel, 0, Math.Max(0, screenW - 1));
            }

            int ToScreenY(double y, bool pixelMode, bool ratioMode)
            {
                if (double.IsNaN(y) || double.IsInfinity(y)) return 0;
                var pixel = pixelMode
                    ? (int)y
                    : ratioMode ? (int)(y * screenH) : (int)(y * screenH / 1000.0);
                return Math.Clamp(pixel, 0, Math.Max(0, screenH - 1));
            }

            var executedCount = 0;
            var failedCount = 0;
            foreach (var action in actions)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var actionName = (action.Action ?? string.Empty).Trim().ToLowerInvariant()
                    .Replace('-', '_')
                    .Replace(' ', '_');
                AdbService.AdbShellResult? shellResult = null;

                switch (actionName)
                {
                    case "tap_element":
                        if (snapshot == null || action.Element is not int elementIndex)
                        {
                            AppendAiLog("跳过 tap_element：缺少 DOM 或 element 序号。");
                            break;
                        }

                        var element = snapshot.FindByIndex(elementIndex);
                        if (element == null)
                        {
                            AppendAiLog($"跳过 tap_element：DOM 中不存在元素 [{elementIndex}]。");
                            break;
                        }
                        if (!element.Enabled)
                        {
                            AppendAiLog($"跳过 tap_element [{elementIndex}]：元素已禁用。");
                            break;
                        }

                        var elementX = Math.Clamp(element.CenterX, 0, Math.Max(0, screenW - 1));
                        var elementY = Math.Clamp(element.CenterY, 0, Math.Max(0, screenH - 1));
                        AppendAiLog($"正在执行: tap_element [{elementIndex}] \"{element.Text}\" ({elementX},{elementY})");
                        shellResult = await _adbService.TapAsync(serial, elementX, elementY);
                        break;
                    case "tap_text":
                        if (snapshot == null)
                        {
                            AppendAiLog("跳过 tap_text：当前没有界面 DOM。");
                            break;
                        }

                        var textElement = snapshot.FindByText(action.Text);
                        if (textElement == null || !textElement.Enabled)
                        {
                            AppendAiLog($"跳过 tap_text：DOM 中未找到可用文本 \"{action.Text}\"。");
                            break;
                        }

                        var textX = Math.Clamp(textElement.CenterX, 0, Math.Max(0, screenW - 1));
                        var textY = Math.Clamp(textElement.CenterY, 0, Math.Max(0, screenH - 1));
                        AppendAiLog($"正在执行: tap_text \"{textElement.Text}\" ({textX},{textY})");
                        shellResult = await _adbService.TapAsync(serial, textX, textY);
                        break;
                    case "tap":
                    case "click":
                        if (action.Position == null)
                        {
                            AppendAiLog("跳过 tap：缺少 position 坐标。");
                            break;
                        }

                        var tapRatio = UsesRatio(action);
                        var tapPixel = UsesPixel(action);
                        var tapX = ToScreenX(action.Position.X, tapPixel, tapRatio);
                        var tapY = ToScreenY(action.Position.Y, tapPixel, tapRatio);
                        AppendAiLog($"正在执行: tap ({tapX},{tapY})");
                        shellResult = await _adbService.TapAsync(serial, tapX, tapY);
                        break;
                    case "swipe":
                    case "drag":
                        if (action.Position == null || action.TargetPosition == null)
                        {
                            AppendAiLog("跳过 swipe：缺少起点或终点坐标。");
                            break;
                        }

                        var swipeRatio = UsesRatio(action);
                        var swipePixel = UsesPixel(action);
                        var startX = ToScreenX(action.Position.X, swipePixel, swipeRatio);
                        var startY = ToScreenY(action.Position.Y, swipePixel, swipeRatio);
                        var endX = ToScreenX(action.TargetPosition.X, swipePixel, swipeRatio);
                        var endY = ToScreenY(action.TargetPosition.Y, swipePixel, swipeRatio);
                        AppendAiLog($"正在执行: swipe ({startX},{startY}) -> ({endX},{endY})");
                        shellResult = await _adbService.SwipeAsync(serial, startX, startY, endX, endY);
                        break;
                    case "input_text":
                    case "type":
                    case "text":
                    case "input":
                        if (string.IsNullOrEmpty(action.Text))
                        {
                            AppendAiLog("跳过 input_text：文本为空。");
                            break;
                        }
                        if (RpaActionSafety.ContainsNonAscii(action.Text))
                        {
                            AppendAiLog("检测到非 ASCII 字符，将使用 Unicode 输入组件。");
                        }
                        AppendAiLog($"正在执行: input_text \"{action.Text}\"");
                        shellResult = await _adbService.InputTextAsync(serial, action.Text);
                        break;
                    case "keyevent":
                    case "key_event":
                    case "press":
                        if (!RpaActionSafety.IsValidKeyEvent(action.Text))
                        {
                            AppendAiLog($"跳过 keyevent：非法按键 \"{action.Text}\"。");
                            break;
                        }
                        var key = RpaActionSafety.NormalizeKeyEvent(action.Text!);
                        AppendAiLog($"正在执行: keyevent {key}");
                        shellResult = await _adbService.KeyEventAsync(serial, key);
                        break;
                    case "back":
                    case "home":
                    case "enter":
                        var mappedKey = actionName switch
                        {
                            "back" => "KEYCODE_BACK",
                            "home" => "KEYCODE_HOME",
                            _ => "KEYCODE_ENTER"
                        };
                        AppendAiLog($"正在执行: keyevent {mappedKey}");
                        shellResult = await _adbService.KeyEventAsync(serial, mappedKey);
                        break;
                    default:
                        AppendAiLog($"跳过不支持的动作: {action.Action}");
                        break;
                }

                if (shellResult is { } result)
                {
                    if (!string.IsNullOrWhiteSpace(result.Output))
                    {
                        AppendAiLog($"ADB 输出: {result.Output.Trim()}");
                    }
                    if (result.IsSuccess)
                    {
                        executedCount++;
                    }
                    else
                    {
                        AppendAiLog($"ADB 动作失败（退出码 {result.ExitCode}）。");
                        failedCount++;
                    }
                }
                else
                {
                    failedCount++;
                }

                await Task.Delay(800, cancellationToken);
            }

            return (executedCount, failedCount);
        }

        private UiChatMessage AddAiChatMessage(string role, string text)
        {
            var message = new UiChatMessage { Role = role, Text = text };
            var dispatcher = App.MainWindowInstance?.DispatcherQueue;
            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() => AiChatHistory.Add(message));
            }
            else
            {
                AiChatHistory.Add(message);
            }
            return message;
        }

        private void UpdateAiChatMessage(UiChatMessage message, string text)
        {
            var dispatcher = App.MainWindowInstance?.DispatcherQueue;
            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() => message.Text = text);
            }
            else
            {
                message.Text = text;
            }
        }

        private void StopAi()
        {
            _aiCancellation?.Cancel();
            AppendAiLog("已请求停止 AI 任务...");
        }

        private async Task<RpaResponse?> CaptureAndAnalyzeVisionAsync(
            string serial,
            string userText,
            string? history,
            CancellationToken cancellationToken)
        {
            AppendAiLog("正在截取屏幕（识图模式）...");
            var base64Image = await _adbService.CaptureScreenAsBase64Async(serial);
            if (string.IsNullOrEmpty(base64Image))
            {
                AddAiChatMessage("System", "截图失败，请确保设备在线。");
                return null;
            }

            AppendAiLog("截图成功，请求视觉模型...");
            return await _aiService.AnalyzeScreenAndPlanAsync(
                base64Image,
                userText,
                _settingsService.Settings.AiBaseUrl,
                _settingsService.Settings.AiModelName,
                _settingsService.Settings.AiApiKey,
                history,
                cancellationToken);
        }

        private async Task SendToAiAsync()
        {
            if (string.IsNullOrWhiteSpace(AiInputMessage)) return;
            var targetDevice = SelectedDevice;
            if (targetDevice == null)
            {
                AddAiChatMessage("System", "请先连接并选择一台设备。");
                return;
            }
            if (!targetDevice.IsAuthorized)
            {
                AddAiChatMessage("System", "当前设备未授权，请先完成 USB 调试授权。");
                return;
            }

            var userText = AiInputMessage;
            AiInputMessage = string.Empty;
            AddAiChatMessage("User", userText);
            IsAiThinking = true;
            _aiCancellation?.Dispose();
            _aiCancellation = new CancellationTokenSource();
            var serial = targetDevice.Serial;
            var streamLines = new List<string>();
            UiChatMessage? streamMessage = null;

            try
            {
                if (!await _adbService.IsScreenOnAsync(serial))
                {
                    AppendAiLog("检测到设备屏幕已关闭，正在尝试唤醒...");
                    await _adbService.WakeScreenAsync(serial);
                    await Task.Delay(900);
                    if (!await _adbService.IsScreenOnAsync(serial))
                    {
                        AddAiChatMessage("System", "设备屏幕处于关闭状态，请点亮并解锁设备后重试。");
                        AppendAiLog("设备屏幕仍未点亮，已取消本次 AI 请求。");
                        return;
                    }

                    AppendAiLog("设备屏幕已唤醒。");
                }

                if (await _adbService.IsKeyguardLockedAsync(serial))
                {
                    var unlockPin = _settingsService.Settings.UnlockPin;
                    if (!string.IsNullOrWhiteSpace(unlockPin))
                    {
                        if (serial == _unlockFailureSerial &&
                            DateTime.UtcNow - _unlockFailureAt < UnlockRetryCooldown)
                        {
                            AddAiChatMessage("System", "自动解锁最近失败，请手动解锁或检查锁屏密码。");
                            AppendAiLog("自动解锁处于冷却期，已取消本次 AI 请求。");
                            return;
                        }

                        AppendAiLog("设备处于锁屏状态，正在尝试使用本机保存的密码解锁...");
                        if (await _adbService.TryUnlockDeviceAsync(serial, unlockPin))
                        {
                            _unlockFailureSerial = string.Empty;
                            AppendAiLog("设备已解锁。");
                        }
                        else
                        {
                            _unlockFailureSerial = serial;
                            _unlockFailureAt = DateTime.UtcNow;
                            AddAiChatMessage("System", "自动解锁失败，请手动解锁设备后重试。");
                            AppendAiLog("自动解锁失败，已取消本次 AI 请求。");
                            return;
                        }
                    }
                    else
                    {
                        AddAiChatMessage("System", "设备当前处于锁屏状态，请先在设置中填写锁屏密码或手动解锁。");
                        AppendAiLog("设备处于锁屏状态，已取消本次 AI 请求。");
                        return;
                    }
                }

                var history = new List<string>();
                var completed = false;
                var step = 1;
                var signatureCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                var cancellationToken = _aiCancellation?.Token ?? CancellationToken.None;

                void AppendStream(string text)
                {
                    if (streamMessage == null || string.IsNullOrWhiteSpace(text))
                    {
                        return;
                    }

                    streamLines.Add(text);
                    UpdateAiChatMessage(streamMessage, string.Join("\n\n", streamLines));
                }

                string? GetHistory() => history.Count == 0 ? null : string.Join("\n", history.TakeLast(5));

                streamMessage = AddAiChatMessage("Agent", "正在执行...");

                while (!cancellationToken.IsCancellationRequested)
                {
                    AppendAiLog($"--- 第 {step} 步 ---");
                    RpaResponse? response = null;
                    AdbUiSnapshot? snapshot = null;

                    AppendAiLog("正在读取界面结构（uiautomator dump）...");
                    snapshot = await _adbService.DumpUiAsync(serial);
                    if (snapshot != null && snapshot.Nodes.Count > 0)
                    {
                        var domText = snapshot.ToPromptText();
                        AppendAiLog($"已获取界面 DOM：{snapshot.Nodes.Count} 个元素，约 {domText.Length} 字符（不上传截图）");
                        response = await _aiService.AnalyzeUiAndPlanAsync(
                            snapshot,
                            userText,
                            _settingsService.Settings.AiBaseUrl,
                            _settingsService.Settings.AiModelName,
                            _settingsService.Settings.AiApiKey,
                            GetHistory(),
                            cancellationToken);

                        if (response.NeedVision)
                        {
                            AppendAiLog("DOM 未找到可执行目标，回退到识图模式...");
                            response = await CaptureAndAnalyzeVisionAsync(serial, userText, GetHistory(), cancellationToken);
                            snapshot = null;
                        }
                    }
                    else
                    {
                        AppendAiLog("界面 DOM 不可用，使用识图模式...");
                        response = await CaptureAndAnalyzeVisionAsync(serial, userText, GetHistory(), cancellationToken);
                    }

                    if (response == null)
                    {
                        AppendStream("未能获取 AI 响应，任务结束。");
                        return;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    if (!string.IsNullOrWhiteSpace(response.Explanation))
                    {
                        AppendStream($"步骤 {step}：{response.Explanation}");
                    }

                    completed = response.Done;
                    if (response.Actions == null || response.Actions.Count == 0)
                    {
                        AppendAiLog(completed ? "模型判定任务完成。" : "模型未返回动作，结束。");
                        break;
                    }

                    var actionSignature = string.Join(", ", response.Actions.Select(a =>
                        $"{a.Action}|{a.Element}|{a.Position?.X},{a.Position?.Y}|{a.TargetPosition?.X},{a.TargetPosition?.Y}|{a.Text}"));
                    var currentSignature = (snapshot?.ToPromptText() ?? "vision") + "|" + actionSignature;
                    signatureCounts.TryGetValue(currentSignature, out var signatureCount);
                    signatureCount++;
                    signatureCounts[currentSignature] = signatureCount;
                    if (signatureCount >= 3)
                    {
                        AppendAiLog("检测到界面与动作重复出现 3 次，停止以避免死循环。");
                        AppendStream("检测到界面无变化且动作重复，已停止。");
                        break;
                    }

                    AppendAiLog($"获取到 {response.Actions.Count} 个动作，开始执行...");
                    var result = await ExecuteRpaActionsAsync(
                        response.Actions,
                        serial,
                        response.CoordinateSpace,
                        snapshot,
                        cancellationToken);
                    AppendAiLog($"动作执行完成（成功 {result.Executed}，失败 {result.Failed}）。");
                    if (result.Executed > 0)
                    {
                        history.Add($"步骤 {step}: {Shorten(response.Explanation)} 动作: {actionSignature} (成功 {result.Executed}, 失败 {result.Failed})");
                    }

                    if (result.Executed == 0 && result.Failed > 0 && snapshot != null)
                    {
                        AppendAiLog("DOM 动作全部无法解析，回退到识图模式...");
                        var fallback = await CaptureAndAnalyzeVisionAsync(serial, userText, GetHistory(), cancellationToken);
                        if (fallback == null)
                        {
                            AppendAiLog("识图回退失败，结束。");
                            break;
                        }
                        if (!string.IsNullOrWhiteSpace(fallback.Explanation))
                        {
                            AppendStream($"步骤 {step}（识图回退）：{fallback.Explanation}");
                        }
                        completed = fallback.Done;
                        if (fallback.Actions == null || fallback.Actions.Count == 0)
                        {
                            AppendAiLog(fallback.Done ? "识图回退判定任务完成。" : "识图回退未返回动作，结束。");
                            break;
                        }
                        var fallbackResult = await ExecuteRpaActionsAsync(
                            fallback.Actions,
                            serial,
                            fallback.CoordinateSpace,
                            snapshot: null,
                            cancellationToken: cancellationToken);
                        AppendAiLog($"识图动作执行完成（成功 {fallbackResult.Executed}，失败 {fallbackResult.Failed}）。");
                        if (fallbackResult.Executed > 0)
                        {
                            history.Add($"步骤 {step}（识图回退）: {Shorten(fallback.Explanation)} (成功 {fallbackResult.Executed}, 失败 {fallbackResult.Failed})");
                        }
                        if (fallbackResult.Executed == 0 && fallbackResult.Failed > 0)
                        {
                            break;
                        }
                    }
                    else if (result.Executed == 0 && result.Failed > 0)
                    {
                        AppendAiLog("动作全部失败，结束。");
                        break;
                    }

                    if (completed)
                    {
                        AppendAiLog("模型判定任务完成。");
                        break;
                    }

                    step++;
                    await Task.Delay(700, cancellationToken);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    AppendStream("任务已手动停止。");
                    AppendAiLog("AI 任务已手动停止。");
                }
                else if (completed)
                {
                    AppendStream("任务完成。");
                }
                else
                {
                    AppendStream("任务结束。");
                    AppendAiLog("AI 任务结束。");
                }
            }
            catch (OperationCanceledException)
            {
                if (streamMessage != null)
                {
                    streamLines.Add("任务已手动停止。");
                    UpdateAiChatMessage(streamMessage, string.Join("\n\n", streamLines));
                }
                AppendAiLog("AI 任务已手动停止。");
            }
            catch (Exception ex)
            {
                AddAiChatMessage("System", $"AI 服务出错: {ex.Message}");
                AppendAiLog($"AI 请求异常: {ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                _aiCancellation?.Dispose();
                _aiCancellation = null;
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

        private static string Shorten(string? value, int maxLength = 120)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return singleLine.Length <= maxLength ? singleLine : singleLine[..maxLength] + "…";
        }

    }
}
