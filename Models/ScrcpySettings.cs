using System;
using System.Globalization;

namespace ScrcpyGui.Models
{
    public class ScrcpySettings
    {
        // scrcpy v5.1 server.c rejects these characters in server params passed through adb shell.
        private const string ForbiddenVdNameCharacters = " ;'\"*$?&`#\\|<>[]{}()!~\r\n";

        public int MaxSize { get; set; } = 0; // 0 = native
        public string Bitrate { get; set; } = "8M"; // 2M, 4M, 8M, 16M
        public int MaxFps { get; set; } = 0; // 0 = unlimited
        public bool DisableAudio { get; set; } = false;
        public bool StayAwake { get; set; } = false;
        public bool TurnScreenOff { get; set; } = false;
        public bool RecordScreen { get; set; } = false;
        public string RecordFormat { get; set; } = "mp4"; // mp4, mkv
        public bool OtgMode { get; set; } = false;
        public bool KeepOnTop { get; set; } = false;
        public bool Fullscreen { get; set; } = false;
        public string CustomArguments { get; set; } = string.Empty;
        public bool IgnoreEncoderConstraints { get; set; } = false;

        // Scrcpy 5.0+: Hardware decoding ("auto", "d3d11va", "disabled")
        public string Hwdec { get; set; } = "auto";

        // Video buffering (ms, 0 = default)
        public int VideoBuffer { get; set; } = 0;
        
        public string CustomScrcpyPath { get; set; } = string.Empty;
        public string CustomAdbPath { get; set; } = string.Empty;

        // Session Mode: "mirror", "camera", "desktop"
        public string SessionMode { get; set; } = "mirror";

        // Input Enhancements
        public bool HidKeyboard { get; set; } = false;
        public bool HidMouse { get; set; } = false;

        // Camera Mode Settings
        public string CameraId { get; set; } = string.Empty;
        public string Codec { get; set; } = string.Empty; // e.g. h264, h265, av1
        public string CameraAr { get; set; } = string.Empty; // e.g. 16:9, 4:3
        public bool CameraTorch { get; set; } = false;
        public double CameraZoom { get; set; } = 1.0;
        public int CameraOrientation { get; set; } = 0; // 0, 90, 180, 270

        // Desktop Mode Settings
        public int VdWidth { get; set; } = 1920;
        public int VdHeight { get; set; } = 1080;
        public int VdDpi { get; set; } = 420;
        public bool FlexDisplay { get; set; } = false;
        public string BackgroundColor { get; set; } = string.Empty;
        // Scrcpy 5.1+: custom virtual display name (default "scrcpy" when empty)
        public string VdName { get; set; } = string.Empty;

        // AI Copilot Settings
        public string AiBaseUrl { get; set; } = string.Empty;
        public string AiApiKey { get; set; } = string.Empty;
        public string AiModelName { get; set; } = string.Empty;
        // Optional device lock screen PIN/password for AI auto-unlock. Stored locally only.
        public string UnlockPin { get; set; } = string.Empty;

        public string GetArguments(string serial)
        {
            var args = new System.Text.StringBuilder();
            var sessionMode = SessionMode?.Trim().ToLowerInvariant() ?? "mirror";
            if (sessionMode is not ("mirror" or "camera" or "desktop"))
            {
                sessionMode = "mirror";
            }
            
            if (!string.IsNullOrEmpty(serial))
            {
                args.Append($"-s {QuoteArgument(serial)} ");
            }

            if (OtgMode)
            {
                args.Append("--otg ");
                if (!string.IsNullOrEmpty(CustomArguments))
                {
                    args.Append($"{CustomArguments} ");
                }
                return args.ToString().Trim(); // OTG mode overrides normal video/audio mirroring
            }

            // Scrcpy 5.0+ Hardware Decoding
            if (!string.IsNullOrWhiteSpace(Hwdec))
            {
                args.Append($"--hwdec={Hwdec.Trim()} ");
            }

            if (VideoBuffer > 0)
            {
                args.Append($"--video-buffer={VideoBuffer} ");
            }

            if (MaxSize > 0)
            {
                args.Append($"-m {MaxSize} ");
            }

            if (!string.IsNullOrEmpty(Bitrate))
            {
                args.Append($"-b {Bitrate} ");
            }

            if (MaxFps > 0)
            {
                args.Append($"--max-fps {MaxFps} ");
            }

            if (DisableAudio)
            {
                args.Append("--no-audio ");
            }

            if (StayAwake)
            {
                args.Append("-w ");
            }

            if (TurnScreenOff)
            {
                args.Append("-S ");
            }

            if (KeepOnTop)
            {
                args.Append("--always-on-top ");
            }

            if (Fullscreen)
            {
                args.Append("-f ");
            }

            if (RecordScreen)
            {
                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var userVideosDir = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if (string.IsNullOrWhiteSpace(userVideosDir))
                {
                    userVideosDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                }
                if (string.IsNullOrWhiteSpace(userVideosDir))
                {
                    userVideosDir = AppContext.BaseDirectory;
                }
                var recordFormat = string.Equals(RecordFormat?.Trim(), "mkv", StringComparison.OrdinalIgnoreCase) ? "mkv" : "mp4";
                var recordPath = System.IO.Path.Combine(userVideosDir, $"scrcpy_record_{timestamp}.{recordFormat}");
                args.Append($"--record {QuoteArgument(recordPath)} ");
            }

            if (sessionMode == "camera")
            {
                args.Append("--video-source=camera ");
                
                if (CameraOrientation != 0)
                {
                    args.Append($"--orientation={CameraOrientation} ");
                }
                
                if (!string.IsNullOrEmpty(CameraId))
                    args.Append($"--camera-id={CameraId} ");
                    
                    
                if (!string.IsNullOrEmpty(CameraAr) && CameraAr != "0")
                    args.Append($"--camera-ar={CameraAr} ");
                    
                if (CameraTorch)
                    args.Append("--camera-torch ");

                if (CameraZoom > 0 && Math.Abs(CameraZoom - 1.0) > 0.001)
                    args.Append($"--camera-zoom={CameraZoom.ToString("0.###", CultureInfo.InvariantCulture)} ");
            }
            else if (sessionMode == "desktop")
            {
                // Scrcpy 3.0+ virtual display uses --new-display[=<width>x<height>[/<dpi>]]
                if (VdWidth > 0 && VdHeight > 0)
                {
                    if (VdDpi > 0)
                    {
                        args.Append($"--new-display={VdWidth}x{VdHeight}/{VdDpi} ");
                    }
                    else
                    {
                        args.Append($"--new-display={VdWidth}x{VdHeight} ");
                    }
                }
                else
                {
                    if (VdDpi > 0)
                    {
                        args.Append($"--new-display=/{VdDpi} ");
                    }
                    else
                    {
                        args.Append("--new-display ");
                    }
                }

                if (FlexDisplay)
                    args.Append("--flex-display ");

                var vdName = VdName?.Trim();
                if (IsValidVirtualDisplayName(vdName))
                {
                    args.Append(QuoteArgument("--vd-name=" + vdName));
                    args.Append(' ');
                }
            }

            var backgroundColor = BackgroundColor?.Trim() ?? string.Empty;
            if (IsValidHexColor(backgroundColor))
            {
                args.Append($"--background-color={backgroundColor} ");
            }

            // Camera mode disables all input forwarding, so only emit UHID for display-based modes.
            if (sessionMode != "camera")
            {
                if (HidKeyboard)
                    args.Append("--keyboard=uhid ");
                if (HidMouse)
                    args.Append("--mouse=uhid ");
            }

            var codec = Codec?.Trim().ToLowerInvariant();
            if (codec is "h264" or "h265" or "av1" or "vp8" or "vp9")
            {
                args.Append($"--video-codec={codec} ");
            }

            if (IgnoreEncoderConstraints)
            {
                args.Append("--ignore-video-encoder-constraints ");
            }

            if (!string.IsNullOrEmpty(CustomArguments))
            {
                args.Append($"{CustomArguments} ");
            }

            return args.ToString().Trim();
        }

        public static bool IsValidHexColor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var trimmed = value.Trim();
            var start = trimmed[0] == '#' ? 1 : 0;
            var length = trimmed.Length - start;
            if (length != 3 && length != 6)
            {
                return false;
            }

            for (var i = start; i < trimmed.Length; i++)
            {
                if (!Uri.IsHexDigit(trimmed[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public static bool IsValidVirtualDisplayName(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.Trim().IndexOfAny(ForbiddenVdNameCharacters.ToCharArray()) < 0;
        }

        // Quotes one Windows command-line argument using the CommandLineToArgvW / CRT rules.
        public static string QuoteArgument(string value)
        {
            var quoted = new System.Text.StringBuilder();
            quoted.Append('"');
            var backslashes = 0;

            foreach (var c in value)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    quoted.Append('\\', backslashes * 2 + 1);
                    quoted.Append('"');
                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    quoted.Append('\\', backslashes);
                    backslashes = 0;
                }

                quoted.Append(c);
            }

            if (backslashes > 0)
            {
                quoted.Append('\\', backslashes * 2);
            }

            quoted.Append('"');
            return quoted.ToString();
        }
    }
}
