using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using Application = System.Windows.Application;

namespace RadialConvert
{
    public static class Program
    {
        private const string MutexName = "RadialConvert_SingleInstance_Mutex_v1";
        private const string PipeName = "RadialConvert_IPC_Pipe_v1";
        private const int HotkeyId = 0x4242;

        private static AppSettings _settings;
        private static NotifyIcon _trayIcon;
        private static HotkeyWindow _hotkeyWindow;
        private static RadialOverlayWindow _activeOverlay;
        private static DropZoneWindow _dropZone;
        private static Application _wpfApp;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [STAThread]
        public static void Main(string[] args)
        {
            var initialFiles = ParseFileArgs(args);
            bool startQuiet = args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // Forward files or trigger signal to already running instance
                    SendToRunningInstance(initialFiles);
                    return;
                }

                _settings = AppSettings.Load();
                _wpfApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

                SetupTrayIcon();
                SetupHotkeyWindow();
                StartIpcServer();

                if (initialFiles.Length > 0)
                {
                    _wpfApp.Dispatcher.BeginInvoke(new Action(() => OpenRadialForPaths(initialFiles, null)));
                }
                else if (!startQuiet)
                {
                    _trayIcon.ShowBalloonTip(2500, "RadialConvert is running",
                        "Select any file in File Explorer and press " + _settings.Hotkey + " (or right-click).", ToolTipIcon.Info);
                }

                _wpfApp.Run();

                Cleanup();
            }
        }

        private static string[] ParseFileArgs(string[] args)
        {
            var files = new List<string>();
            if (args == null) return files.ToArray();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--file", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    files.Add(args[++i]);
                }
                else if (!args[i].StartsWith("--") && (File.Exists(args[i]) || Directory.Exists(args[i])))
                {
                    files.Add(args[i]);
                }
            }
            return files.ToArray();
        }

        private static void SendToRunningInstance(string[] files)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    client.Connect(1200);
                    string payload = files.Length > 0 ? ("OPEN|" + string.Join("\t", files)) : "SHOWDROP";
                    byte[] data = Encoding.UTF8.GetBytes(payload);
                    client.Write(data, 0, data.Length);
                    client.Flush();
                }
            }
            catch { }
        }

        private static void StartIpcServer()
        {
            Task.Run(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte, PipeOptions.None))
                        {
                            server.WaitForConnection();
                            using (var reader = new StreamReader(server, Encoding.UTF8))
                            {
                                string msg = reader.ReadToEnd();
                                if (!string.IsNullOrWhiteSpace(msg))
                                {
                                    _wpfApp.Dispatcher.BeginInvoke(new Action(() => HandleIpcMessage(msg)));
                                }
                            }
                        }
                    }
                    catch
                    {
                        Thread.Sleep(250);
                    }
                }
            });
        }

        private static void HandleIpcMessage(string msg)
        {
            if (msg.StartsWith("OPEN|"))
            {
                var paths = msg.Substring(5).Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (paths.Length > 0) OpenRadialForPaths(paths, null);
            }
            else if (msg == "SHOWDROP")
            {
                ShowDropZone();
            }
        }

        private static void SetupHotkeyWindow()
        {
            _hotkeyWindow = new HotkeyWindow();
            _hotkeyWindow.HotkeyPressed += OnGlobalHotkey;
            RegisterConfiguredHotkey();
        }

        private static void RegisterConfiguredHotkey()
        {
            if (_hotkeyWindow == null) return;
            UnregisterHotKey(_hotkeyWindow.Handle, HotkeyId);

            uint mod = 0x0002 | 0x0004; // Ctrl + Shift
            uint vk = 0x43; // 'C'
            if (string.Equals(_settings.Hotkey, "Alt+X", StringComparison.OrdinalIgnoreCase))
            {
                mod = 0x0001; // Alt
                vk = 0x58; // 'X'
            }
            else if (string.Equals(_settings.Hotkey, "Ctrl+Alt+C", StringComparison.OrdinalIgnoreCase))
            {
                mod = 0x0002 | 0x0001; // Ctrl + Alt
                vk = 0x43; // 'C'
            }

            if (!RegisterHotKey(_hotkeyWindow.Handle, HotkeyId, mod | 0x4000, vk))
            {
                // Fallback to Alt+X if primary shortcut is occupied
                if (RegisterHotKey(_hotkeyWindow.Handle, HotkeyId, 0x0001 | 0x4000, 0x58))
                {
                    _settings.Hotkey = "Alt+X";
                    _settings.Save();
                }
            }
            if (_trayIcon != null) _trayIcon.Text = "RadialConvert (" + _settings.Hotkey + ")";
        }

        private static void OnGlobalHotkey()
        {
            string[] selected;
            System.Windows.Point? anchor;
            if (ExplorerHelper.TryGetExplorerSelection(out selected, out anchor) && selected.Length > 0)
            {
                OpenRadialForPaths(selected, anchor);
            }
            else
            {
                ShowDropZone();
            }
        }

        private static void OpenRadialForPaths(string[] paths, System.Windows.Point? anchorScreenPx)
        {
            var info = ConversionEngine.InspectSelection(paths);
            if (info == null) return;

            if (_activeOverlay != null)
            {
                try { _activeOverlay.Close(); } catch { }
                _activeOverlay = null;
            }

            _activeOverlay = new RadialOverlayWindow(info, _settings, anchorScreenPx);
            _activeOverlay.Closed += (s, e) => _activeOverlay = null;
            _activeOverlay.ConversionCompleted += res =>
            {
                if (res != null && res.Success && _trayIcon != null)
                {
                    _trayIcon.ShowBalloonTip(1800, "RadialConvert", res.Message, ToolTipIcon.Info);
                }
            };
            _activeOverlay.Show();
            _activeOverlay.Activate();
        }

        private static void ShowDropZone()
        {
            if (_dropZone != null)
            {
                _dropZone.Activate();
                return;
            }
            _dropZone = new DropZoneWindow(_settings, paths => OpenRadialForPaths(paths, null), RegisterConfiguredHotkey);
            _dropZone.Closed += (s, e) => _dropZone = null;
            _dropZone.Show();
            _dropZone.Activate();
        }

        private static void SetupTrayIcon()
        {
            _trayIcon = new NotifyIcon
            {
                Icon = CreateAppIcon(),
                Text = "RadialConvert (" + _settings.Hotkey + ")",
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => ShowDropZone();

            var menu = new ContextMenuStrip();
            var headerItem = new ToolStripMenuItem("RadialConvert · " + _settings.Hotkey) { Enabled = false };
            menu.Items.Add(headerItem);
            menu.Items.Add(new ToolStripSeparator());

            var openDropItem = new ToolStripMenuItem("Open Drop Zone & Settings...");
            openDropItem.Click += (s, e) => ShowDropZone();
            menu.Items.Add(openDropItem);

            var browseItem = new ToolStripMenuItem("Convert File(s)...");
            browseItem.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Multiselect = true, Title = "Select file(s) to convert" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK && dlg.FileNames.Length > 0)
                    {
                        OpenRadialForPaths(dlg.FileNames, null);
                    }
                }
            };
            menu.Items.Add(browseItem);

            menu.Items.Add(new ToolStripSeparator());

            var explorerMenuItem = new ToolStripMenuItem("Explorer Right-Click Menu")
            {
                Checked = ExplorerHelper.IsContextMenuInstalled()
            };
            explorerMenuItem.Click += (s, e) =>
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                if (ExplorerHelper.IsContextMenuInstalled())
                {
                    ExplorerHelper.UninstallContextMenu();
                    explorerMenuItem.Checked = false;
                }
                else
                {
                    ExplorerHelper.InstallContextMenu(exe);
                    explorerMenuItem.Checked = true;
                }
            };
            menu.Items.Add(explorerMenuItem);

            var startupItem = new ToolStripMenuItem("Start with Windows")
            {
                Checked = ExplorerHelper.IsStartupEnabled()
            };
            startupItem.Click += (s, e) =>
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                bool next = !ExplorerHelper.IsStartupEnabled();
                ExplorerHelper.SetStartupEnabled(next, exe);
                startupItem.Checked = next;
            };
            menu.Items.Add(startupItem);

            var selectOutputItem = new ToolStripMenuItem("Highlight Output in Explorer")
            {
                Checked = _settings.SelectOutputInExplorer
            };
            selectOutputItem.Click += (s, e) =>
            {
                _settings.SelectOutputInExplorer = !_settings.SelectOutputInExplorer;
                _settings.Save();
                selectOutputItem.Checked = _settings.SelectOutputInExplorer;
            };
            menu.Items.Add(selectOutputItem);

            var qualityMenu = new ToolStripMenuItem("Default Quality");
            var qFast = new ToolStripMenuItem("Fast");
            var qBal = new ToolStripMenuItem("Bal");
            var qHq = new ToolStripMenuItem("HQ");
            qFast.Click += (s, e) => _settings.SetQualityPreset(QualityPreset.Fast);
            qBal.Click += (s, e) => _settings.SetQualityPreset(QualityPreset.Bal);
            qHq.Click += (s, e) => _settings.SetQualityPreset(QualityPreset.HQ);
            qualityMenu.DropDownItems.AddRange(new ToolStripItem[] { qFast, qBal, qHq });
            menu.Items.Add(qualityMenu);

            menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => _wpfApp.Shutdown();
            menu.Items.Add(exitItem);

            menu.Opening += (s, e) =>
            {
                headerItem.Text = "RadialConvert · " + _settings.Hotkey;
                explorerMenuItem.Checked = ExplorerHelper.IsContextMenuInstalled();
                startupItem.Checked = ExplorerHelper.IsStartupEnabled();
                selectOutputItem.Checked = _settings.SelectOutputInExplorer;
                var curQ = _settings.GetQualityPreset();
                qFast.Checked = curQ == QualityPreset.Fast;
                qBal.Checked = curQ == QualityPreset.Bal;
                qHq.Checked = curQ == QualityPreset.HQ;
            };

            _trayIcon.ContextMenuStrip = menu;
        }

        private static Icon CreateAppIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var bgBrush = new SolidBrush(Color.FromArgb(15, 23, 42)))
                using (var ringPen = new Pen(Color.FromArgb(56, 189, 248), 2.4f))
                using (var dotBrush = new SolidBrush(Color.FromArgb(14, 165, 233)))
                {
                    g.FillEllipse(bgBrush, 2, 2, 28, 28);
                    g.DrawEllipse(ringPen, 5, 5, 22, 22);
                    g.FillEllipse(dotBrush, 12, 12, 8, 8);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        private static void Cleanup()
        {
            try
            {
                if (_hotkeyWindow != null)
                {
                    UnregisterHotKey(_hotkeyWindow.Handle, HotkeyId);
                    _hotkeyWindow.DestroyHandle();
                }
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
            }
            catch { }
        }

        private sealed class HotkeyWindow : NativeWindow
        {
            public event Action HotkeyPressed;

            public HotkeyWindow()
            {
                CreateHandle(new CreateParams());
            }

            protected override void WndProc(ref Message m)
            {
                const int WM_HOTKEY = 0x0312;
                if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
                {
                    if (HotkeyPressed != null) HotkeyPressed();
                }
                base.WndProc(ref m);
            }
        }
    }
}
