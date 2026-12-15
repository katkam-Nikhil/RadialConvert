using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RadialConvert
{
    public sealed class DropZoneWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action<string[]> _openRadialCallback;
        private readonly Action _settingsChangedCallback;

        private CheckBox _chkContextMenu;
        private CheckBox _chkStartup;
        private ComboBox _cmbHotkey;
        private TextBlock _ffmpegStatus;

        public DropZoneWindow(AppSettings settings, Action<string[]> openRadialCallback, Action settingsChangedCallback)
        {
            _settings = settings;
            _openRadialCallback = openRadialCallback;
            _settingsChangedCallback = settingsChangedCallback;

            Title = "RadialConvert";
            Width = 380;
            Height = 410;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = new SolidColorBrush(Color.FromRgb(11, 18, 32));
            Foreground = Brushes.White;
            AllowDrop = true;

            BuildUi();
            Drop += OnDrop;
        }

        private void BuildUi()
        {
            var root = new StackPanel { Margin = new Thickness(20) };

            var header = new TextBlock
            {
                Text = "RadialConvert",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            var sub = new TextBlock
            {
                Text = "Select any file in File Explorer and press " + _settings.Hotkey + " (or right-click).",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 14)
            };
            root.Children.Add(header);
            root.Children.Add(sub);

            // Drop box
            var dropBorder = new Border
            {
                Height = 128,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromRgb(18, 28, 46)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 0, 16)
            };
            var dropStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            dropStack.Children.Add(new TextBlock
            {
                Text = "Drop File or Folder Here",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            dropStack.Children.Add(new TextBlock
            {
                Text = "or click to browse and launch the radial menu",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0)
            });
            dropBorder.Child = dropStack;
            dropBorder.MouseLeftButtonDown += (s, e) => BrowseAndLaunch();
            root.Children.Add(dropBorder);

            // Integration toggles
            _chkContextMenu = new CheckBox
            {
                Content = "Show \"Convert with RadialConvert\" in Explorer right-click menu",
                IsChecked = ExplorerHelper.IsContextMenuInstalled(),
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _chkContextMenu.Checked += (s, e) => ExplorerHelper.InstallContextMenu(GetExePath());
            _chkContextMenu.Unchecked += (s, e) => ExplorerHelper.UninstallContextMenu();
            root.Children.Add(_chkContextMenu);

            _chkStartup = new CheckBox
            {
                Content = "Start automatically with Windows (runs quietly in tray)",
                IsChecked = ExplorerHelper.IsStartupEnabled(),
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 12)
            };
            _chkStartup.Checked += (s, e) => ExplorerHelper.SetStartupEnabled(true, GetExePath());
            _chkStartup.Unchecked += (s, e) => ExplorerHelper.SetStartupEnabled(false, GetExePath());
            root.Children.Add(_chkStartup);

            // Hotkey selector
            var hkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 12) };
            hkRow.Children.Add(new TextBlock
            {
                Text = "Explorer Hotkey:",
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            _cmbHotkey = new ComboBox { Width = 140 };
            _cmbHotkey.Items.Add("Ctrl+Shift+C");
            _cmbHotkey.Items.Add("Alt+X");
            _cmbHotkey.Items.Add("Ctrl+Alt+C");
            _cmbHotkey.SelectedItem = _settings.Hotkey;
            if (_cmbHotkey.SelectedIndex < 0) _cmbHotkey.SelectedIndex = 0;
            _cmbHotkey.SelectionChanged += (s, e) =>
            {
                if (_cmbHotkey.SelectedItem != null)
                {
                    _settings.Hotkey = _cmbHotkey.SelectedItem.ToString();
                    _settings.Save();
                    sub.Text = "Select any file in File Explorer and press " + _settings.Hotkey + " (or right-click).";
                    if (_settingsChangedCallback != null) _settingsChangedCallback();
                }
            };
            hkRow.Children.Add(_cmbHotkey);
            root.Children.Add(hkRow);

            // FFmpeg status note
            bool hasFfmpeg = ConversionEngine.FindFfmpeg() != null;
            _ffmpegStatus = new TextBlock
            {
                Text = hasFfmpeg
                    ? "FFmpeg detected: Audio & Video conversions enabled."
                    : "Docs, Images, Data & Archives work natively. Install FFmpeg (winget install Gyan.FFmpeg) to unlock Audio/Video conversions.",
                Foreground = new SolidColorBrush(hasFfmpeg ? Color.FromRgb(74, 222, 128) : Color.FromRgb(148, 163, 184)),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            root.Children.Add(_ffmpegStatus);

            Content = root;
        }

        private void BrowseAndLaunch()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Multiselect = true,
                Title = "Select file(s) to convert"
            };
            if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
            {
                _openRadialCallback(dlg.FileNames);
            }
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    _openRadialCallback(files);
                }
            }
        }

        private static string GetExePath()
        {
            return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
        }
    }
}
