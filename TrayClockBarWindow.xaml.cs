using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TehranWidget.Services;

namespace TehranWidget
{
    public partial class TrayClockBarWindow : Window
    {
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_POPUP = 0x80000000L;
        private const long WS_CHILD = 0x40000000L;
        private const long WS_CLIPSIBLINGS = 0x04000000L;
        private const long WS_EX_TOPMOST = 0x00000008L;

        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private readonly TehranClockService _clockService;
        private readonly IntPtr _mainWindowHwnd;
        private readonly bool _previewMode;
        private readonly DispatcherTimer _guardTimer;

        private IntPtr _hwnd;
        private HwndSource? _hwndSource;
        private IntPtr _fgHook;
        private IntPtr _trayLocHook;
        private WinEventDelegate? _fgDelegate;
        private WinEventDelegate? _trayLocDelegate;

        private bool _isDockedInTaskbar;
        private IntPtr _dockedTaskbarHwnd;
        private int _lastDockX = int.MinValue;
        private int _lastDockY = int.MinValue;
        private int _lastDockW = int.MinValue;
        private int _lastDockH = int.MinValue;

        private string _placementMode = "OverClock";
        private int _offsetX;
        private bool _isHiddenForFullscreen;
        private bool _isHovered;

        private Color _overClockBgColor = Color.FromRgb(22, 29, 42);
        private bool _isLightTaskbar;

        private int _lastTrayLeftPx = int.MinValue;
        private int _lastTrayTopPx = int.MinValue;
        private int _lastTaskbarRightPx = int.MinValue;

        public event Action? ShowMainWidgetRequested;
        public event Action? OpenSettingsRequested;
        public event Action? HideTrayClockBarRequested;
        public event Action? ExitRequested;

        public TrayClockBarWindow(TehranClockService clockService, IntPtr mainWindowHwnd, bool previewMode = false)
        {
            InitializeComponent();
            _clockService = clockService;
            _mainWindowHwnd = mainWindowHwnd;
            _previewMode = previewMode;

            // Lightweight Z-order & tray-position guard timer
            _guardTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(600)
            };
            _guardTimer.Tick += (_, _) => RunLightweightGuardTick();

            SourceInitialized += OnSourceInitialized;
            Closing += OnClosing;
            Closed += OnClosed;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            DesktopWindowHelper.ApplyToolWindowNoActivateStyle(_hwnd);
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource?.AddHook(WndProcHook);

            ApplyPlacementStyle(_placementMode);

            if (!_previewMode)
            {
                TryDockIntoTaskbar();
            }

            RepositionOnTaskbar(force: true);

            if (!_previewMode)
            {
                _fgDelegate = OnForegroundChanged;
                _fgHook = SetWinEventHook(
                    EVENT_SYSTEM_FOREGROUND,
                    EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _fgDelegate,
                    0,
                    0,
                    WINEVENT_OUTOFCONTEXT);

                if (_placementMode == "LeftOfTray")
                {
                    StartLeftOfTrayHook();
                }

                _guardTimer.Start();
                SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
                SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
            }
        }

        /// <summary>
        /// Docks this window as a direct WS_CHILD of Shell_TrayWnd (above DesktopWindowContentBridge)
        /// so it rides with the Windows 11 taskbar in Z-order even when Start Menu, Search, or
        /// Notification Center are open, and automatically hides with the taskbar in fullscreen apps.
        /// Falls back seamlessly to a top-level HWND_TOPMOST overlay if SetParent fails.
        /// </summary>
        private bool TryDockIntoTaskbar()
        {
            if (_previewMode || _hwnd == IntPtr.Zero) return false;

            IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
            if (taskbarHwnd == IntPtr.Zero || !IsWindow(taskbarHwnd))
            {
                _isDockedInTaskbar = false;
                _dockedTaskbarHwnd = IntPtr.Zero;
                return false;
            }

            long origStyle = GetWindowLongPtr(_hwnd, GWL_STYLE).ToInt64();
            long origExStyle = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();

            long childStyle = (origStyle & ~WS_POPUP) | WS_CHILD | WS_CLIPSIBLINGS;
            long childExStyle = origExStyle & ~WS_EX_TOPMOST;

            SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(childStyle));
            SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(childExStyle));

            IntPtr prevParent = SetParent(_hwnd, taskbarHwnd);
            if (prevParent == IntPtr.Zero && GetParent(_hwnd) != taskbarHwnd)
            {
                // Roll back to top-level overlay mode
                SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(origStyle));
                SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(origExStyle));
                _isDockedInTaskbar = false;
                _dockedTaskbarHwnd = IntPtr.Zero;
                return false;
            }

            _isDockedInTaskbar = true;
            _dockedTaskbarHwnd = taskbarHwnd;
            _lastDockX = _lastDockY = _lastDockW = _lastDockH = int.MinValue;
            SizeToContent = SizeToContent.Manual;
            return true;
        }

        public void ApplyPlacementMode(string placementMode, int offsetX)
        {
            _placementMode = string.IsNullOrWhiteSpace(placementMode) ? "OverClock" : placementMode;
            _offsetX = offsetX;
            ApplyPlacementStyle(_placementMode);

            if (!_previewMode && IsLoaded)
            {
                if (_placementMode == "LeftOfTray")
                {
                    StartLeftOfTrayHook();
                }
                else
                {
                    StopLeftOfTrayHook();
                }
            }

            RepositionOnTaskbar(force: true);
        }

        public void UpdateDisplay(DateTime tehranNow, bool use24Hour, string dateFormat, string placementMode, int offsetX)
        {
            bool modeChanged = !string.Equals(_placementMode, placementMode, StringComparison.OrdinalIgnoreCase);
            _placementMode = string.IsNullOrWhiteSpace(placementMode) ? "OverClock" : placementMode;
            _offsetX = offsetX;

            string timeText = use24Hour
                ? tehranNow.ToString("HH:mm", CultureInfo.InvariantCulture)
                : tehranNow.ToString("h:mm tt", CultureInfo.InvariantCulture);

            bool isThreeLine = string.Equals(dateFormat, "ThreeLineNumeric", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(dateFormat, "ThreeLineName", StringComparison.OrdinalIgnoreCase);

            string dateText;
            string gregText = "";
            if (string.Equals(dateFormat, "ThreeLineNumeric", StringComparison.OrdinalIgnoreCase))
            {
                dateText = _clockService.FormatCompactNumericJalali(tehranNow);
                gregText = _clockService.FormatCompactNumericGregorian(tehranNow);
            }
            else if (string.Equals(dateFormat, "ThreeLineName", StringComparison.OrdinalIgnoreCase))
            {
                dateText = _clockService.FormatShortNameJalali(tehranNow);
                gregText = _clockService.FormatGregorian(tehranNow);
            }
            else if (string.Equals(dateFormat, "TwoLineBoth", StringComparison.OrdinalIgnoreCase))
            {
                dateText = _clockService.FormatTwoLineBothDates(tehranNow);
            }
            else if (string.Equals(dateFormat, "ShortName", StringComparison.OrdinalIgnoreCase))
            {
                dateText = _clockService.FormatShortNameJalali(tehranNow);
            }
            else
            {
                dateText = _clockService.FormatCompactNumericJalali(tehranNow);
            }

            bool layoutChanged = (TrayGregorianText.Visibility == Visibility.Visible) != isThreeLine;
            bool sizeChanged = layoutChanged ||
                               TrayTimeText.Text.Length != timeText.Length ||
                               TrayDateText.Text.Length != dateText.Length ||
                               TrayGregorianText.Text.Length != gregText.Length;

            if (isThreeLine)
            {
                TrayPillBorder.Padding = new Thickness(8, 1.5, 8, 1.5);
                TrayTimeText.FontSize = 11.5;
                TrayTimeText.LineHeight = 13.0;
                TrayDateText.FontSize = 9.8;
                TrayDateText.LineHeight = 11.5;
                TrayDateText.Margin = new Thickness(0, 0.5, 0, 0);
                TrayGregorianText.Visibility = Visibility.Visible;
            }
            else
            {
                TrayPillBorder.Padding = new Thickness(8, 3, 8, 3);
                TrayTimeText.FontSize = 12.5;
                TrayTimeText.LineHeight = 15.0;
                TrayDateText.FontSize = 10.5;
                TrayDateText.LineHeight = 13.0;
                TrayDateText.Margin = new Thickness(0, 1, 0, 0);
                TrayGregorianText.Visibility = Visibility.Collapsed;
            }

            TrayTimeText.Text = timeText;
            TrayDateText.Text = dateText;
            TrayGregorianText.Text = gregText;
            TrayPillBorder.ToolTip = $"Tehran Time · {_clockService.FormatFullJalali(tehranNow)}\n{_clockService.FormatGregorian(tehranNow)} · Click: Calendar & Notifications · Right-click: Menu";

            if (modeChanged)
            {
                ApplyPlacementMode(_placementMode, _offsetX);
                return;
            }

            if (IsLoaded && (sizeChanged || Math.Abs(MeasureContentWidthDip() - Width) > 0.5))
            {
                UpdateLayout();
                RepositionOnTaskbar(force: true);
            }
        }

        public void UpdateOffset(int offsetX)
        {
            _offsetX = offsetX;
            RepositionOnTaskbar(force: true);
        }

        private void ApplyPlacementStyle(string placementMode)
        {
            _overClockBgColor = TaskbarGeometryHelper.SampleTaskbarBackgroundColor(out _isLightTaskbar);
            UpdateBackgroundBrush();

            if (_isLightTaskbar)
            {
                TrayTimeText.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                TrayDateText.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
                TrayGregorianText.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            }
            else
            {
                TrayTimeText.Foreground = Brushes.White;
                TrayDateText.Foreground = new SolidColorBrush(Color.FromRgb(220, 232, 250));
                TrayGregorianText.Foreground = new SolidColorBrush(Color.FromRgb(156, 176, 206));
            }
        }

        private void UpdateBackgroundBrush()
        {
            if (string.Equals(_placementMode, "OverClock", StringComparison.OrdinalIgnoreCase))
            {
                if (_isHovered)
                {
                    TrayPillBorder.Background = _isLightTaskbar
                        ? new SolidColorBrush(Color.FromRgb(220, 228, 238))
                        : new SolidColorBrush(Color.FromRgb(
                            (byte)Math.Min(255, _overClockBgColor.R + 18),
                            (byte)Math.Min(255, _overClockBgColor.G + 18),
                            (byte)Math.Min(255, _overClockBgColor.B + 22)));
                }
                else
                {
                    TrayPillBorder.Background = new SolidColorBrush(_overClockBgColor);
                }
            }
            else
            {
                TrayPillBorder.Background = _isHovered
                    ? new SolidColorBrush(_isLightTaskbar ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255))
                    : new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            }
        }

        private double MeasureContentWidthDip()
        {
            TrayPillBorder.Measure(new Size(double.PositiveInfinity, Height));
            double desired = Math.Ceiling(TrayPillBorder.DesiredSize.Width);
            return Math.Max(MinWidth, desired > 10 ? desired : (ActualWidth > 10 ? ActualWidth : MinWidth));
        }

        public void RepositionOnTaskbar(bool force = false)
        {
            if (_previewMode || _hwnd == IntPtr.Zero) return;

            double dpiX = 1.0;
            double dpiY = 1.0;
            PresentationSource? src = PresentationSource.FromVisual(this);
            if (src?.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            if (TaskbarGeometryHelper.TryGetTrayNotifyRect(out var tbRect, out var tnRect))
            {
                _lastTrayLeftPx = tnRect.Left;
                _lastTrayTopPx = tnRect.Top;
                _lastTaskbarRightPx = tbRect.Right;
            }

            double wDip = MeasureContentWidthDip();
            double hDip = Height;

            if (_isDockedInTaskbar)
            {
                var calc = TaskbarGeometryHelper.CalculateTaskbarRelativeRectPx(
                    _placementMode, wDip, hDip, dpiX, dpiY, _offsetX);
                if (calc.Ok)
                {
                    if (calc.TaskbarHwnd != _dockedTaskbarHwnd || GetParent(_hwnd) != calc.TaskbarHwnd)
                    {
                        TryDockIntoTaskbar();
                    }

                    if (_isDockedInTaskbar)
                    {
                        if (Math.Abs(Width - wDip) > 0.5)
                        {
                            Width = wDip;
                            UpdateLayout();
                        }
                        bool rectChanged = force ||
                                           calc.RelXPx != _lastDockX ||
                                           calc.RelYPx != _lastDockY ||
                                           calc.WidthPx != _lastDockW ||
                                           calc.HeightPx != _lastDockH;
                        if (rectChanged)
                        {
                            _lastDockX = calc.RelXPx;
                            _lastDockY = calc.RelYPx;
                            _lastDockW = calc.WidthPx;
                            _lastDockH = calc.HeightPx;
                            SetWindowPos(
                                _hwnd,
                                HWND_TOP,
                                calc.RelXPx,
                                calc.RelYPx,
                                calc.WidthPx,
                                calc.HeightPx,
                                SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_FRAMECHANGED);
                        }
                        else
                        {
                            EnsureAboveTaskbar();
                        }
                        return;
                    }
                }
            }

            // Fallback: top-level HWND_TOPMOST overlay
            (double leftDip, double topDip) = TaskbarGeometryHelper.CalculateTrayClockPosition(
                _placementMode, wDip, hDip, dpiX, dpiY, _offsetX);
            Left = leftDip;
            Top = topDip;
            EnsureAboveTaskbar();
        }

        private void EnsureAboveTaskbar()
        {
            if (_hwnd == IntPtr.Zero || _previewMode) return;

            if (_isDockedInTaskbar)
            {
                SetWindowPos(_hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            else if (!_isHiddenForFullscreen)
            {
                SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }

        private void RunLightweightGuardTick()
        {
            if (_hwnd == IntPtr.Zero || _previewMode) return;

            if (_isDockedInTaskbar)
            {
                IntPtr currentTaskbar = FindWindow("Shell_TrayWnd", null);
                if (currentTaskbar != IntPtr.Zero &&
                    (currentTaskbar != _dockedTaskbarHwnd || GetParent(_hwnd) != currentTaskbar))
                {
                    if (TryDockIntoTaskbar())
                    {
                        ApplyPlacementStyle(_placementMode);
                        RepositionOnTaskbar(force: true);
                    }
                    return;
                }

                // Keep our child clock at the top of Shell_TrayWnd (above DesktopWindowContentBridge)
                if (_dockedTaskbarHwnd != IntPtr.Zero && GetTopWindow(_dockedTaskbarHwnd) != _hwnd)
                {
                    EnsureAboveTaskbar();
                }

                if (_placementMode == "LeftOfTray")
                {
                    SyncPositionIfTrayRectChanged();
                }
                return;
            }

            // Fallback top-level mode guard
            bool fullscreen = TaskbarGeometryHelper.IsFullscreenAppActive(_mainWindowHwnd, _hwnd);
            if (fullscreen && !_isHiddenForFullscreen)
            {
                _isHiddenForFullscreen = true;
                Hide();
                return;
            }

            if (!fullscreen && _isHiddenForFullscreen)
            {
                _isHiddenForFullscreen = false;
                Show();
                RepositionOnTaskbar(force: true);
                return;
            }

            if (!_isHiddenForFullscreen)
            {
                if (TaskbarGeometryHelper.IsTaskbarAboveWindow(_hwnd))
                {
                    EnsureAboveTaskbar();
                }

                if (_placementMode == "LeftOfTray")
                {
                    SyncPositionIfTrayRectChanged();
                }
            }
        }

        private void SyncPositionIfTrayRectChanged()
        {
            if (_previewMode || _placementMode != "LeftOfTray") return;

            if (TaskbarGeometryHelper.TryGetTrayNotifyRect(out var tbRect, out var tnRect))
            {
                if (tnRect.Left != _lastTrayLeftPx ||
                    tnRect.Top != _lastTrayTopPx ||
                    tbRect.Right != _lastTaskbarRightPx)
                {
                    RepositionOnTaskbar(force: true);
                }
            }
        }

        private void StartLeftOfTrayHook()
        {
            if (_trayLocHook == IntPtr.Zero &&
                TaskbarGeometryHelper.TryGetTrayHandles(out _, out _, out uint trayThreadId, out uint explorerPid) &&
                explorerPid != 0 && trayThreadId != 0)
            {
                _trayLocDelegate ??= OnTrayLocationChanged;
                _trayLocHook = SetWinEventHook(
                    EVENT_OBJECT_LOCATIONCHANGE,
                    EVENT_OBJECT_LOCATIONCHANGE,
                    IntPtr.Zero,
                    _trayLocDelegate,
                    explorerPid,
                    trayThreadId,
                    WINEVENT_OUTOFCONTEXT);
            }
        }

        private void StopLeftOfTrayHook()
        {
            if (_trayLocHook != IntPtr.Zero)
            {
                UnhookWinEvent(_trayLocHook);
                _trayLocHook = IntPtr.Zero;
            }
        }

        private void OnTrayLocationChanged(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (idObject == 0 && _placementMode == "LeftOfTray")
            {
                SyncPositionIfTrayRectChanged();
            }
        }

        private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ApplyPlacementStyle(_placementMode);
                RepositionOnTaskbar(force: true);
            });
        }

        private void SystemEvents_UserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color)
            {
                Dispatcher.BeginInvoke(() => ApplyPlacementStyle(_placementMode));
            }
        }

        private void OnForegroundChanged(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_hwnd == IntPtr.Zero) return;
            RunLightweightGuardTick();
        }

        private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_MOUSEACTIVATE && !_previewMode)
            {
                handled = true;
                return new IntPtr(MA_NOACTIVATE);
            }

            if (msg == WM_WINDOWPOSCHANGING && !_previewMode)
            {
                if (_isDockedInTaskbar)
                {
                    WINDOWPOS wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                    wp.hwndInsertAfter = HWND_TOP;
                    wp.flags &= ~SWP_NOZORDER;
                    Marshal.StructureToPtr(wp, lParam, false);
                }
                else if (!_isHiddenForFullscreen)
                {
                    WINDOWPOS wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                    wp.hwndInsertAfter = HWND_TOPMOST;
                    wp.flags &= ~SWP_NOZORDER;
                    Marshal.StructureToPtr(wp, lParam, false);
                }
            }
            return IntPtr.Zero;
        }

        private void TrayPill_MouseEnter(object sender, MouseEventArgs e)
        {
            _isHovered = true;
            UpdateBackgroundBrush();
        }

        private void TrayPill_MouseLeave(object sender, MouseEventArgs e)
        {
            _isHovered = false;
            UpdateBackgroundBrush();
        }

        private void TrayPill_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                ShowMainWidgetRequested?.Invoke();
            }
        }

        private async void TrayPill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            WindowsShellHelper.ToggleNotificationCenterAndCalendar();
            await Task.Delay(120);
            EnsureAboveTaskbar();
            await Task.Delay(230);
            EnsureAboveTaskbar();
        }

        private void MenuCalendarNotifications_Click(object sender, RoutedEventArgs e) => WindowsShellHelper.ToggleNotificationCenterAndCalendar();
        private void MenuShowWidget_Click(object sender, RoutedEventArgs e) => ShowMainWidgetRequested?.Invoke();
        private void MenuSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsRequested?.Invoke();
        private void MenuHideBar_Click(object sender, RoutedEventArgs e) => HideTrayClockBarRequested?.Invoke();
        private void MenuExit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();

        private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isDockedInTaskbar && _hwnd != IntPtr.Zero && IsWindow(_hwnd))
            {
                _isDockedInTaskbar = false;
                _dockedTaskbarHwnd = IntPtr.Zero;
                SetParent(_hwnd, IntPtr.Zero);
            }
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _guardTimer.Stop();
            StopLeftOfTrayHook();
            if (_fgHook != IntPtr.Zero)
            {
                UnhookWinEvent(_fgHook);
                _fgHook = IntPtr.Zero;
            }
            _hwndSource?.RemoveHook(WndProcHook);
            _hwndSource = null;
            if (!_previewMode)
            {
                SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
                SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            }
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
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll")]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetTopWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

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

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(
            uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc,
            uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
    }
}
