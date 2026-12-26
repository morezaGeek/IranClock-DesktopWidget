using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace TehranWidget.Services
{
    public static class DesktopWindowHelper
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_APPWINDOW = 0x00040000;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        public static void ApplyToolWindowNoActivateStyle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            IntPtr exStylePtr = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            long exStyle = exStylePtr.ToInt64();
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            exStyle &= ~((long)WS_EX_APPWINDOW);
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
            IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

        private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
            IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    public static class TaskbarListHelper
    {
        [ComImport]
        [Guid("56FDF342-FD6D-11d0-958A-006097C9A090")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
        }

        [ComImport]
        [Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
        private class TaskbarList
        {
        }

        public static void SetTaskbarTabVisibility(IntPtr hwnd, bool visible)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                var taskbar = (ITaskbarList)new TaskbarList();
                taskbar.HrInit();
                if (visible)
                {
                    taskbar.AddTab(hwnd);
                }
                else
                {
                    taskbar.DeleteTab(hwnd);
                }
            }
            catch
            {
                // Safe no-op in headless or isolated desktop environments.
            }
        }
    }

    public static class TaskbarGeometryHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        public static bool TryGetTrayHandles(
            out IntPtr taskbarHwnd, out IntPtr trayNotifyHwnd, out uint trayThreadId, out uint explorerPid)
        {
            taskbarHwnd = IntPtr.Zero;
            trayNotifyHwnd = IntPtr.Zero;
            trayThreadId = 0;
            explorerPid = 0;

            try
            {
                taskbarHwnd = FindWindow("Shell_TrayWnd", null);
                if (taskbarHwnd == IntPtr.Zero) return false;

                trayNotifyHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
                IntPtr target = trayNotifyHwnd != IntPtr.Zero ? trayNotifyHwnd : taskbarHwnd;
                trayThreadId = GetWindowThreadProcessId(target, out explorerPid);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryGetTrayNotifyRect(out RECT tbRect, out RECT tnRect)
        {
            tbRect = default;
            tnRect = default;
            try
            {
                IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
                if (taskbarHwnd == IntPtr.Zero || !GetWindowRect(taskbarHwnd, out tbRect)) return false;

                IntPtr trayNotifyHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
                if (trayNotifyHwnd != IntPtr.Zero && GetWindowRect(trayNotifyHwnd, out tnRect))
                {
                    return true;
                }

                tnRect = new RECT
                {
                    Left = tbRect.Right - 160,
                    Top = tbRect.Top,
                    Right = tbRect.Right,
                    Bottom = tbRect.Bottom
                };
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static (bool Ok, IntPtr TaskbarHwnd, int RelXPx, int RelYPx, int WidthPx, int HeightPx) CalculateTaskbarRelativeRectPx(
            string placementMode, double barWidthDip, double barHeightDip, double dpiScaleX, double dpiScaleY, int offsetX)
        {
            IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
            if (taskbarHwnd == IntPtr.Zero || !GetWindowRect(taskbarHwnd, out RECT tbRect))
            {
                return (false, IntPtr.Zero, 0, 0, 0, 0);
            }

            int tbWidthPx = Math.Max(1, tbRect.Right - tbRect.Left);
            int tbHeightPx = Math.Max(1, tbRect.Bottom - tbRect.Top);
            int wPx = Math.Max(1, (int)Math.Round(barWidthDip * dpiScaleX));
            int hPx = Math.Min(tbHeightPx, Math.Max(1, (int)Math.Round(barHeightDip * dpiScaleY)));
            int relYPx = Math.Max(0, (tbHeightPx - hPx) / 2);
            int offsetPx = (int)Math.Round(offsetX * dpiScaleX);

            int relXPx;
            if (string.Equals(placementMode, "LeftOfTray", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr trayNotifyHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
                int trayLeftRelPx = (trayNotifyHwnd != IntPtr.Zero && GetWindowRect(trayNotifyHwnd, out RECT tnRect))
                    ? (tnRect.Left - tbRect.Left)
                    : tbWidthPx - (int)Math.Round(160.0 * dpiScaleX);
                int gapPx = (int)Math.Round(6.0 * dpiScaleX);
                relXPx = trayLeftRelPx - wPx - gapPx + offsetPx;
            }
            else
            {
                int marginRightPx = (int)Math.Round(8.0 * dpiScaleX);
                relXPx = tbWidthPx - wPx - marginRightPx + offsetPx;
            }

            int minX = 4;
            int maxX = tbWidthPx - wPx - 2;
            if (maxX >= minX)
            {
                relXPx = Math.Max(minX, Math.Min(maxX, relXPx));
            }
            return (true, taskbarHwnd, relXPx, relYPx, wPx, hPx);
        }

        public static (double LeftDip, double TopDip) CalculateTrayClockPosition(
            string placementMode, double barWidthDip, double barHeightDip, double dpiScaleX, double dpiScaleY, int offsetX)
        {
            if (TryGetTrayNotifyRect(out RECT tbRect, out RECT tnRect))
            {
                double tbLeftDip = tbRect.Left / dpiScaleX;
                double tbRightDip = tbRect.Right / dpiScaleX;
                double taskbarTopDip = tbRect.Top / dpiScaleY;
                double taskbarHeightDip = (tbRect.Bottom - tbRect.Top) / dpiScaleY;
                double topDip = taskbarTopDip + Math.Max(0.0, (taskbarHeightDip - barHeightDip) / 2.0);

                double leftDip;
                if (string.Equals(placementMode, "LeftOfTray", StringComparison.OrdinalIgnoreCase))
                {
                    // Left of TrayNotifyWnd (dynamically tracks open/closed tray icons)
                    leftDip = (tnRect.Left / dpiScaleX) - barWidthDip - 6.0 + offsetX;
                }
                else
                {
                    // "OverClock": Right next to Sound & Network icons (covers native clock slot, keeps Show Desktop edge accessible)
                    leftDip = tbRightDip - barWidthDip - 8.0 + offsetX;
                }

                double minLeft = tbLeftDip + 4.0;
                double maxLeft = tbRightDip - barWidthDip - 2.0;
                if (maxLeft >= minLeft)
                {
                    leftDip = Math.Max(minLeft, Math.Min(maxLeft, leftDip));
                }
                return (leftDip, topDip);
            }

            Rect workArea = SystemParameters.WorkArea;
            double fallbackLeft = string.Equals(placementMode, "LeftOfTray", StringComparison.OrdinalIgnoreCase)
                ? workArea.Right - barWidthDip - 220.0 + offsetX
                : workArea.Right - barWidthDip - 8.0 + offsetX;
            double fallbackTop = workArea.Bottom + 3.0;
            return (fallbackLeft, fallbackTop);
        }

        public static System.Windows.Media.Color SampleTaskbarBackgroundColor(out bool isLightTaskbar)
        {
            isLightTaskbar = false;
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);
                if (key?.GetValue("SystemUsesLightTheme") is int lightVal && lightVal == 1)
                {
                    isLightTaskbar = true;
                }
            }
            catch
            {
                // Default to dark taskbar.
            }

            try
            {
                IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
                if (taskbarHwnd != IntPtr.Zero && GetWindowRect(taskbarHwnd, out RECT tbRect))
                {
                    IntPtr hdc = GetDC(IntPtr.Zero);
                    if (hdc != IntPtr.Zero)
                    {
                        try
                        {
                            uint pixel = GetPixel(hdc, tbRect.Right - 4, tbRect.Top + 4);
                            if (pixel != 0xFFFFFFFF) // CLR_INVALID
                            {
                                byte r = (byte)(pixel & 0xFF);
                                byte g = (byte)((pixel >> 8) & 0xFF);
                                byte b = (byte)((pixel >> 16) & 0xFF);
                                // Avoid pure black fallback artifact if occluded
                                if (r + g + b > 12)
                                {
                                    return System.Windows.Media.Color.FromRgb(r, g, b);
                                }
                            }
                        }
                        finally
                        {
                            ReleaseDC(IntPtr.Zero, hdc);
                        }
                    }
                }
            }
            catch
            {
                // Fallback below.
            }

            return isLightTaskbar
                ? System.Windows.Media.Color.FromRgb(237, 242, 247)
                : System.Windows.Media.Color.FromRgb(22, 29, 42);
        }

        private static readonly HashSet<string> ShellWindowClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "WorkerW",
            "Progman",
            "Windows.UI.Core.CoreWindow",
            "Shell_InputSwitchTopLevelWindow",
            "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland",
            "Xaml_WindowedPopupClass",
            "ControlCenterWindow",
            "TaskListThumbnailWnd",
            "ForegroundStaging"
        };

        private static readonly HashSet<string> ShellProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer",
            "ShellExperienceHost",
            "SearchHost",
            "StartMenuExperienceHost",
            "ShellHost",
            "LockApp"
        };

        public static bool IsFullscreenAppActive(IntPtr ownMainHwnd, IntPtr ownBarHwnd)
        {
            try
            {
                if (SHQueryUserNotificationState(out int state) == 0)
                {
                    // QUNS_RUNNING_D3D_FULL_SCREEN (3) or QUNS_PRESENTATION_MODE (4)
                    if (state == 3 || state == 4)
                    {
                        return true;
                    }
                }

                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == ownMainHwnd || fg == ownBarHwnd) return false;

                string cls = GetWindowClassName(fg);
                if (ShellWindowClasses.Contains(cls)) return false;

                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                if (pid != 0)
                {
                    try
                    {
                        using Process proc = Process.GetProcessById((int)pid);
                        if (ShellProcessNames.Contains(proc.ProcessName)) return false;
                    }
                    catch { }
                }

                if (GetWindowRect(fg, out RECT r))
                {
                    int w = r.Right - r.Left;
                    int h = r.Bottom - r.Top;
                    int screenW = GetSystemMetrics(0); // SM_CXSCREEN
                    int screenH = GetSystemMetrics(1); // SM_CYSCREEN
                    if (r.Left <= 0 && r.Top <= 0 && w >= screenW && h >= screenH)
                    {
                        // Only treat borderless/captionless full-screen windows as true fullscreen
                        const int GWL_STYLE = -16;
                        const long WS_CAPTION = 0x00C00000L;
                        long style = (IntPtr.Size == 8 ? GetWindowLongPtr64(fg, GWL_STYLE).ToInt64() : GetWindowLong32(fg, GWL_STYLE));
                        return (style & WS_CAPTION) != WS_CAPTION;
                    }
                }
            }
            catch
            {
                // Safe default.
            }
            return false;
        }

        public static bool IsTaskbarAboveWindow(IntPtr windowHwnd)
        {
            if (windowHwnd == IntPtr.Zero) return false;
            try
            {
                IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
                if (taskbarHwnd == IntPtr.Zero) return false;

                const uint GW_HWNDPREV = 3;
                IntPtr cur = GetWindow(windowHwnd, GW_HWNDPREV);
                int steps = 0;
                while (cur != IntPtr.Zero && steps < 200)
                {
                    if (cur == taskbarHwnd) return true;
                    cur = GetWindow(cur, GW_HWNDPREV);
                    steps++;
                }
            }
            catch
            {
                // Safe default.
            }
            return false;
        }

        public static string GetWindowClassName(IntPtr hwnd)
        {
            var sb = new StringBuilder(64);
            GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string? lpszWindow);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern uint GetPixel(IntPtr hdc, int nXPos, int nYPos);
    }

    public sealed class DesktopLayerManager : IDisposable
    {
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private readonly Window _window;
        private IntPtr _hwnd;
        private HwndSource? _hwndSource;
        private IntPtr _winEventHook;
        private WinEventDelegate? _winEventDelegate;
        private uint _taskbarCreatedMsg;

        private string _layerMode = "Desktop";
        private bool _showInTaskbarButton;
        private bool _elevatedForShowDesktop;
        private bool _contextMenuOpen;
        private bool _deferBottomUntilFocusLost = true;

        public event Action? TaskbarRestarted;

        public DesktopLayerManager(Window window)
        {
            _window = window;
            _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
        }

        public void Attach(string initialLayerMode, bool showInTaskbarButton)
        {
            _layerMode = initialLayerMode;
            _showInTaskbarButton = showInTaskbarButton;
            _hwnd = new WindowInteropHelper(_window).Handle;
            if (_hwnd == IntPtr.Zero) return;

            TaskbarListHelper.SetTaskbarTabVisibility(_hwnd, _showInTaskbarButton);

            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource?.AddHook(WndProcHook);

            ApplyLayerMode(_layerMode, forceImmediate: false);
        }

        public void ApplyTaskbarButtonVisibility(bool showInTaskbarButton)
        {
            _showInTaskbarButton = showInTaskbarButton;
            TaskbarListHelper.SetTaskbarTabVisibility(_hwnd, showInTaskbarButton);
        }

        public void SetContextMenuOpen(bool isOpen)
        {
            _contextMenuOpen = isOpen;
            if (!isOpen && _layerMode == "Desktop" && !_elevatedForShowDesktop && !_deferBottomUntilFocusLost)
            {
                SendToBottom();
            }
        }

        public void ApplyLayerMode(string layerMode, bool forceImmediate = true)
        {
            _layerMode = layerMode;
            if (_hwnd == IntPtr.Zero) return;

            if (layerMode == "Desktop")
            {
                EnsureWinEventHook();
                _window.Topmost = false;
                SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                if (forceImmediate && !_deferBottomUntilFocusLost && !_elevatedForShowDesktop && !_contextMenuOpen)
                {
                    SendToBottom();
                }
            }
            else
            {
                // Low-CPU: unhook WinEventHook when not in Desktop layer mode.
                RemoveWinEventHook();

                if (layerMode == "Topmost")
                {
                    _window.Topmost = true;
                    SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                else // "Normal"
                {
                    _window.Topmost = false;
                    SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            }
        }

        public void BringTemporarilyToFront()
        {
            if (_hwnd == IntPtr.Zero) return;
            _deferBottomUntilFocusLost = true;
            SetWindowPos(_hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
            _window.Activate();
        }

        private void EnsureWinEventHook()
        {
            if (_winEventHook != IntPtr.Zero) return;
            _winEventDelegate ??= OnForegroundChanged;
            _winEventHook = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND,
                EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                _winEventDelegate,
                0,
                0,
                WINEVENT_OUTOFCONTEXT);
        }

        private void RemoveWinEventHook()
        {
            if (_winEventHook == IntPtr.Zero) return;
            UnhookWinEvent(_winEventHook);
            _winEventHook = IntPtr.Zero;
        }

        private void SendToBottom()
        {
            if (_hwnd == IntPtr.Zero) return;
            SetWindowPos(_hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private void OnForegroundChanged(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_hwnd == IntPtr.Zero || _layerMode != "Desktop") return;
            if (hwnd == IntPtr.Zero || hwnd == _hwnd) return;

            _deferBottomUntilFocusLost = false;
            string cls = TaskbarGeometryHelper.GetWindowClassName(hwnd);

            if (cls == "WorkerW" || cls == "Progman")
            {
                _elevatedForShowDesktop = true;
                SetWindowPos(_hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            else
            {
                _elevatedForShowDesktop = false;
                if (!_contextMenuOpen)
                {
                    SendToBottom();
                }
            }
        }

        private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                TaskbarListHelper.SetTaskbarTabVisibility(_hwnd, _showInTaskbarButton);
                TaskbarRestarted?.Invoke();
                return IntPtr.Zero;
            }

            if (msg == WM_WINDOWPOSCHANGING &&
                _layerMode == "Desktop" &&
                !_elevatedForShowDesktop &&
                !_contextMenuOpen &&
                !_deferBottomUntilFocusLost)
            {
                WINDOWPOS wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                wp.hwndInsertAfter = HWND_BOTTOM;
                wp.flags &= ~SWP_NOZORDER;
                Marshal.StructureToPtr(wp, lParam, false);
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            RemoveWinEventHook();
            _hwndSource?.RemoveHook(WndProcHook);
            _hwndSource = null;
        }

        private delegate void WinEventDelegate(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(
            uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc,
            uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
    }

    public static class StartupManager
    {
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppKeyName = "IranClockDesktopWidget";
        private const string LegacyAppKeyName = "TehranDesktopWidget";
        public const string ScheduledTaskName = "IranClockDesktopWidget";

        private static bool? _cachedElevatedTaskExists;

        public static bool IsRegistryStartupEnabled()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
                if (key == null) return false;
                bool hasNew = key.GetValue(AppKeyName) is string valNew && !string.IsNullOrWhiteSpace(valNew);
                bool hasLegacy = key.GetValue(LegacyAppKeyName) is string valOld && !string.IsNullOrWhiteSpace(valOld);
                return hasNew || hasLegacy;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsElevatedStartupEnabled(bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedElevatedTaskExists.HasValue)
            {
                return _cachedElevatedTaskExists.Value;
            }

            try
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Query /TN \"{ScheduledTaskName}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                if (proc != null && proc.WaitForExit(2500))
                {
                    _cachedElevatedTaskExists = proc.ExitCode == 0;
                    return _cachedElevatedTaskExists.Value;
                }
            }
            catch
            {
                // Ignore if schtasks is unavailable.
            }

            _cachedElevatedTaskExists = false;
            return false;
        }

        public static bool IsStartupEnabled()
        {
            return IsElevatedStartupEnabled() || IsRegistryStartupEnabled();
        }

        public static void SetRegistryStartupEnabled(bool enable)
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
                    ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true);
                if (key == null) return;

                key.DeleteValue(LegacyAppKeyName, throwOnMissingValue: false);

                if (enable)
                {
                    string? exePath = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exePath))
                    {
                        key.SetValue(AppKeyName, $"\"{exePath}\"");
                    }
                }
                else
                {
                    key.DeleteValue(AppKeyName, throwOnMissingValue: false);
                }
            }
            catch
            {
                // Ignore registry access failures.
            }
        }

        public static void SetStartupEnabled(bool enable)
        {
            if (enable)
            {
                if (!IsElevatedStartupEnabled())
                {
                    SetRegistryStartupEnabled(true);
                }
            }
            else
            {
                SetRegistryStartupEnabled(false);
                if (IsElevatedStartupEnabled())
                {
                    TryRemoveElevatedStartup(allowUacPrompt: true);
                }
            }
        }

        public static string BuildElevatedTaskXml(string exePath, string userSid)
        {
            string workDir = System.IO.Path.GetDirectoryName(exePath) ?? "";
            string escapedExe = System.Security.SecurityElement.Escape(exePath) ?? exePath;
            string escapedDir = System.Security.SecurityElement.Escape(workDir) ?? workDir;
            string escapedSid = System.Security.SecurityElement.Escape(userSid) ?? userSid;

            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                   "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                   "  <RegistrationInfo>\r\n" +
                   "    <Description>Starts IranClock&amp;DesktopWidget at logon with hardware sensor access (no UAC prompt).</Description>\r\n" +
                   "  </RegistrationInfo>\r\n" +
                   "  <Triggers>\r\n" +
                   "    <LogonTrigger>\r\n" +
                   "      <Enabled>true</Enabled>\r\n" +
                   $"      <UserId>{escapedSid}</UserId>\r\n" +
                   "    </LogonTrigger>\r\n" +
                   "  </Triggers>\r\n" +
                   "  <Principals>\r\n" +
                   "    <Principal id=\"Author\">\r\n" +
                   $"      <UserId>{escapedSid}</UserId>\r\n" +
                   "      <LogonType>InteractiveToken</LogonType>\r\n" +
                   "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
                   "    </Principal>\r\n" +
                   "  </Principals>\r\n" +
                   "  <Settings>\r\n" +
                   "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                   "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                   "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                   "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                   "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                   "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                   "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                   "    <Enabled>true</Enabled>\r\n" +
                   "    <Hidden>false</Hidden>\r\n" +
                   "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                   "    <Priority>7</Priority>\r\n" +
                   "  </Settings>\r\n" +
                   "  <Actions Context=\"Author\">\r\n" +
                   "    <Exec>\r\n" +
                   $"      <Command>{escapedExe}</Command>\r\n" +
                   $"      <WorkingDirectory>{escapedDir}</WorkingDirectory>\r\n" +
                   "    </Exec>\r\n" +
                   "  </Actions>\r\n" +
                   "</Task>\r\n";
        }

        /// <summary>
        /// Registers the zero-UAC elevated logon task. Must be called from an elevated process.
        /// Removes the duplicate HKCU Run key so Windows does not launch the widget twice.
        /// </summary>
        public static bool RegisterElevatedStartupInCurrentProcess()
        {
            try
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath) || !System.IO.File.Exists(exePath)) return false;

                string? userSid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
                if (string.IsNullOrWhiteSpace(userSid)) return false;

                string xml = BuildElevatedTaskXml(exePath, userSid);
                string tempXml = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    $"IranClockTask_{Guid.NewGuid():N}.xml");

                try
                {
                    System.IO.File.WriteAllText(tempXml, xml, Encoding.Unicode);
                    using var proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = "schtasks.exe",
                        Arguments = $"/Create /TN \"{ScheduledTaskName}\" /XML \"{tempXml}\" /F",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    });
                    if (proc != null && proc.WaitForExit(5000) && proc.ExitCode == 0)
                    {
                        // Remove non-elevated Run entry to prevent duplicate startup.
                        SetRegistryStartupEnabled(false);
                        _cachedElevatedTaskExists = true;
                        return true;
                    }
                }
                finally
                {
                    try { System.IO.File.Delete(tempXml); } catch { }
                }
            }
            catch
            {
                // Ignore failures.
            }

            _cachedElevatedTaskExists = IsElevatedStartupEnabled(forceRefresh: true);
            return _cachedElevatedTaskExists.Value;
        }

        public static bool RemoveElevatedStartupInCurrentProcess()
        {
            try
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Delete /TN \"{ScheduledTaskName}\" /F",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                if (proc != null && proc.WaitForExit(5000))
                {
                    _cachedElevatedTaskExists = false;
                    return proc.ExitCode == 0;
                }
            }
            catch
            {
                // Ignore failures.
            }

            _cachedElevatedTaskExists = IsElevatedStartupEnabled(forceRefresh: true);
            return !_cachedElevatedTaskExists.Value;
        }

        public static bool TryRemoveElevatedStartup(bool allowUacPrompt)
        {
            if (HardwareMonitorService.CheckIsElevated())
            {
                return RemoveElevatedStartupInCurrentProcess();
            }

            if (!allowUacPrompt) return false;

            try
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;

                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = "--remove-elevated-startup",
                    UseShellExecute = true,
                    Verb = "runas"
                });
                if (proc != null && proc.WaitForExit(8000))
                {
                    _cachedElevatedTaskExists = IsElevatedStartupEnabled(forceRefresh: true);
                    return !_cachedElevatedTaskExists.Value;
                }
            }
            catch
            {
                // User cancelled UAC or process failed.
            }
            return false;
        }
    }

    public static class WindowsShellHelper
    {
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_LWIN = 0x5B;
        private const ushort VK_N = 0x4E;

        public static void ToggleNotificationCenterAndCalendar()
        {
            try
            {
                INPUT[] inputs =
                {
                    CreateKeyInput(VK_LWIN, isKeyUp: false),
                    CreateKeyInput(VK_N, isKeyUp: false),
                    CreateKeyInput(VK_N, isKeyUp: true),
                    CreateKeyInput(VK_LWIN, isKeyUp: true)
                };
                SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
            }
            catch
            {
                // Ignore if input injection is blocked in restricted desktop.
            }
        }

        private static INPUT CreateKeyInput(ushort vk, bool isKeyUp)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = isKeyUp ? KEYEVENTF_KEYUP : 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, [In] INPUT[] pInputs, int cbSize);
    }
}
