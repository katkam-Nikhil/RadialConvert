using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using Microsoft.Win32;

namespace RadialConvert
{
    public static class ExplorerHelper
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        private const string ContextMenuKeyFiles = @"Software\Classes\*\shell\RadialConvert";
        private const string ContextMenuKeyDirs = @"Software\Classes\Directory\shell\RadialConvert";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegName = "RadialConvert";

        public static bool TryGetExplorerSelection(out string[] paths, out Point? anchorScreenPx)
        {
            paths = new string[0];
            anchorScreenPx = null;

            IntPtr fgHwnd = GetForegroundWindow();
            if (fgHwnd == IntPtr.Zero) return false;

            var clsSb = new StringBuilder(256);
            GetClassName(fgHwnd, clsSb, clsSb.Capacity);
            string cls = clsSb.ToString();

            bool isExplorerWindow = cls == "CabinetWClass" || cls == "ExploreWClass";
            bool isDesktop = cls == "Progman" || cls == "WorkerW";
            if (!isExplorerWindow && !isDesktop) return false;

            // Try UIAutomation to get the focused item's name & bounding rectangle
            string focusedName = null;
            try
            {
                var focused = AutomationElement.FocusedElement;
                if (focused != null)
                {
                    focusedName = focused.Current.Name;
                    var rect = focused.Current.BoundingRectangle;
                    if (!rect.IsEmpty && rect.Width > 0 && rect.Height > 0 && rect.Width < 900 && rect.Height < 500)
                    {
                        anchorScreenPx = new Point(rect.Left + rect.Width / 2.0, rect.Top + rect.Height / 2.0);
                    }
                }
            }
            catch { }

            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return false;
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic windows = shell.Windows();

                List<string> bestPaths = null;
                long fgVal = fgHwnd.ToInt64();

                int count = windows.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic win = null;
                    try
                    {
                        win = windows.Item(i);
                        if (win == null) continue;
                        long winHwnd = Convert.ToInt64(win.HWND);
                        if (isExplorerWindow && winHwnd != fgVal) continue;

                        dynamic doc = win.Document;
                        if (doc == null) continue;
                        dynamic selected = doc.SelectedItems();
                        if (selected == null) continue;

                        var items = new List<string>();
                        bool matchesFocused = false;
                        foreach (dynamic item in selected)
                        {
                            string itemPath = item.Path;
                            if (!string.IsNullOrEmpty(itemPath) && (File.Exists(itemPath) || Directory.Exists(itemPath)))
                            {
                                items.Add(itemPath);
                                if (!string.IsNullOrEmpty(focusedName))
                                {
                                    string fn = Path.GetFileName(itemPath);
                                    string noExt = Path.GetFileNameWithoutExtension(itemPath);
                                    if (string.Equals(fn, focusedName, StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(noExt, focusedName, StringComparison.OrdinalIgnoreCase))
                                    {
                                        matchesFocused = true;
                                    }
                                }
                            }
                        }

                        if (items.Count > 0)
                        {
                            if (matchesFocused)
                            {
                                bestPaths = items;
                                break;
                            }
                            if (bestPaths == null) bestPaths = items;
                        }
                    }
                    catch { }
                }

                if (bestPaths != null && bestPaths.Count > 0)
                {
                    paths = bestPaths.ToArray();
                    if (!anchorScreenPx.HasValue)
                    {
                        RECT wr;
                        if (GetWindowRect(fgHwnd, out wr))
                        {
                            var cur = System.Windows.Forms.Cursor.Position;
                            if (cur.X >= wr.Left && cur.X <= wr.Right && cur.Y >= wr.Top && cur.Y <= wr.Bottom)
                                anchorScreenPx = new Point(cur.X, cur.Y);
                            else
                                anchorScreenPx = new Point((wr.Left + wr.Right) / 2.0, (wr.Top + wr.Bottom) / 2.0);
                        }
                    }
                    return true;
                }
            }
            catch { }

            return false;
        }

        public static void SelectInExplorer(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = string.Format("/select,\"{0}\"", path),
                    UseShellExecute = true
                });
            }
            catch { }
        }

        public static bool IsContextMenuInstalled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(ContextMenuKeyFiles))
                {
                    return key != null;
                }
            }
            catch { return false; }
        }

        public static void InstallContextMenu(string exePath)
        {
            string command = string.Format("\"{0}\" --file \"%1\"", exePath);
            InstallMenuKey(ContextMenuKeyFiles, exePath, command);
            InstallMenuKey(ContextMenuKeyDirs, exePath, command);
        }

        private static void InstallMenuKey(string subKeyPath, string exePath, string command)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(subKeyPath))
            {
                key.SetValue("", "Convert with RadialConvert");
                key.SetValue("Icon", exePath + ",0");
            }
            using (var cmdKey = Registry.CurrentUser.CreateSubKey(subKeyPath + @"\command"))
            {
                cmdKey.SetValue("", command);
            }
        }

        public static void UninstallContextMenu()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(ContextMenuKeyFiles, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(ContextMenuKeyDirs, false); } catch { }
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    return key != null && key.GetValue(AppRegName) != null;
                }
            }
            catch { return false; }
        }

        public static void SetStartupEnabled(bool enable, string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enable) key.SetValue(AppRegName, string.Format("\"{0}\" --tray", exePath));
                    else key.DeleteValue(AppRegName, false);
                }
            }
            catch { }
        }
    }
}
