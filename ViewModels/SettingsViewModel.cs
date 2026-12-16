using System;
using CommunityToolkit.Mvvm.ComponentModel;
using ScrcpyGui.Models;
using ScrcpyGui.Services;

namespace ScrcpyGui.ViewModels
{
    public partial class SettingsViewModel : ObservableObject
    {
        private readonly SettingsService _settingsService;
        private readonly PathService _pathService;

        public ScrcpySettings Settings => _settingsService.Settings;

        public SettingsViewModel(SettingsService settingsService, PathService pathService)
        {
            _settingsService = settingsService;
            _pathService = pathService;
        }

        // Scrcpy 5.0+ Hardware Decoding ("auto", "d3d11va", "disabled")
        public string Hwdec
        {
            get => Settings.Hwdec;
            set
            {
                if (Settings.Hwdec != value)
                {
                    Settings.Hwdec = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HwdecIndex));
                    _settingsService.SaveSettings();
                }
            }
        }

        public int HwdecIndex
        {
            get => Settings.Hwdec?.ToLowerInvariant() switch
            {
                "auto" => 0,
                "d3d11va" => 1,
                "disabled" => 2,
                _ => 0
            };
            set
            {
                string val = value switch
                {
                    0 => "auto",
                    1 => "d3d11va",
                    2 => "disabled",
                    _ => "auto"
                };
                if (Settings.Hwdec != val)
                {
                    Settings.Hwdec = val;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Hwdec));
                    _settingsService.SaveSettings();
                }
            }
        }

        // Scrcpy 5.0+ Video Buffer (ms)
        public double VideoBuffer
        {
            get => Settings.VideoBuffer;
            set
            {
                var normalized = NormalizeNumber(value, 0, 1000);
                if (Settings.VideoBuffer != normalized)
                {
                    Settings.VideoBuffer = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        public double MaxSize
        {
            get => Settings.MaxSize;
            set
            {
                var normalized = NormalizeNumber(value, 0, 1920);
                if (Settings.MaxSize != normalized)
                {
                    Settings.MaxSize = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        public string Bitrate
        {
            get => Settings.Bitrate;
            set
            {
                if (Settings.Bitrate != value)
                {
                    Settings.Bitrate = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public int BitrateIndex
        {
            get => Settings.Bitrate switch
            {
                "2M" => 0,
                "4M" => 1,
                "8M" => 2,
                "16M" => 3,
                "32M" => 4,
                _ => 2
            };
            set
            {
                string val = value switch
                {
                    0 => "2M",
                    1 => "4M",
                    2 => "8M",
                    3 => "16M",
                    4 => "32M",
                    _ => "8M"
                };
                if (Settings.Bitrate != val)
                {
                    Settings.Bitrate = val;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public double MaxFps
        {
            get => Settings.MaxFps;
            set
            {
                var normalized = NormalizeNumber(value, 0, 120);
                if (Settings.MaxFps != normalized)
                {
                    Settings.MaxFps = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        public bool DisableAudio
        {
            get => Settings.DisableAudio;
            set
            {
                if (Settings.DisableAudio != value)
                {
                    Settings.DisableAudio = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool StayAwake
        {
            get => Settings.StayAwake;
            set
            {
                if (Settings.StayAwake != value)
                {
                    Settings.StayAwake = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool TurnScreenOff
        {
            get => Settings.TurnScreenOff;
            set
            {
                if (Settings.TurnScreenOff != value)
                {
                    Settings.TurnScreenOff = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool RecordScreen
        {
            get => Settings.RecordScreen;
            set
            {
                if (Settings.RecordScreen != value)
                {
                    Settings.RecordScreen = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasRecordingConflict));
                    _settingsService.SaveSettings();
                }
            }
        }

        public string RecordFormat
        {
            get => string.Equals(Settings.RecordFormat?.Trim(), "mkv", StringComparison.OrdinalIgnoreCase) ? "mkv" : "mp4";
            set
            {
                var normalized = value?.Trim().ToLowerInvariant() == "mkv" ? "mkv" : "mp4";
                if (Settings.RecordFormat != normalized)
                {
                    Settings.RecordFormat = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasRecordingConflict));
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool HasRecordingConflict =>
            Settings.RecordScreen &&
            string.Equals(Settings.RecordFormat, "mp4", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Settings.Codec?.Trim(), "vp8", StringComparison.OrdinalIgnoreCase);

        public bool OtgMode
        {
            get => Settings.OtgMode;
            set
            {
                if (Settings.OtgMode != value)
                {
                    Settings.OtgMode = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsOtgMode));
                    OnPropertyChanged(nameof(IsNotOtgMode));
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool IsOtgMode => Settings.OtgMode;
        public bool IsNotOtgMode => !Settings.OtgMode;

        public bool KeepOnTop
        {
            get => Settings.KeepOnTop;
            set
            {
                if (Settings.KeepOnTop != value)
                {
                    Settings.KeepOnTop = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool Fullscreen
        {
            get => Settings.Fullscreen;
            set
            {
                if (Settings.Fullscreen != value)
                {
                    Settings.Fullscreen = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public string CustomArguments
        {
            get => Settings.CustomArguments;
            set
            {
                if (Settings.CustomArguments != value)
                {
                    Settings.CustomArguments = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public string CustomScrcpyPath
        {
            get => Settings.CustomScrcpyPath;
            set
            {
                if (Settings.CustomScrcpyPath != value)
                {
                    Settings.CustomScrcpyPath = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                    OnPropertyChanged(nameof(CurrentScrcpyDirectory));
                }
            }
        }

        public string CurrentScrcpyDirectory => _pathService.ScrcpyDirectory;

        public string CustomAdbPath
        {
            get => Settings.CustomAdbPath;
            set
            {
                if (Settings.CustomAdbPath != value)
                {
                    Settings.CustomAdbPath = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                    OnPropertyChanged(nameof(CurrentAdbPath));
                }
            }
        }

        public string CurrentAdbPath => _pathService.AdbPath;

        // Session Mode
        public string SessionMode
        {
            get
            {
                var normalized = Settings.SessionMode?.Trim().ToLowerInvariant();
                return normalized is "camera" or "desktop" ? normalized : "mirror";
            }
            set
            {
                var normalized = value?.Trim().ToLowerInvariant();
                if (normalized is not ("mirror" or "camera" or "desktop"))
                {
                    normalized = "mirror";
                }

                if (Settings.SessionMode != normalized)
                {
                    Settings.SessionMode = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsCameraMode));
                    OnPropertyChanged(nameof(IsDesktopMode));
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool IsCameraMode => SessionMode == "camera";
        public bool IsDesktopMode => SessionMode == "desktop";

        // HID Keyboard
        public bool HidKeyboard
        {
            get => Settings.HidKeyboard;
            set
            {
                if (Settings.HidKeyboard != value)
                {
                    Settings.HidKeyboard = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        // HID Mouse
        public bool HidMouse
        {
            get => Settings.HidMouse;
            set
            {
                if (Settings.HidMouse != value)
                {
                    Settings.HidMouse = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        // Camera Id
        public string CameraId
        {
            get => Settings.CameraId;
            set
            {
                if (Settings.CameraId != value)
                {
                    Settings.CameraId = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        // Codec
        public string Codec
        {
            get => Settings.Codec ?? string.Empty;
            set
            {
                var normalized = value?.Trim().ToLowerInvariant() ?? string.Empty;
                if (normalized is not ("" or "h264" or "h265" or "av1" or "vp8" or "vp9"))
                {
                    normalized = string.Empty;
                }

                if (Settings.Codec != normalized)
                {
                    Settings.Codec = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CodecIndex));
                    OnPropertyChanged(nameof(HasRecordingConflict));
                    _settingsService.SaveSettings();
                }
            }
        }

        public int CodecIndex
        {
            get => Settings.Codec?.Trim().ToLowerInvariant() switch
            {
                "h264" => 1,
                "h265" => 2,
                "av1" => 3,
                "vp8" => 4,
                "vp9" => 5,
                _ => 0
            };
            set
            {
                var normalized = value switch
                {
                    1 => "h264",
                    2 => "h265",
                    3 => "av1",
                    4 => "vp8",
                    5 => "vp9",
                    _ => string.Empty
                };
                if (Settings.Codec != normalized)
                {
                    Settings.Codec = normalized;
                    OnPropertyChanged(nameof(Codec));
                    OnPropertyChanged(nameof(HasRecordingConflict));
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        // Camera AR
        public string CameraAr
        {
            get => Settings.CameraAr;
            set
            {
                if (Settings.CameraAr != value)
                {
                    Settings.CameraAr = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        // Camera Torch
        public bool CameraTorch
        {
            get => Settings.CameraTorch;
            set
            {
                if (Settings.CameraTorch != value)
                {
                    Settings.CameraTorch = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public double CameraZoom
        {
            get => Settings.CameraZoom;
            set
            {
                var normalized = double.IsNaN(value) || double.IsInfinity(value) || value <= 0 ? 1.0 : Math.Round(value, 2);
                if (Math.Abs(Settings.CameraZoom - normalized) > 0.001)
                {
                    Settings.CameraZoom = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        // Camera Orientation (0, 90, 180, 270)
        public int CameraOrientation
        {
            get => Settings.CameraOrientation;
            set
            {
                if (Settings.CameraOrientation != value)
                {
                    Settings.CameraOrientation = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CameraOrientationIndex));
                    _settingsService.SaveSettings();
                }
            }
        }

        public int CameraOrientationIndex
        {
            get => Settings.CameraOrientation switch
            {
                0 => 0,
                90 => 1,
                180 => 2,
                270 => 3,
                _ => 0
            };
            set
            {
                int val = value switch
                {
                    0 => 0,
                    1 => 90,
                    2 => 180,
                    3 => 270,
                    _ => 0
                };
                if (Settings.CameraOrientation != val)
                {
                    Settings.CameraOrientation = val;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CameraOrientation));
                    _settingsService.SaveSettings();
                }
            }
        }

        // VdWidth
        public double VdWidth
        {
            get => Settings.VdWidth;
            set
            {
                var normalized = NormalizeNumber(value, 0, 7680);
                if (Settings.VdWidth != normalized)
                {
                    Settings.VdWidth = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        // VdHeight
        public double VdHeight
        {
            get => Settings.VdHeight;
            set
            {
                var normalized = NormalizeNumber(value, 0, 7680);
                if (Settings.VdHeight != normalized)
                {
                    Settings.VdHeight = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        // VdDpi
        public double VdDpi
        {
            get => Settings.VdDpi;
            set
            {
                var normalized = NormalizeNumber(value, 0, 1000);
                if (Settings.VdDpi != normalized)
                {
                    Settings.VdDpi = normalized;
                    _settingsService.SaveSettings();
                }
                OnPropertyChanged();
            }
        }

        // FlexDisplay
        public bool FlexDisplay
        {
            get => Settings.FlexDisplay;
            set
            {
                if (Settings.FlexDisplay != value)
                {
                    Settings.FlexDisplay = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        // BackgroundColor
        public string BackgroundColor
        {
            get => Settings.BackgroundColor ?? string.Empty;
            set
            {
                if (Settings.BackgroundColor != value)
                {
                    Settings.BackgroundColor = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasBackgroundColorError));
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool HasBackgroundColorError =>
            !string.IsNullOrWhiteSpace(Settings.BackgroundColor) &&
            !ScrcpySettings.IsValidHexColor(Settings.BackgroundColor);

        // Scrcpy 5.1+: custom virtual display name
        public string VdName
        {
            get => Settings.VdName ?? string.Empty;
            set
            {
                var normalized = value ?? string.Empty;
                if (!string.Equals(Settings.VdName, normalized, StringComparison.Ordinal))
                {
                    Settings.VdName = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasVdNameError));
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool HasVdNameError =>
            !string.IsNullOrWhiteSpace(Settings.VdName) &&
            !ScrcpySettings.IsValidVirtualDisplayName(Settings.VdName);
        // AI Settings
        public string AiBaseUrl
        {
            get => Settings.AiBaseUrl;
            set
            {
                if (Settings.AiBaseUrl != value)
                {
                    Settings.AiBaseUrl = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public string AiApiKey
        {
            get => Settings.AiApiKey;
            set
            {
                if (Settings.AiApiKey != value)
                {
                    Settings.AiApiKey = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public string AiModelName
        {
            get => Settings.AiModelName;
            set
            {
                if (Settings.AiModelName != value)
                {
                    Settings.AiModelName = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public string UnlockPin
        {
            get => Settings.UnlockPin ?? string.Empty;
            set
            {
                var normalized = value ?? string.Empty;
                if (!string.Equals(Settings.UnlockPin, normalized, StringComparison.Ordinal))
                {
                    Settings.UnlockPin = normalized;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        public bool IgnoreEncoderConstraints
        {
            get => Settings.IgnoreEncoderConstraints;
            set
            {
                if (Settings.IgnoreEncoderConstraints != value)
                {
                    Settings.IgnoreEncoderConstraints = value;
                    OnPropertyChanged();
                    _settingsService.SaveSettings();
                }
            }
        }

        private static int NormalizeNumber(double value, int min, int max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return min;
            }

            var rounded = (int)Math.Round(value, MidpointRounding.AwayFromZero);
            return Math.Clamp(rounded, min, max);
        }
    }
}
