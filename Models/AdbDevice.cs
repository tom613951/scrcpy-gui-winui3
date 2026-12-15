using System;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using ScrcpyGui.Services;
using Windows.UI;

namespace ScrcpyGui.Models
{
    public class AdbDevice
    {
        public string Serial { get; set; } = string.Empty;
        public string Model { get; set; } = "未知设备";
        public string Status { get; set; } = "offline"; // device, unauthorized, offline
        public string ConnectionType { get; set; } = "USB"; // USB, Wireless
        public string HardwareSerial { get; set; } = string.Empty;
        
        public bool IsAuthorized => Status.Equals("device", StringComparison.OrdinalIgnoreCase);
        
        public string SerialDisplayText => AdbDeviceParser.GetDisplaySerial(Serial);

        public string DisplayName => $"{Model} ({SerialDisplayText})";
        
        public string ConnectionIcon => ConnectionType.Equals("Wireless", StringComparison.OrdinalIgnoreCase) ? "\uE701" : "\uECF0";

        public string ConnectionLabel => AdbDeviceParser.IsMdnsEndpoint(Serial)
            ? "无线调试"
            : ConnectionType.Equals("Wireless", StringComparison.OrdinalIgnoreCase) ? "无线" : "USB";

        private string StatusKey => Status.Trim().ToLowerInvariant();

        public string StatusDisplayName => StatusKey switch
        {
            "device" => "已连接",
            "unauthorized" => "未授权",
            "no permissions" => "无权限",
            "offline" => "已离线",
            "authorizing" => "授权中",
            "connecting" => "连接中",
            "recovery" => "恢复模式",
            "sideload" => "线刷模式",
            "bootloader" => "引导模式",
            "rescue" => "救援模式",
            "host" => "主机模式",
            "detached" => "已断开",
            _ => Status
        };

        public string StatusGlyph => StatusKey switch
        {
            "device" => "\uE73E",
            "unauthorized" or "no permissions" => "\uE72E",
            "authorizing" or "connecting" => "\uE72C",
            "offline" or "detached" => "\uE7BA",
            _ => "\uE946"
        };

        public Brush StatusForegroundBrush => GetBrush(StatusKey switch
        {
            "device" => "SystemFillColorSuccessBrush",
            "unauthorized" or "authorizing" or "connecting" => "SystemFillColorCautionBrush",
            "offline" or "no permissions" or "detached" => "SystemFillColorCriticalBrush",
            _ => "SystemFillColorAttentionBrush"
        }, StatusKey == "device"
            ? ColorHelper.FromArgb(255, 16, 124, 16)
            : StatusKey is "offline" or "no permissions" or "detached"
                ? ColorHelper.FromArgb(255, 196, 43, 28)
                : ColorHelper.FromArgb(255, 157, 93, 0));

        public Brush StatusBackgroundBrush => GetBrush(StatusKey switch
        {
            "device" => "SystemFillColorSuccessBackgroundBrush",
            "unauthorized" or "authorizing" or "connecting" => "SystemFillColorCautionBackgroundBrush",
            "offline" or "no permissions" or "detached" => "SystemFillColorCriticalBackgroundBrush",
            _ => "SystemFillColorAttentionBackgroundBrush"
        }, StatusKey == "device"
            ? ColorHelper.FromArgb(255, 223, 246, 221)
            : StatusKey is "offline" or "no permissions" or "detached"
                ? ColorHelper.FromArgb(255, 253, 231, 233)
                : ColorHelper.FromArgb(255, 255, 244, 206));

        public string StatusHint => StatusKey switch
        {
            "device" => "设备已授权，可以启动投屏。",
            "unauthorized" => "请在设备上确认 USB 调试授权，然后刷新设备列表。",
            "no permissions" => "ADB 无法访问该设备：请检查 USB 驱动并重新插拔设备；Linux 需配置 udev 规则或将用户加入 plugdev 组。",
            "offline" => "设备已离线：请重新连接 USB，或重新执行无线连接。",
            "authorizing" => "设备正在等待授权确认，请查看设备屏幕。",
            "connecting" => "设备正在建立连接，请稍候刷新。",
            _ => $"当前 ADB 状态：{StatusDisplayName}"
        };

        private static Brush GetBrush(string resourceKey, Color fallbackColor)
        {
            if (Application.Current?.Resources?.TryGetValue(resourceKey, out var value) == true && value is Brush brush)
            {
                return brush;
            }

            return new SolidColorBrush(fallbackColor);
        }
    }
}
