using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TehranWidget.Models;
using TehranWidget.Services;

namespace TehranWidget
{
    public partial class MainWindow : Window
    {
        private readonly TehranClockService _clockService;
        private readonly WeatherService _weatherService;
        private readonly GeocodingService _geocodingService;
        private readonly SettingsService _settingsService;
        private readonly UpdateService _updateService = new UpdateService();
        private readonly WidgetSettings _settings;
        private readonly DesktopLayerManager _layerManager;
        private readonly TrayIconService? _trayService;
        private readonly bool _previewMode;

        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _weatherTimer;
        private readonly DispatcherTimer _retryTimer;
        private readonly DispatcherTimer _updateTimer;
        private readonly DispatcherTimer _hardwareTimer;
        private CancellationTokenSource? _weatherCts;

        private HardwareMonitorService? _hardwareService;
        private HardwareSnapshot? _lastHardwareSnapshot;
        private LaptopPowerSnapshot? _lastPowerInputSnapshot;
        private bool _isSamplingHardware;

        private TrayClockBarWindow? _trayClockBar;
        private SettingsWindow? _settingsWindow;
        private readonly Dictionary<string, MenuItem> _themeMenuItems = new Dictionary<string, MenuItem>(StringComparer.OrdinalIgnoreCase);

        private bool _isLoadingWeather;
        private bool _isUpdatingApp;
        private UpdateInfo? _availableUpdate;
        private string? _loadedCityKey;
        private DateTime _lastWeatherFetchUtc = DateTime.MinValue;
        private WeatherSnapshot? _lastWeatherSnapshot;

        private int _lastSecond = -1;
        private string _lastMinuteKey = "";
        private int _lastDayKey = -1;

        public MainWindow(
            TehranClockService clockService,
            WeatherService weatherService,
            GeocodingService geocodingService,
            SettingsService settingsService,
            WidgetSettings settings,
            bool previewMode = false)
        {
            InitializeComponent();
            BuildContextMenuThemes();

            _clockService = clockService;
            _weatherService = weatherService;
            _geocodingService = geocodingService;
            _settingsService = settingsService;
            _settings = settings;
            _previewMode = previewMode;
            _layerManager = new DesktopLayerManager(this);
            _layerManager.TaskbarRestarted += async () =>
            {
                if (_previewMode || !_settings.ShowTrayClockBar) return;
                await Task.Delay(500);
                await Dispatcher.InvokeAsync(() =>
                {
                    if (_trayClockBar != null)
                    {
                        try { _trayClockBar.Close(); } catch { }
                        _trayClockBar = null;
                    }
                    SyncTrayClockBar();
                });
            };

            if (!previewMode)
            {
                _trayService = new TrayIconService();
                WireTrayEvents();
            }

            _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
            _clockTimer.Tick += ClockTimer_Tick;

            _weatherTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMinutes(30)
            };
            _weatherTimer.Tick += async (_, _) =>
            {
                if (_settings.ShowWeather)
                {
                    await LoadWeatherAsync();
                }
            };

            _retryTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(45)
            };
            _retryTimer.Tick += async (_, _) =>
            {
                _retryTimer.Stop();
                if (_settings.ShowWeather)
                {
                    await LoadWeatherAsync();
                }
            };

            _updateTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromHours(1)
            };
            _updateTimer.Tick += async (_, _) => await CheckForUpdatesSilentAsync();

            _hardwareTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.HardwareRefreshSeconds, 1, 10))
            };
            _hardwareTimer.Tick += async (_, _) => await SampleHardwareAsync();

            SourceInitialized += MainWindow_SourceInitialized;
            ContentRendered += MainWindow_ContentRendered;
            Loaded += MainWindow_Loaded;
            Closed += MainWindow_Closed;
        }

        private void BuildContextMenuThemes()
        {
            MenuThemeSubmenu.Items.Clear();
            var itemStyle = (Style)FindResource("GlassMenuItemStyle");

            foreach (WidgetThemePalette theme in ThemeCatalog.Themes)
            {
                string id = theme.Id;
                var mi = new MenuItem
                {
                    Style = itemStyle,
                    Header = theme.DisplayName,
                    IsCheckable = true
                };
                mi.Click += (_, _) => SetTheme(id);
                _themeMenuItems[id] = mi;
                MenuThemeSubmenu.Items.Add(mi);
            }

            MenuThemeSubmenu.Items.Add(new Separator { Style = (Style)FindResource("GlassMenuSeparatorStyle") });
            var customItem = new MenuItem { Style = itemStyle, Header = "Customize Opacity & Accent..." };
            customItem.Click += (_, _) => OpenSettingsWindow();
            MenuThemeSubmenu.Items.Add(customItem);
        }

        private void MainWindow_SourceInitialized(object? sender, EventArgs e)
        {
            ApplySavedOrDefaultPosition();
            _layerManager.Attach(_settings.LayerMode, _settings.ShowInTaskbarButton);
            ApplyThemeAndAccent();
            ApplyWeatherVisibilityUi();
            ApplyHardwareVisibilityUi();
            ApplyForecastCollapseUi(animate: false);
            UpdateCityLabels();
            SyncMenuAndTrayState();
        }

        private void MainWindow_ContentRendered(object? sender, EventArgs e)
        {
            _layerManager.ApplyTaskbarButtonVisibility(_settings.ShowInTaskbarButton);
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateClockDisplay(force: true);
            ScheduleNextClockTick();

            if (!_previewMode)
            {
                SyncTrayClockBar();
                if (_settings.HideDesktopWidget)
                {
                    Hide();
                }
            }

            if (_settings.ShowWeather)
            {
                _weatherTimer.Start();
                if (!_previewMode)
                {
                    await LoadWeatherAsync();
                }
            }

            if (_settings.ShowHardware && !_previewMode)
            {
                StartHardwareMonitoring();
            }

            if (!_previewMode)
            {
                _updateTimer.Start();
                _ = Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
                    await Dispatcher.InvokeAsync(async () => await CheckForUpdatesSilentAsync());
                });
            }
        }

        public void SimulateUpdateBannerForPreview(string versionTag)
        {
            _availableUpdate = new UpdateInfo
            {
                LatestVersion = new Version(1, 2, 1),
                TagName = versionTag
            };
            UpdateBannerTitle.Text = $"Update Available · {versionTag}";
            UpdateActionBadgeText.Text = "Update";
            UpdateDownloadProgress.Visibility = Visibility.Collapsed;
            UpdateAvailableBanner.Visibility = Visibility.Visible;
        }

        public void SetThemeForPreview(string themeId, double? opacity = null, string? accent = null)
        {
            _settings.Theme = themeId;
            if (opacity.HasValue) _settings.GlassOpacity = opacity.Value;
            if (accent != null) _settings.AccentColor = accent;
            ApplyThemeAndAccent();
            ApplyWeatherVisibilityUi();
            ApplyHardwareVisibilityUi();
        }

        public void SetWeatherVisibleForPreview(bool showWeather)
        {
            _settings.ShowWeather = showWeather;
            ApplyWeatherVisibilityUi();
            ApplyThemeAndAccent();
        }

        public void SetAppearanceForPreview(string contrast, string fontId, bool forecastCollapsed)
        {
            _settings.TextContrast = contrast;
            _settings.FontId = fontId;
            _settings.ForecastCollapsed = forecastCollapsed;
            ApplyThemeAndAccent();
            ApplyForecastCollapseUi(animate: false);
        }

        public void SetHardwareVisibleForPreview(bool showHardware)
        {
            _settings.ShowHardware = showHardware;
            ApplyHardwareVisibilityUi();
            ApplyThemeAndAccent();
        }

        public void SetLaptopPowerForPreview(LaptopPowerSnapshot powerSnap)
        {
            _settings.ShowPowerInput = true;
            _lastPowerInputSnapshot = powerSnap;
            ApplyHardwareVisibilityUi();
            ApplyPowerInputSnapshot(powerSnap);
        }

        public async Task<HardwareSnapshot> SampleHardwareForPreviewAsync()
        {
            EnsureHardwareService();
            await Task.Delay(450);
            HardwareSnapshot snap = await Task.Run(() => _hardwareService!.Sample());
            ApplyHardwareSnapshot(snap);
            return snap;
        }

        public async Task LoadWeatherForPreviewAsync(TimeSpan timeout)
        {
            UpdateClockDisplay(force: true);
            using var cts = new CancellationTokenSource(timeout);
            try
            {
                WeatherSnapshot snapshot = await _weatherService.GetWeatherAsync(_settings.ToCityOption(), cts.Token);
                ApplyWeatherSnapshot(snapshot);
            }
            catch
            {
                UpdatedStatusText.Text = "Offline";
            }
        }

        private void ApplySavedOrDefaultPosition()
        {
            double estWidth = Width;
            double estHeight = ActualHeight > 10 ? ActualHeight : (_settings.ShowWeather ? 540 : 250);

            if (_settings.Left.HasValue && _settings.Top.HasValue)
            {
                (double left, double top) = SettingsService.ClampToVirtualScreen(
                    _settings.Left.Value, _settings.Top.Value, estWidth, estHeight);
                Left = left;
                Top = top;
            }
            else
            {
                (double left, double top) = SettingsService.GetDefaultPosition(estWidth, estHeight);
                Left = left;
                Top = top;
            }
        }

        private void ClockTimer_Tick(object? sender, EventArgs e)
        {
            UpdateClockDisplay(force: false);
            ScheduleNextClockTick();
        }

        private void ScheduleNextClockTick()
        {
            _clockTimer.Stop();
            DateTime now = _clockService.GetTehranNow();

            int delayMs = _settings.ShowSeconds
                ? Math.Max(100, 1000 - now.Millisecond + 25)
                : Math.Max(250, ((60 - now.Second) * 1000) - now.Millisecond + 35);

            _clockTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
            _clockTimer.Start();
        }

        private void UpdateClockDisplay(bool force)
        {
            DateTime tehranNow = _clockService.GetTehranNow();
            string minuteKey = $"{tehranNow.Hour:00}:{tehranNow.Minute:00}:{(_settings.Use24Hour ? 1 : 0)}";
            bool minuteChanged = force || minuteKey != _lastMinuteKey;
            bool dayChanged = force || tehranNow.DayOfYear != _lastDayKey;

            if (minuteChanged)
            {
                _lastMinuteKey = minuteKey;
                if (_settings.Use24Hour)
                {
                    TimeMainText.Text = tehranNow.ToString("HH:mm", CultureInfo.InvariantCulture);
                    AmPmBadge.Visibility = Visibility.Collapsed;
                }
                else
                {
                    TimeMainText.Text = tehranNow.ToString("hh:mm", CultureInfo.InvariantCulture);
                    AmPmText.Text = tehranNow.ToString("tt", CultureInfo.InvariantCulture);
                    AmPmBadge.Visibility = Visibility.Visible;
                }

                _trayClockBar?.UpdateDisplay(
                    tehranNow,
                    _settings.Use24Hour,
                    _settings.TrayDateFormat,
                    _settings.TrayPlacementMode,
                    _settings.TrayClockOffsetX);

                _trayService?.UpdateTooltip(
                    $"{tehranNow.ToString(_settings.Use24Hour ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture)} · Tehran\n{_clockService.FormatFullJalali(tehranNow)}");
            }

            if (_settings.ShowSeconds)
            {
                TimeSecondsText.Visibility = Visibility.Visible;
                if (force || tehranNow.Second != _lastSecond)
                {
                    _lastSecond = tehranNow.Second;
                    TimeSecondsText.Text = tehranNow.ToString(":ss", CultureInfo.InvariantCulture);
                }
            }
            else
            {
                TimeSecondsText.Visibility = Visibility.Collapsed;
            }

            if (dayChanged)
            {
                _lastDayKey = tehranNow.DayOfYear;
                JalaliFullText.Text = _clockService.FormatFullJalali(tehranNow);
                JalaliNumericText.Text = _clockService.FormatNumericJalali(tehranNow);
                GregorianDateText.Text = _clockService.FormatGregorian(tehranNow);
            }
        }

        private async Task LoadWeatherAsync()
        {
            if (_isLoadingWeather) return;
            _isLoadingWeather = true;
            _weatherCts?.Cancel();
            _weatherCts = new CancellationTokenSource();

            try
            {
                UpdatedStatusText.Text = "Updating...";
                CityOption city = _settings.ToCityOption();
                WeatherSnapshot snapshot = await _weatherService.GetWeatherAsync(city, _weatherCts.Token);
                _loadedCityKey = $"{city.Latitude:F2},{city.Longitude:F2}";
                _lastWeatherFetchUtc = DateTime.UtcNow;
                ApplyWeatherSnapshot(snapshot);
                _retryTimer.Stop();
            }
            catch
            {
                UpdatedStatusText.Text = "Retrying shortly";
                if (!_retryTimer.IsEnabled && _settings.ShowWeather)
                {
                    _retryTimer.Start();
                }
            }
            finally
            {
                _isLoadingWeather = false;
            }
        }

        private void ApplyWeatherSnapshot(WeatherSnapshot snapshot)
        {
            _lastWeatherSnapshot = snapshot;
            CurrentWeatherIcon.IconKind = snapshot.IconKind;
            CurrentTempText.Text = $"{(int)Math.Round(snapshot.CurrentTempC)}°";
            CurrentConditionText.Text = snapshot.ConditionText;
            TodayHighText.Text = $"{(int)Math.Round(snapshot.TodayHighC)}°";
            TodayLowText.Text = $"{(int)Math.Round(snapshot.TodayLowC)}°";
            FeelsLikeText.Text = $"{(int)Math.Round(snapshot.ApparentTempC)}°";
            HumidityText.Text = $"{snapshot.HumidityPercent}%";
            WindText.Text = $"{(int)Math.Round(snapshot.WindSpeedKmh)} km/h";

            ForecastList.ItemsSource = snapshot.NextFiveDays;
            UpdateForecastSummary();

            string timeStr = snapshot.FetchedAtTehran.ToString("HH:mm", CultureInfo.InvariantCulture);
            UpdatedStatusText.Text = snapshot.IsCachedFallback
                ? $"Cached · {timeStr}"
                : $"Updated {timeStr}";

            ApplyGlowColors(ThemeCatalog.Resolve(_settings.Theme));
        }

        private void ApplyWeatherVisibilityUi()
        {
            WeatherSectionPanel.Visibility = _settings.ShowWeather ? Visibility.Visible : Visibility.Collapsed;
            UpdateWeatherSwitchColors(ThemeCatalog.Resolve(_settings.Theme));
        }

        private void ApplyHardwareVisibilityUi()
        {
            HardwareSectionPanel.Visibility = _settings.ShowHardware ? Visibility.Visible : Visibility.Collapsed;
            PowerInputCardBorder.Visibility = (_settings.ShowHardware && _settings.ShowPowerInput)
                ? Visibility.Visible
                : Visibility.Collapsed;
            UpdateHardwareSwitchColors(ThemeCatalog.Resolve(_settings.Theme));
        }

        private void UpdateHardwareSwitchColors(WidgetThemePalette palette)
        {
            Color accent = ResolveAccentTrackColor(palette);
            if (_settings.ShowHardware)
            {
                HardwareSwitchTrack.Background = new SolidColorBrush(Color.FromArgb(palette.IsLight ? (byte)242 : (byte)228, accent.R, accent.G, accent.B));
                HardwareSwitchTrack.BorderBrush = new SolidColorBrush(accent);
                HardwareSwitchThumb.Fill = Brushes.White;
                HardwareSwitchThumb.HorizontalAlignment = HorizontalAlignment.Right;
            }
            else
            {
                HardwareSwitchTrack.Background = new SolidColorBrush(
                    palette.IsLight ? Color.FromArgb(35, 15, 23, 42) : Color.FromArgb(34, 255, 255, 255));
                HardwareSwitchTrack.BorderBrush = new SolidColorBrush(
                    palette.IsLight ? Color.FromArgb(55, 15, 23, 42) : Color.FromArgb(46, 255, 255, 255));
                HardwareSwitchThumb.Fill = new SolidColorBrush(
                    palette.IsLight ? Color.FromRgb(100, 116, 139) : Color.FromRgb(203, 213, 225));
                HardwareSwitchThumb.HorizontalAlignment = HorizontalAlignment.Left;
            }
        }

        private void EnsureHardwareService()
        {
            _hardwareService ??= new HardwareMonitorService();
        }

        private async void StartHardwareMonitoring()
        {
            if (!_settings.ShowHardware || _settings.HideDesktopWidget)
            {
                _hardwareTimer.Stop();
                return;
            }

            _hardwareTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.HardwareRefreshSeconds, 1, 10));
            if (!_hardwareTimer.IsEnabled)
            {
                _hardwareTimer.Start();
            }

            await SampleHardwareAsync();
        }

        private async Task SampleHardwareAsync()
        {
            if (_isSamplingHardware || !_settings.ShowHardware || (_settings.HideDesktopWidget && !_previewMode)) return;
            _isSamplingHardware = true;
            try
            {
                bool readPowerInput = _settings.ShowPowerInput;
                (HardwareSnapshot snap, LaptopPowerSnapshot? powerSnap) = await Task.Run(() =>
                {
                    EnsureHardwareService();
                    HardwareSnapshot hw = _hardwareService!.Sample();
                    LaptopPowerSnapshot? pwr = readPowerInput ? LaptopPowerService.Sample() : null;
                    return (hw, pwr);
                });
                ApplyHardwareSnapshot(snap);
                if (readPowerInput && powerSnap != null)
                {
                    ApplyPowerInputSnapshot(powerSnap);
                }
            }
            catch
            {
                // Keep UI resilient against transient driver errors.
            }
            finally
            {
                _isSamplingHardware = false;
            }
        }

        private void ApplyHardwareSnapshot(HardwareSnapshot snap)
        {
            _lastHardwareSnapshot = snap;
            WidgetThemePalette palette = ThemeCatalog.Resolve(_settings.Theme);
            bool light = palette.IsLight;
            Color barStart = light ? Color.FromRgb(2, 132, 199) : Color.FromRgb(56, 189, 248);

            // ---- CPU: usage is the hero value + bar; clock lives in the header badge ----
            if (snap.CpuLoadPercent.HasValue)
            {
                double load = Math.Clamp(snap.CpuLoadPercent.Value, 0.0, 100.0);
                CpuLoadValueText.Text = Math.Round(load).ToString("0", CultureInfo.InvariantCulture);
                SetUsageBar(CpuBarFillColumn, CpuBarRestColumn, load);
                CpuBarStartStop.Color = barStart;
                CpuBarEndStop.Color = GetLoadColor(load, light);
            }
            else
            {
                CpuLoadValueText.Text = "--";
                SetUsageBar(CpuBarFillColumn, CpuBarRestColumn, 0.0);
            }

            CpuClockBadgeText.Text = FormatClock(snap.CpuClockMhz);

            if (snap.CpuTempC.HasValue)
            {
                CpuTempText.Text = $"{(int)Math.Round(snap.CpuTempC.Value)}°C";
                CpuTempText.Foreground = new SolidColorBrush(GetThermalColor(snap.CpuTempC.Value, light));
                CpuTempText.Visibility = Visibility.Visible;
                CpuTempAdminButton.Visibility = Visibility.Collapsed;
            }
            else if (snap.NeedsAdminForCpuTemp)
            {
                CpuTempText.Visibility = Visibility.Collapsed;
                CpuTempAdminButton.Foreground = new SolidColorBrush(
                    light ? Color.FromRgb(180, 83, 9) : Color.FromRgb(251, 191, 36));
                CpuTempAdminButton.Visibility = Visibility.Visible;
            }
            else
            {
                CpuTempText.Text = "N/A";
                CpuTempText.Foreground = (Brush)Resources["MutedTextBrush"];
                CpuTempText.Visibility = Visibility.Visible;
                CpuTempAdminButton.Visibility = Visibility.Collapsed;
            }

            CpuPowerText.Text = snap.CpuPowerWatts.HasValue
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} W", snap.CpuPowerWatts.Value)
                : "-- W";

            CpuCardBorder.ToolTip = string.Format(
                CultureInfo.InvariantCulture,
                "{0}\nUsage: {1}  ·  Clock: {2}\nTemp: {3}  ·  Power: {4}",
                _hardwareService?.CpuFullName ?? snap.CpuName,
                snap.CpuLoadPercent.HasValue ? $"{snap.CpuLoadPercent.Value:0}%" : "N/A",
                snap.CpuClockMhz.HasValue ? $"{snap.CpuClockMhz.Value / 1000.0:0.00} GHz" : "N/A",
                snap.CpuTempC.HasValue ? $"{snap.CpuTempC.Value:0.0}°C" : (snap.NeedsAdminForCpuTemp ? "Requires Admin (PawnIO)" : "N/A"),
                snap.CpuPowerWatts.HasValue ? $"{snap.CpuPowerWatts.Value:0.0} W" : "N/A");

            // ---- GPU: same layout as CPU for a consistent read ----
            if (snap.GpuLoadPercent.HasValue)
            {
                double load = Math.Clamp(snap.GpuLoadPercent.Value, 0.0, 100.0);
                GpuLoadValueText.Text = Math.Round(load).ToString("0", CultureInfo.InvariantCulture);
                SetUsageBar(GpuBarFillColumn, GpuBarRestColumn, load);
                GpuBarStartStop.Color = barStart;
                GpuBarEndStop.Color = GetLoadColor(load, light);
            }
            else
            {
                GpuLoadValueText.Text = "--";
                SetUsageBar(GpuBarFillColumn, GpuBarRestColumn, 0.0);
            }

            GpuClockBadgeText.Text = FormatClock(snap.GpuClockMhz);

            if (snap.GpuTempC.HasValue)
            {
                GpuTempText.Text = $"{(int)Math.Round(snap.GpuTempC.Value)}°C";
                GpuTempText.Foreground = new SolidColorBrush(GetThermalColor(snap.GpuTempC.Value, light));
            }
            else
            {
                GpuTempText.Text = "N/A";
                GpuTempText.Foreground = (Brush)Resources["MutedTextBrush"];
            }

            GpuPowerText.Text = snap.GpuPowerWatts.HasValue
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} W", snap.GpuPowerWatts.Value)
                : "-- W";

            GpuCardBorder.ToolTip = string.Format(
                CultureInfo.InvariantCulture,
                "{0}\nUsage: {1}  ·  Clock: {2}\nTemp: {3}  ·  Power: {4}",
                _hardwareService?.GpuFullName ?? snap.GpuName,
                snap.GpuLoadPercent.HasValue ? $"{snap.GpuLoadPercent.Value:0}%" : "N/A",
                snap.GpuClockMhz.HasValue ? $"{snap.GpuClockMhz.Value:0} MHz" : "N/A",
                snap.GpuTempC.HasValue ? $"{snap.GpuTempC.Value:0}°C" : "N/A",
                snap.GpuPowerWatts.HasValue ? $"{snap.GpuPowerWatts.Value:0.0} W" : "N/A");

            // ---- Footer & toggle summary pill ----
            HardwareNamesText.Text = $"{snap.CpuName} · {snap.GpuName}";
            if (snap.TotalPowerWatts.HasValue)
            {
                TotalPowerText.Text = string.Format(CultureInfo.InvariantCulture, "Total {0:0.0} W", snap.TotalPowerWatts.Value);
                HardwareSummaryBadgeText.Text = string.Format(CultureInfo.InvariantCulture, "{0:0} W", snap.TotalPowerWatts.Value);
            }
            else
            {
                TotalPowerText.Text = "";
                HardwareSummaryBadgeText.Text = "CPU · GPU";
            }

            _settingsWindow?.UpdateHardwareStatus(snap);
        }

        private void ApplyPowerInputSnapshot(LaptopPowerSnapshot pwr)
        {
            _lastPowerInputSnapshot = pwr;
            if (!_settings.ShowPowerInput)
            {
                PowerInputCardBorder.Visibility = Visibility.Collapsed;
                return;
            }

            PowerInputCardBorder.Visibility = Visibility.Visible;
            bool light = ThemeCatalog.Resolve(_settings.Theme).IsLight;

            if (!pwr.HasBattery)
            {
                PowerInputStatusText.Text = "Desktop · AC";
                PowerInputWattsText.Text = "No Battery";
                PowerInputWattsText.Foreground = (Brush)Resources["MutedTextBrush"];
                PowerInputCardBorder.ToolTip = "No laptop battery sensor detected on this PC.\nYou can turn off Power Input in Settings → System Monitor.";
                return;
            }

            string pctLabel = pwr.BatteryPercent.HasValue ? $"{pwr.BatteryPercent.Value}%" : "--%";
            if (pwr.IsCharging)
            {
                PowerInputStatusText.Text = $"Charging · {pctLabel}";
                if (pwr.RateWatts.HasValue && Math.Abs(pwr.RateWatts.Value) >= 0.05)
                {
                    PowerInputWattsText.Text = string.Format(CultureInfo.InvariantCulture, "+{0:0.0} W", Math.Abs(pwr.RateWatts.Value));
                    PowerInputWattsText.Foreground = new SolidColorBrush(light ? Color.FromRgb(4, 120, 87) : Color.FromRgb(52, 211, 153));
                }
                else
                {
                    PowerInputWattsText.Text = "AC Charging";
                    PowerInputWattsText.Foreground = (Brush)Resources["AccentTextBrush"];
                }
            }
            else if (pwr.IsDischarging)
            {
                PowerInputStatusText.Text = $"Battery · {pctLabel}";
                if (pwr.RateWatts.HasValue && Math.Abs(pwr.RateWatts.Value) >= 0.05)
                {
                    PowerInputWattsText.Text = string.Format(CultureInfo.InvariantCulture, "-{0:0.0} W", Math.Abs(pwr.RateWatts.Value));
                    PowerInputWattsText.Foreground = new SolidColorBrush(light ? Color.FromRgb(180, 83, 9) : Color.FromRgb(251, 191, 36));
                }
                else
                {
                    PowerInputWattsText.Text = "On Battery";
                    PowerInputWattsText.Foreground = (Brush)Resources["SecondaryTextBrush"];
                }
            }
            else
            {
                PowerInputStatusText.Text = $"AC · {pctLabel}";
                if (_lastHardwareSnapshot?.PlatformPowerWatts.HasValue == true)
                {
                    PowerInputWattsText.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} W", _lastHardwareSnapshot.PlatformPowerWatts.Value);
                    PowerInputWattsText.Foreground = (Brush)Resources["AccentTextBrush"];
                }
                else if (_lastHardwareSnapshot?.TotalPowerWatts.HasValue == true)
                {
                    double acLoad = _lastHardwareSnapshot.TotalPowerWatts.Value + (_lastHardwareSnapshot.DramPowerWatts ?? 0.0);
                    PowerInputWattsText.Text = string.Format(CultureInfo.InvariantCulture, "~{0:0.0} W", acLoad);
                    PowerInputWattsText.Foreground = (Brush)Resources["AccentTextBrush"];
                }
                else
                {
                    PowerInputWattsText.Text = pwr.RateWatts.HasValue
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} W", Math.Abs(pwr.RateWatts.Value))
                        : "AC Idle";
                    PowerInputWattsText.Foreground = (Brush)Resources["SecondaryTextBrush"];
                }
            }

            var tipLines = new List<string>
            {
                $"Laptop Power Status: {PowerInputStatusText.Text}"
            };
            if (_lastHardwareSnapshot?.PlatformPowerWatts.HasValue == true)
            {
                tipLines.Add(string.Format(CultureInfo.InvariantCulture, "Platform System Power (RAPL PSYS): {0:0.0} W", _lastHardwareSnapshot.PlatformPowerWatts.Value));
            }
            if (pwr.RateWatts.HasValue)
            {
                string dir = pwr.IsCharging ? "Battery Charge Input" : (pwr.IsDischarging ? "Battery Discharge" : "Battery Charge Rate");
                tipLines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.0} W", dir, Math.Abs(pwr.RateWatts.Value)));
                if (pwr.IsCharging && _lastHardwareSnapshot?.TotalPowerWatts.HasValue == true)
                {
                    double estAdapter = Math.Abs(pwr.RateWatts.Value) + _lastHardwareSnapshot.TotalPowerWatts.Value + (_lastHardwareSnapshot.DramPowerWatts ?? 0.0);
                    tipLines.Add(string.Format(CultureInfo.InvariantCulture, "Est. Adapter Total (Charge + CPU/GPU/DRAM): ~{0:0.0} W", estAdapter));
                }
            }
            if (!pwr.IsCharging && !pwr.IsDischarging && _lastHardwareSnapshot?.TotalPowerWatts.HasValue == true)
            {
                double acLoad = _lastHardwareSnapshot.TotalPowerWatts.Value + (_lastHardwareSnapshot.DramPowerWatts ?? 0.0);
                string dramNote = _lastHardwareSnapshot.DramPowerWatts.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, " (incl. {0:0.1} W DRAM)", _lastHardwareSnapshot.DramPowerWatts.Value)
                    : "";
                tipLines.Add(string.Format(CultureInfo.InvariantCulture, "Measured AC System Load: ~{0:0.0} W{1}", acLoad, dramNote));
                if (!_lastHardwareSnapshot.PlatformPowerWatts.HasValue)
                {
                    tipLines.Add("Battery is full (0.0 W charge); motherboard has no dedicated wall-adapter sensor (PSYS).");
                }
            }
            if (pwr.VoltageVolts.HasValue)
            {
                tipLines.Add(string.Format(CultureInfo.InvariantCulture, "Voltage: {0:0.00} V", pwr.VoltageVolts.Value));
            }
            if (pwr.RemainingWh.HasValue && pwr.FullChargedWh.HasValue)
            {
                tipLines.Add(string.Format(CultureInfo.InvariantCulture, "Capacity: {0:0.1} / {1:0.1} Wh", pwr.RemainingWh.Value, pwr.FullChargedWh.Value));
            }
            tipLines.Add($"Source: {pwr.Source}");
            PowerInputCardBorder.ToolTip = string.Join("\n", tipLines);
        }

        private static void SetUsageBar(ColumnDefinition fill, ColumnDefinition rest, double percent)
        {
            double ratio = Math.Clamp(percent / 100.0, 0.03, 1.0);
            fill.Width = new GridLength(ratio, GridUnitType.Star);
            rest.Width = new GridLength(Math.Max(0.0001, 1.0 - ratio), GridUnitType.Star);
        }

        private static string FormatClock(double? mhz)
        {
            if (!mhz.HasValue || mhz.Value <= 0) return "-- MHz";
            return mhz.Value >= 1000.0
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} GHz", mhz.Value / 1000.0)
                : string.Format(CultureInfo.InvariantCulture, "{0:0} MHz", mhz.Value);
        }

        private static Color GetLoadColor(double percent, bool isLightTheme)
        {
            if (percent < 35.0) return isLightTheme ? Color.FromRgb(3, 105, 161) : Color.FromRgb(56, 189, 248);
            if (percent < 65.0) return isLightTheme ? Color.FromRgb(4, 120, 87) : Color.FromRgb(52, 211, 153);
            if (percent < 85.0) return isLightTheme ? Color.FromRgb(180, 83, 9) : Color.FromRgb(251, 191, 36);
            return isLightTheme ? Color.FromRgb(185, 28, 28) : Color.FromRgb(251, 113, 133);
        }

        private static Color GetThermalColor(double tempC, bool isLightTheme)
        {
            if (tempC < 52.0) return isLightTheme ? Color.FromRgb(3, 105, 161) : Color.FromRgb(56, 189, 248);
            if (tempC < 68.0) return isLightTheme ? Color.FromRgb(4, 120, 87) : Color.FromRgb(52, 211, 153);
            if (tempC < 82.0) return isLightTheme ? Color.FromRgb(180, 83, 9) : Color.FromRgb(251, 191, 36);
            return isLightTheme ? Color.FromRgb(185, 28, 28) : Color.FromRgb(251, 113, 133);
        }

        private void UpdateWeatherSwitchColors(WidgetThemePalette palette)
        {
            Color accent = ResolveAccentTrackColor(palette);
            if (_settings.ShowWeather)
            {
                WeatherSwitchTrack.Background = new SolidColorBrush(Color.FromArgb(palette.IsLight ? (byte)242 : (byte)228, accent.R, accent.G, accent.B));
                WeatherSwitchTrack.BorderBrush = new SolidColorBrush(accent);
                WeatherSwitchThumb.Fill = Brushes.White;
                WeatherSwitchThumb.HorizontalAlignment = HorizontalAlignment.Right;
            }
            else
            {
                WeatherSwitchTrack.Background = new SolidColorBrush(
                    palette.IsLight ? Color.FromArgb(35, 15, 23, 42) : Color.FromArgb(34, 255, 255, 255));
                WeatherSwitchTrack.BorderBrush = new SolidColorBrush(
                    palette.IsLight ? Color.FromArgb(55, 15, 23, 42) : Color.FromArgb(46, 255, 255, 255));
                WeatherSwitchThumb.Fill = new SolidColorBrush(
                    palette.IsLight ? Color.FromRgb(100, 116, 139) : Color.FromRgb(203, 213, 225));
                WeatherSwitchThumb.HorizontalAlignment = HorizontalAlignment.Left;
            }
        }

        private void UpdateCityLabels()
        {
            ToggleCityBadgeText.Text = _settings.CityName;
            WeatherCityLabel.Text = string.IsNullOrWhiteSpace(_settings.CityCountry)
                ? _settings.CityName
                : $"{_settings.CityName}, {_settings.CityCountry}";
        }

        private Color ResolveAccentTrackColor(WidgetThemePalette palette)
        {
            ResolvedAccentColors resolved = ThemeCatalog.ResolveAccent(palette, _settings.AccentColor, IsStrongContrast);
            return ParseColor(resolved.TrackHex, palette.DefaultAccentHex);
        }

        private void ApplyThemeAndAccent()
        {
            WidgetThemePalette palette = ThemeCatalog.Resolve(_settings.Theme);
            _settings.Theme = palette.Id;

            double opacity = Math.Max(0.45, Math.Min(1.0, _settings.GlassOpacity));
            double effectiveAlpha = Math.Max(0.28, Math.Min(0.98, opacity * palette.OpacityMultiplier));
            if (IsStrongContrast)
            {
                // Strong contrast keeps the glass dense enough that text never fights a busy wallpaper.
                effectiveAlpha = Math.Max(effectiveAlpha, 0.92);
            }
            byte aTop = (byte)Math.Round(effectiveAlpha * 255);
            byte aBottom = (byte)Math.Round(Math.Min(0.99, effectiveAlpha + 0.05) * 255);

            Color topBase = ParseColor(palette.BgTopHex, "#0B1324");
            Color botBase = ParseColor(palette.BgBottomHex, "#060B16");
            GlassTopStop.Color = Color.FromArgb(aTop, topBase.R, topBase.G, topBase.B);
            GlassBottomStop.Color = Color.FromArgb(aBottom, botBase.R, botBase.G, botBase.B);

            RimTopStop.Color = ParseColor(palette.BorderTopHex, "#44FFFFFF");
            RimMidStop.Color = ParseColor(palette.BorderMidHex, "#16FFFFFF");
            RimBottomStop.Color = ParseColor(palette.BorderBottomHex, "#0BFFFFFF");

            bool strong = IsStrongContrast;
            ResolvedAccentColors resolvedAccent = ThemeCatalog.ResolveAccent(palette, _settings.AccentColor, strong);
            Color accent = ParseColor(resolvedAccent.TrackHex, palette.DefaultAccentHex);
            Color accentText = ParseColor(resolvedAccent.TextHex, palette.DefaultAccentTextHex);
            Color accentPillBg = Color.FromArgb(
                palette.IsLight ? (byte)(strong ? 36 : 26) : (byte)(strong ? 44 : 32),
                accent.R, accent.G, accent.B);
            Color accentPillBorder = Color.FromArgb(
                palette.IsLight ? (byte)(strong ? 115 : 85) : (byte)(strong ? 120 : 78),
                accent.R, accent.G, accent.B);

            Color primary = ParseColor(palette.PrimaryTextHex, "#FFFFFF");
            Color secondary = ParseColor(palette.SecondaryTextHex, "#DCE8FA");
            Color muted = ParseColor(palette.MutedTextHex, "#8A9EBD");
            Color headerFg = ParseColor(palette.HeaderBtnFgHex, "#9CB0CE");
            Color headerBtnBorder = ParseColor(palette.HeaderBtnBorderHex, "#18FFFFFF");
            Color subBg = ParseColor(palette.SubCardBgHex, "#12FFFFFF");
            Color subBorder = ParseColor(palette.SubCardBorderHex, "#1EFFFFFF");
            Color divider = ParseColor(palette.DividerHex, "#16FFFFFF");
            Color track = ParseColor(palette.ForecastTrackBgHex, "#1EFFFFFF");
            Color high = ParseColor(palette.HighTempHex, "#FCA5A5");
            Color low = ParseColor(palette.LowTempHex, "#7DD3FC");

            if (strong)
            {
                // Pull secondary/muted text toward the primary ink and firm up card edges.
                secondary = BlendColor(secondary, primary, 0.6);
                muted = BlendColor(muted, primary, 0.5);
                headerFg = BlendColor(headerFg, primary, 0.55);
                headerBtnBorder = ScaleAlpha(headerBtnBorder, 1.8);
                subBg = ScaleAlpha(subBg, 1.4);
                subBorder = ScaleAlpha(subBorder, 2.0);
                divider = ScaleAlpha(divider, 1.9);
                track = ScaleAlpha(track, 1.6);
                if (palette.IsLight)
                {
                    high = DarkenColor(high, 0.85);
                    low = DarkenColor(low, 0.85);
                }
                else
                {
                    high = LightenColor(high, 0.2);
                    low = LightenColor(low, 0.2);
                }
            }

            Resources["PrimaryTextBrush"] = new SolidColorBrush(primary);
            Resources["SecondaryTextBrush"] = new SolidColorBrush(secondary);
            Resources["MutedTextBrush"] = new SolidColorBrush(muted);
            Resources["AccentTextBrush"] = new SolidColorBrush(accentText);
            Resources["AccentPillBgBrush"] = new SolidColorBrush(accentPillBg);
            Resources["AccentPillBorderBrush"] = new SolidColorBrush(accentPillBorder);
            Resources["SubCardBgBrush"] = new SolidColorBrush(subBg);
            Resources["SubCardBorderBrush"] = new SolidColorBrush(subBorder);
            Resources["DividerBrush"] = new SolidColorBrush(divider);
            SetBrush("HeaderBtnBgBrush", palette.HeaderBtnBgHex);
            Resources["HeaderBtnBorderBrush"] = new SolidColorBrush(headerBtnBorder);
            Resources["HeaderBtnFgBrush"] = new SolidColorBrush(headerFg);
            SetBrush("ForecastHoverBgBrush", palette.ForecastHoverBgHex);
            Resources["ForecastTrackBgBrush"] = new SolidColorBrush(track);
            Resources["HighTempBrush"] = new SolidColorBrush(high);
            Resources["LowTempBrush"] = new SolidColorBrush(low);

            ApplyFontFamily();
            Resources["PrecipBrush"] = new SolidColorBrush(accent);

            Color updateGreen = palette.IsLight ? Color.FromRgb(4, 120, 87) : Color.FromRgb(52, 211, 153);
            var updateGreenBrush = new SolidColorBrush(updateGreen);
            UpdateBannerIcon.Stroke = updateGreenBrush;
            UpdateActionBadgeText.Foreground = updateGreenBrush;

            LivePulseDot.Fill = updateGreenBrush;
            LiveDotHaloInner.Color = Color.FromArgb(100, updateGreen.R, updateGreen.G, updateGreen.B);
            LiveDotHaloOuter.Color = Color.FromArgb(0, updateGreen.R, updateGreen.G, updateGreen.B);

            UpdateWeatherSwitchColors(palette);
            UpdateHardwareSwitchColors(palette);
            if (_lastHardwareSnapshot != null)
            {
                ApplyHardwareSnapshot(_lastHardwareSnapshot);
            }
            if (_lastPowerInputSnapshot != null)
            {
                ApplyPowerInputSnapshot(_lastPowerInputSnapshot);
            }
            ApplyGlowColors(palette);
        }

        private void ApplyGlowColors(WidgetThemePalette palette)
        {
            bool customAccent = !string.IsNullOrWhiteSpace(_settings.AccentColor) &&
                                !string.Equals(_settings.AccentColor, "Auto", StringComparison.OrdinalIgnoreCase);

            if (customAccent)
            {
                ResolvedAccentColors resolved = ThemeCatalog.ResolveAccent(palette, _settings.AccentColor, IsStrongContrast);
                PrimaryGlowStop.Color = ParseColor(resolved.GlowHex, palette.DefaultGlowPrimaryHex);
                SecondaryGlowStop.Color = ParseColor(palette.DefaultGlowSecondaryHex, "#1D4ED8");
            }
            else if (_settings.ShowWeather && _lastWeatherSnapshot != null && !palette.IsLight)
            {
                PrimaryGlowStop.Color = ParseColor(_lastWeatherSnapshot.PrimaryGlowHex, palette.DefaultGlowPrimaryHex);
                SecondaryGlowStop.Color = ParseColor(_lastWeatherSnapshot.SecondaryGlowHex, palette.DefaultGlowSecondaryHex);
            }
            else
            {
                PrimaryGlowStop.Color = ParseColor(palette.DefaultGlowPrimaryHex, "#38BDF8");
                SecondaryGlowStop.Color = ParseColor(palette.DefaultGlowSecondaryHex, "#1D4ED8");
            }
        }

        private void SetBrush(string resourceKey, string hex)
        {
            Resources[resourceKey] = new SolidColorBrush(ParseColor(hex, "#FFFFFF"));
        }

        private static Color ParseColor(string hex, string fallbackHex)
        {
            try
            {
                return (Color)ColorConverter.ConvertFromString(hex);
            }
            catch
            {
                return (Color)ColorConverter.ConvertFromString(fallbackHex);
            }
        }

        private static Color LightenColor(Color c, double factor)
        {
            byte r = (byte)(c.R + (255 - c.R) * factor);
            byte g = (byte)(c.G + (255 - c.G) * factor);
            byte b = (byte)(c.B + (255 - c.B) * factor);
            return Color.FromRgb(r, g, b);
        }

        private static Color DarkenColor(Color c, double factor)
        {
            return Color.FromRgb((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));
        }

        private static Color BlendColor(Color from, Color to, double t)
        {
            t = Math.Clamp(t, 0.0, 1.0);
            return Color.FromArgb(
                (byte)Math.Round(from.A + (to.A - from.A) * t),
                (byte)Math.Round(from.R + (to.R - from.R) * t),
                (byte)Math.Round(from.G + (to.G - from.G) * t),
                (byte)Math.Round(from.B + (to.B - from.B) * t));
        }

        private static Color ScaleAlpha(Color c, double factor)
        {
            return Color.FromArgb((byte)Math.Min(255.0, Math.Round(c.A * factor)), c.R, c.G, c.B);
        }

        private bool IsStrongContrast =>
            string.Equals(_settings.TextContrast, "Strong", StringComparison.OrdinalIgnoreCase);

        private string? _appliedFontChain;

        private void ApplyFontFamily()
        {
            FontOption font = FontCatalog.Resolve(_settings.FontId);
            if (_appliedFontChain == font.FamilyChain) return;
            _appliedFontChain = font.FamilyChain;

            var family = new System.Windows.Media.FontFamily(font.FamilyChain);
            FontFamily = family;

            if (_trayClockBar != null)
            {
                _trayClockBar.FontFamily = family;
                _trayClockBar.UpdateLayout();
                _trayClockBar.RepositionOnTaskbar(force: true);
            }
        }

        private void SyncTrayClockBar()
        {
            if (_previewMode) return;

            if (_settings.ShowTrayClockBar)
            {
                if (_trayClockBar == null)
                {
                    IntPtr mainHwnd = new WindowInteropHelper(this).Handle;
                    _trayClockBar = new TrayClockBarWindow(_clockService, mainHwnd, previewMode: false);
                    _trayClockBar.ShowMainWidgetRequested += ShowWidgetFromTray;
                    _trayClockBar.OpenSettingsRequested += OpenSettingsWindow;
                    _trayClockBar.HideTrayClockBarRequested += () =>
                    {
                        _settings.ShowTrayClockBar = false;
                        ApplyAllSettingsLive();
                    };
                    _trayClockBar.ExitRequested += ExitApplication;
                    _trayClockBar.Closed += (_, _) => _trayClockBar = null;
                    _trayClockBar.FontFamily = new System.Windows.Media.FontFamily(FontCatalog.Resolve(_settings.FontId).FamilyChain);
                    _trayClockBar.Show();
                }

                _trayClockBar.UpdateDisplay(
                    _clockService.GetTehranNow(),
                    _settings.Use24Hour,
                    _settings.TrayDateFormat,
                    _settings.TrayPlacementMode,
                    _settings.TrayClockOffsetX);
            }
            else if (_trayClockBar != null)
            {
                _trayClockBar.Close();
                _trayClockBar = null;
            }
        }

        private void ShowWidgetFromTray()
        {
            if (_settings.HideDesktopWidget)
            {
                _settings.HideDesktopWidget = false;
                _settingsService.Save(_settings);
            }
            if (!IsVisible)
            {
                Show();
            }
            _layerManager.BringTemporarilyToFront();
            SyncMenuAndTrayState();
        }

        private void SyncMenuAndTrayState()
        {
            bool startup = StartupManager.IsStartupEnabled();

            MenuShowWeather.IsChecked = _settings.ShowWeather;
            MenuShowHardware.IsChecked = _settings.ShowHardware;
            MenuTrayClockBar.IsChecked = _settings.ShowTrayClockBar;

            MenuLayerDesktop.IsChecked = _settings.LayerMode == "Desktop";
            MenuLayerTopmost.IsChecked = _settings.LayerMode == "Topmost";
            MenuLayerNormal.IsChecked = _settings.LayerMode == "Normal";

            string resolvedThemeId = ThemeCatalog.Resolve(_settings.Theme).Id;
            foreach (var kvp in _themeMenuItems)
            {
                kvp.Value.IsChecked = string.Equals(kvp.Key, resolvedThemeId, StringComparison.OrdinalIgnoreCase);
            }

            Menu24Hour.IsChecked = _settings.Use24Hour;
            MenuShowSeconds.IsChecked = _settings.ShowSeconds;
            MenuLockPosition.IsChecked = _settings.LockPosition;
            MenuStartup.IsChecked = startup;

            Color accent = ResolveAccentTrackColor(ThemeCatalog.Resolve(_settings.Theme));
            PinIconPath.Fill = _settings.LayerMode == "Topmost"
                ? new SolidColorBrush(accent)
                : Brushes.Transparent;

            if (_trayService != null)
            {
                _trayService.SetVisible(_settings.ShowTrayIcon);
                _trayService.SyncState(
                    _settings.ShowWeather,
                    _settings.ShowHardware,
                    _settings.ShowTrayClockBar,
                    _settings.LayerMode,
                    _settings.Theme,
                    _settings.Use24Hour,
                    _settings.LockPosition,
                    startup);
            }
        }

        private void WireTrayEvents()
        {
            if (_trayService == null) return;

            _trayService.RefreshRequested += () => Dispatcher.InvokeAsync(async () => await LoadWeatherAsync());
            _trayService.UpdateRequested += () => Dispatcher.InvokeAsync(StartSelfUpdateAsync);
            _trayService.SettingsRequested += () => Dispatcher.Invoke(OpenSettingsWindow);
            _trayService.ToggleWeatherRequested += () => Dispatcher.InvokeAsync(ToggleShowWeatherAsync);
            _trayService.ToggleHardwareRequested += () => Dispatcher.Invoke(ToggleShowHardware);
            _trayService.ToggleTrayClockBarRequested += () => Dispatcher.Invoke(() =>
            {
                _settings.ShowTrayClockBar = !_settings.ShowTrayClockBar;
                ApplyAllSettingsLive();
            });
            _trayService.LayerModeRequested += mode => Dispatcher.Invoke(() => SetLayerMode(mode));
            _trayService.ThemeRequested += theme => Dispatcher.Invoke(() => SetTheme(theme));
            _trayService.Toggle24HourRequested += () => Dispatcher.Invoke(Toggle24Hour);
            _trayService.ToggleLockPositionRequested += () => Dispatcher.Invoke(ToggleLockPosition);
            _trayService.ResetPositionRequested += () => Dispatcher.Invoke(ResetPosition);
            _trayService.ToggleStartupRequested += () => Dispatcher.Invoke(ToggleStartup);
            _trayService.BringToFrontRequested += () => Dispatcher.Invoke(ShowWidgetFromTray);
            _trayService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);
        }

        private async void ApplyAllSettingsLive()
        {
            ApplyThemeAndAccent();
            _layerManager.ApplyLayerMode(_settings.LayerMode);
            _layerManager.ApplyTaskbarButtonVisibility(_settings.ShowInTaskbarButton);
            ApplyWeatherVisibilityUi();
            ApplyHardwareVisibilityUi();
            UpdateCityLabels();
            UpdateClockDisplay(force: true);
            ScheduleNextClockTick();
            SyncTrayClockBar();

            if (!_previewMode)
            {
                if (_settings.HideDesktopWidget)
                {
                    if (IsVisible) Hide();
                }
                else
                {
                    if (!IsVisible) Show();
                }

                if (_settings.ShowHardware && !_settings.HideDesktopWidget)
                {
                    StartHardwareMonitoring();
                }
                else
                {
                    _hardwareTimer.Stop();
                }
            }

            if (_settings.ShowWeather)
            {
                if (!_weatherTimer.IsEnabled) _weatherTimer.Start();
                string currentKey = $"{_settings.CityLatitude:F2},{_settings.CityLongitude:F2}";
                if (_loadedCityKey != currentKey || (DateTime.UtcNow - _lastWeatherFetchUtc) > TimeSpan.FromMinutes(15))
                {
                    await LoadWeatherAsync();
                }
            }
            else
            {
                _weatherTimer.Stop();
                _retryTimer.Stop();
            }

            _settingsService.Save(_settings);
            SyncMenuAndTrayState();
        }

        private void OpenSettingsWindow()
        {
            if (_settingsWindow != null)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(_settings, _geocodingService, _updateService, _availableUpdate, _lastHardwareSnapshot);
            _settingsWindow.SettingsApplied += ApplyAllSettingsLive;
            _settingsWindow.UpdateFound += info => ApplyUpdateAvailability(info);
            _settingsWindow.InstallUpdateRequested += async () => await StartSelfUpdateAsync();
            _settingsWindow.RunAsAdminRequested += RequestRestartAsAdmin;
            _settingsWindow.CitySelected += async city =>
            {
                _settings.ApplyCity(city);
                UpdateCityLabels();
                _settingsService.Save(_settings);
                if (_settings.ShowWeather)
                {
                    await LoadWeatherAsync();
                }
            };
            _settingsWindow.StartupToggled += enable =>
            {
                StartupManager.SetStartupEnabled(enable);
                _settingsWindow?.SyncStartupToggles();
                SyncMenuAndTrayState();
            };
            _settingsWindow.ElevatedStartupToggled += enable =>
            {
                HandleElevatedStartupToggle(enable);
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        private async Task CheckForUpdatesSilentAsync()
        {
            if (_previewMode || _isUpdatingApp) return;
            try
            {
                UpdateInfo? update = await _updateService.CheckForUpdateAsync();
                if (update != null)
                {
                    ApplyUpdateAvailability(update);
                }
            }
            catch
            {
                // Silent failure on network/rate-limit errors.
            }
        }

        private void ApplyUpdateAvailability(UpdateInfo? update)
        {
            _availableUpdate = update;
            if (update != null)
            {
                UpdateBannerTitle.Text = $"Update Available · {update.TagName}";
                UpdateActionBadgeText.Text = "Update";
                UpdateDownloadProgress.Visibility = Visibility.Collapsed;
                UpdateAvailableBanner.Visibility = Visibility.Visible;

                MenuUpdateAvailable.Header = $"Update Available ({update.TagName})";
                MenuUpdateAvailable.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateAvailableBanner.Visibility = Visibility.Collapsed;
                MenuUpdateAvailable.Visibility = Visibility.Collapsed;
            }

            _trayService?.SetUpdateAvailable(update);
            _settingsWindow?.SetUpdateInfo(update);
        }

        private async Task StartSelfUpdateAsync()
        {
            if (_isUpdatingApp || _availableUpdate == null) return;

            if (string.IsNullOrWhiteSpace(_availableUpdate.InstallerDownloadUrl))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = _availableUpdate.HtmlUrl,
                        UseShellExecute = true
                    });
                }
                catch { }
                return;
            }

            _isUpdatingApp = true;
            UpdateAvailableBanner.IsEnabled = false;
            UpdateDownloadProgress.Visibility = Visibility.Visible;
            UpdateDownloadProgress.Value = 0;
            UpdateBannerTitle.Text = $"Downloading {_availableUpdate.TagName}...";
            UpdateActionBadgeText.Text = "0%";

            var progress = new Progress<int>(pct =>
            {
                UpdateDownloadProgress.Value = pct;
                UpdateActionBadgeText.Text = $"{pct}%";
                _settingsWindow?.SetUpdateDownloading(pct);
            });

            try
            {
                bool launched = await _updateService.DownloadAndLaunchUpdateAsync(_availableUpdate, progress);
                if (launched)
                {
                    UpdateBannerTitle.Text = "Installing & restarting...";
                    UpdateActionBadgeText.Text = "...";
                    await Task.Delay(250);
                    ExitApplication();
                    return;
                }
            }
            catch
            {
                UpdateBannerTitle.Text = $"Update Failed · Retry {_availableUpdate.TagName}";
                UpdateActionBadgeText.Text = "Retry";
                UpdateDownloadProgress.Visibility = Visibility.Collapsed;
            }
            finally
            {
                UpdateAvailableBanner.IsEnabled = true;
                _isUpdatingApp = false;
            }
        }

        private async Task ToggleShowWeatherAsync()
        {
            _settings.ShowWeather = !_settings.ShowWeather;
            ApplyWeatherVisibilityUi();
            ApplyThemeAndAccent();
            _settingsService.Save(_settings);
            SyncMenuAndTrayState();

            if (_settings.ShowWeather)
            {
                if (!_weatherTimer.IsEnabled) _weatherTimer.Start();
                string currentKey = $"{_settings.CityLatitude:F2},{_settings.CityLongitude:F2}";
                if (_loadedCityKey != currentKey || (DateTime.UtcNow - _lastWeatherFetchUtc) > TimeSpan.FromMinutes(15))
                {
                    await LoadWeatherAsync();
                }
            }
            else
            {
                _weatherTimer.Stop();
                _retryTimer.Stop();
            }
        }

        private void SetLayerMode(string mode)
        {
            _settings.LayerMode = mode;
            _layerManager.ApplyLayerMode(mode);
            _settingsService.Save(_settings);
            SyncMenuAndTrayState();
        }

        private void SetTheme(string theme)
        {
            _settings.Theme = theme;
            ApplyThemeAndAccent();
            _settingsService.Save(_settings);
            SyncMenuAndTrayState();
        }

        private void Toggle24Hour()
        {
            _settings.Use24Hour = !_settings.Use24Hour;
            _settingsService.Save(_settings);
            UpdateClockDisplay(force: true);
            SyncMenuAndTrayState();
        }

        private void ToggleShowSeconds()
        {
            _settings.ShowSeconds = !_settings.ShowSeconds;
            _settingsService.Save(_settings);
            UpdateClockDisplay(force: true);
            ScheduleNextClockTick();
            SyncMenuAndTrayState();
        }

        private void ToggleLockPosition()
        {
            _settings.LockPosition = !_settings.LockPosition;
            _settingsService.Save(_settings);
            SyncMenuAndTrayState();
        }

        private void ResetPosition()
        {
            (double left, double top) = SettingsService.GetDefaultPosition(Width, ActualHeight > 10 ? ActualHeight : 320);
            Left = left;
            Top = top;
            _settings.Left = left;
            _settings.Top = top;
            _settingsService.Save(_settings);
        }

        private void ToggleStartup()
        {
            bool next = !StartupManager.IsStartupEnabled();
            StartupManager.SetStartupEnabled(next);
            SyncMenuAndTrayState();
        }

        private void ExitApplication()
        {
            _settingsWindow?.Close();
            _trayClockBar?.Close();
            Close();
            Application.Current.Shutdown(0);
        }

        private void ClippedSurface_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ClippedSurface.Clip = new RectangleGeometry(
                new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 26, 26);
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_settings.LockPosition || e.ButtonState != MouseButtonState.Pressed) return;
            if (e.OriginalSource is DependencyObject source && IsInsideButton(source)) return;

            try
            {
                DragMove();
                _settings.Left = Left;
                _settings.Top = Top;
                _settingsService.Save(_settings);
            }
            catch
            {
                // DragMove can throw if mouse button was released abruptly.
            }
        }

        private static bool IsInsideButton(DependencyObject obj)
        {
            DependencyObject? cur = obj;
            while (cur != null)
            {
                if (cur is Button) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private async void ShowWeatherToggleButton_Click(object sender, RoutedEventArgs e) => await ToggleShowWeatherAsync();
        private void ShowHardwareToggleButton_Click(object sender, RoutedEventArgs e) => ToggleShowHardware();
        private void RunAsAdminButton_Click(object sender, RoutedEventArgs e) => RequestRestartAsAdmin();
        private void CityPickerButton_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();
        private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();
        private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await LoadWeatherAsync();

        private void PinButton_Click(object sender, RoutedEventArgs e)
        {
            string next = _settings.LayerMode == "Topmost" ? "Desktop" : "Topmost";
            SetLayerMode(next);
        }

        private void MenuButton_Click(object sender, RoutedEventArgs e)
        {
            WidgetContextMenu.PlacementTarget = MenuButton;
            WidgetContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            WidgetContextMenu.IsOpen = true;
        }

        private void WidgetContextMenu_Opened(object sender, RoutedEventArgs e) => _layerManager.SetContextMenuOpen(true);
        private void WidgetContextMenu_Closed(object sender, RoutedEventArgs e) => _layerManager.SetContextMenuOpen(false);

        private async void UpdateAvailableBanner_Click(object sender, RoutedEventArgs e) => await StartSelfUpdateAsync();
        private async void MenuUpdateAvailable_Click(object sender, RoutedEventArgs e) => await StartSelfUpdateAsync();
        private void MenuSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();
        private async void MenuShowWeather_Click(object sender, RoutedEventArgs e) => await ToggleShowWeatherAsync();
        private void MenuShowHardware_Click(object sender, RoutedEventArgs e) => ToggleShowHardware();

        private void ForecastHeaderButton_Click(object sender, RoutedEventArgs e)
        {
            _settings.ForecastCollapsed = !_settings.ForecastCollapsed;
            ApplyForecastCollapseUi(animate: true);
            _settingsService.Save(_settings);
        }

        private void ApplyForecastCollapseUi(bool animate)
        {
            bool collapsed = _settings.ForecastCollapsed;
            ForecastList.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            ForecastHeaderButton.ToolTip = collapsed ? "Expand 5-day forecast" : "Collapse 5-day forecast";

            // Chevron points up when the list is open (click to fold it up), down when folded.
            double angle = collapsed ? 180.0 : 0.0;
            if (animate)
            {
                var anim = new DoubleAnimation(angle, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                ForecastChevronRotate.BeginAnimation(RotateTransform.AngleProperty, anim);
            }
            else
            {
                ForecastChevronRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                ForecastChevronRotate.Angle = angle;
            }

            UpdateForecastSummary();
        }

        private void UpdateForecastSummary()
        {
            List<DailyForecastItem>? days = _lastWeatherSnapshot?.NextFiveDays;
            if (_settings.ForecastCollapsed && days != null && days.Count > 0)
            {
                int lo = (int)Math.Round(days.Min(d => d.MinTempC));
                int hi = (int)Math.Round(days.Max(d => d.MaxTempC));
                ForecastCollapsedSummaryText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}–{1}  ·  {2}° / {3}°",
                    days[0].WeekdayShort,
                    days[days.Count - 1].WeekdayShort,
                    lo,
                    hi);
                ForecastCollapsedSummaryText.Visibility = Visibility.Visible;
            }
            else
            {
                ForecastCollapsedSummaryText.Visibility = Visibility.Collapsed;
            }
        }

        private void ToggleShowHardware()
        {
            _settings.ShowHardware = !_settings.ShowHardware;
            ApplyHardwareVisibilityUi();
            _settingsService.Save(_settings);
            SyncMenuAndTrayState();

            if (!_previewMode)
            {
                if (_settings.ShowHardware && !_settings.HideDesktopWidget)
                {
                    StartHardwareMonitoring();
                }
                else
                {
                    _hardwareTimer.Stop();
                }
            }
        }

        private void RequestRestartAsAdmin() => RequestRestartAsAdmin(extraArgs: "--sync-elevated-startup");

        private void RequestRestartAsAdmin(string? extraArgs)
        {
            if (HardwareMonitorService.CheckIsElevated()) return;

            _settingsService.Save(_settings);
            if (Application.Current is App app)
            {
                app.ReleaseSingleInstanceMutex();
            }

            if (HardwareMonitorService.TryRestartElevated(extraArgs))
            {
                ExitApplication();
            }
            else if (Application.Current is App appRetry)
            {
                // User cancelled UAC; re-acquire single-instance mutex and continue normally.
                appRetry.ReacquireSingleInstanceMutex();
                _settingsWindow?.SyncStartupToggles();
            }
        }

        private void HandleElevatedStartupToggle(bool enable)
        {
            if (enable)
            {
                if (HardwareMonitorService.CheckIsElevated())
                {
                    StartupManager.RegisterElevatedStartupInCurrentProcess();
                    _settingsWindow?.SyncStartupToggles();
                    SyncMenuAndTrayState();
                }
                else
                {
                    RequestRestartAsAdmin("--enable-elevated-startup");
                }
            }
            else
            {
                bool hadAutoBoot = StartupManager.IsStartupEnabled();
                bool removed = StartupManager.TryRemoveElevatedStartup(allowUacPrompt: true);
                if (removed && hadAutoBoot)
                {
                    StartupManager.SetRegistryStartupEnabled(true);
                }
                _settingsWindow?.SyncStartupToggles();
                SyncMenuAndTrayState();
            }
        }
        private void MenuTrayClockBar_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowTrayClockBar = !_settings.ShowTrayClockBar;
            ApplyAllSettingsLive();
        }

        private async void MenuRefresh_Click(object sender, RoutedEventArgs e) => await LoadWeatherAsync();
        private void MenuLayerDesktop_Click(object sender, RoutedEventArgs e) => SetLayerMode("Desktop");
        private void MenuLayerTopmost_Click(object sender, RoutedEventArgs e) => SetLayerMode("Topmost");
        private void MenuLayerNormal_Click(object sender, RoutedEventArgs e) => SetLayerMode("Normal");
        private void Menu24Hour_Click(object sender, RoutedEventArgs e) => Toggle24Hour();
        private void MenuShowSeconds_Click(object sender, RoutedEventArgs e) => ToggleShowSeconds();
        private void MenuLockPosition_Click(object sender, RoutedEventArgs e) => ToggleLockPosition();
        private void MenuResetPosition_Click(object sender, RoutedEventArgs e) => ResetPosition();
        private void MenuStartup_Click(object sender, RoutedEventArgs e) => ToggleStartup();
        private void MenuExit_Click(object sender, RoutedEventArgs e) => ExitApplication();

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _clockTimer.Stop();
            _weatherTimer.Stop();
            _retryTimer.Stop();
            _updateTimer.Stop();
            _hardwareTimer.Stop();
            _weatherCts?.Cancel();
            _hardwareService?.Dispose();
            _settingsWindow?.Close();
            _trayClockBar?.Close();
            _layerManager.Dispose();
            _trayService?.Dispose();
        }
    }
}
