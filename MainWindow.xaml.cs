using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ScrcpyGui.Services;
using ScrcpyGui.ViewModels;
using ScrcpyGui.Views;
using Windows.Graphics;

namespace ScrcpyGui
{
    public sealed partial class MainWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);

            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }

            try
            {
                var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                var dpi = GetDpiForWindow(hwnd);
                var scale = dpi > 0 ? dpi / 96.0 : 1.0;
                var width = Math.Min((int)(1200 * scale), Math.Max(800, workArea.Width - 80));
                var height = Math.Min((int)(820 * scale), Math.Max(600, workArea.Height - 80));
                AppWindow.Resize(new SizeInt32(width, height));
                AppWindow.Move(new PointInt32(
                    workArea.X + Math.Max(0, (workArea.Width - width) / 2),
                    workArea.Y + Math.Max(0, (workArea.Height - height) / 2)));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to set initial window bounds: {ex.Message}");
            }

            // Navigate directly to DevicePage on startup
            ContentFrame.Navigate(typeof(DevicePage));

            Closed += MainWindow_Closed;
        }

        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            try
            {
                App.Services.GetService<DeviceViewModel>()?.Shutdown();
            }
            catch
            {
            }

            try
            {
                var adbService = App.Services.GetService<AdbService>();
                if (adbService == null)
                {
                    return;
                }

                Task.Run(async () => await adbService.StopServerAsync()).Wait(8000);
                adbService.KillResidualProcesses();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to stop adb on exit: {ex.Message}");
            }
        }
    }
}
