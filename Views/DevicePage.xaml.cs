using System;
using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ScrcpyGui.ViewModels;

namespace ScrcpyGui.Views
{
    public sealed partial class DevicePage : Page
    {
        public DeviceViewModel ViewModel { get; }
        private bool _followLog = true;

        public DevicePage()
        {
            ViewModel = App.Services.GetService<DeviceViewModel>() ?? throw new NullReferenceException("DeviceViewModel not registered in DI container");
            InitializeComponent();
            Loaded += DevicePage_Loaded;
            Unloaded += DevicePage_Unloaded;
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            // Refresh binary check when navigated to
            ViewModel.CheckBinaries();
        }

        public Visibility BoolToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
        public Visibility IsListEmpty(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility IsListNotEmpty(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility IsLogEmpty(string? text) => string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

        private void DevicePage_Loaded(object sender, RoutedEventArgs e)
        {
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            _followLog = true;
            ScrollLogToBottom();
        }

        private void DevicePage_Unloaded(object sender, RoutedEventArgs e)
        {
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(DeviceViewModel.LogOutput))
            {
                return;
            }

            if (string.IsNullOrEmpty(ViewModel.LogOutput))
            {
                _followLog = true;
                return;
            }

            if (_followLog)
            {
                DispatcherQueue.TryEnqueue(ScrollLogToBottom);
            }
        }

        private void LogScrollViewer_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate)
            {
                _followLog = LogScrollViewer.ScrollableHeight - LogScrollViewer.VerticalOffset <= 24;
            }
        }

        private void ScrollLogToBottom()
        {
            LogScrollViewer.UpdateLayout();
            LogScrollViewer.ChangeView(null, LogScrollViewer.ScrollableHeight, null, true);
        }

        private void Page_DragOver(object sender, DragEventArgs e)
        {
            if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
            }
        }

        private async void Page_Drop(object sender, DragEventArgs e)
        {
            if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                var items = await e.DataView.GetStorageItemsAsync();
                if (items.Count > 0)
                {
                    foreach (var item in items)
                    {
                        if (item is Windows.Storage.StorageFile file)
                        {
                            await ViewModel.PushFileOrInstallApkAsync(file.Path);
                        }
                    }
                }
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            this.Frame.Navigate(typeof(SettingsPage));
        }

        private void TerminalInput_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                if (ViewModel.RunTerminalCommand.CanExecute(null))
                {
                    ViewModel.RunTerminalCommand.Execute(null);
                    e.Handled = true;
                }
            }
        }

        private void AiInput_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                if (ViewModel.SendToAiCommand.CanExecute(null))
                {
                    ViewModel.SendToAiCommand.Execute(null);
                    e.Handled = true;
                }
            }
        }
    }
}
