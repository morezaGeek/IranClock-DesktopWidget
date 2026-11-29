using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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
        private CancellationTokenSource? _weatherCts;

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
                Interval = TimeSpan.FromHours(6)
            };
            _updateTimer.Tick += async (_, _) => await CheckForUpdatesSilentAsync();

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
                LatestVersion = new Version(1, 1, 0),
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
        }

        public void SetWeatherVisibleForPreview(bool showWeather)
        {
            _settings.ShowWeather = showWeather;
            ApplyWeatherVisibilityUi();
            ApplyThemeAndAccent();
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
            CurrentTempText.Text = $"{Math.Round(snapshot.CurrentTempC):0}°";
            CurrentConditionText.Text = snapshot.ConditionText;
            TodayHighText.Text = $"{Math.Round(snapshot.TodayHighC):0}°";
            TodayLowText.Text = $"{Math.Round(snapshot.TodayLowC):0}°";
            FeelsLikeText.Text = $"{Math.Round(snapshot.ApparentTempC):0}°";
            HumidityText.Text = $"{snapshot.HumidityPercent}%";
            WindText.Text = $"{Math.Round(snapshot.WindSpeedKmh):0} km/h";

            ForecastList.ItemsSource = snapshot.NextFiveDays;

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

        private void UpdateWeatherSwitchColors(WidgetThemePalette palette)
        {
            Color accent = ResolveAccentColor(palette);
            if (_settings.ShowWeather)
            {
                WeatherSwitchTrack.Background = new SolidColorBrush(Color.FromArgb(220, accent.R, accent.G, accent.B));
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

        private Color ResolveAccentColor(WidgetThemePalette palette)
        {
            string hex = string.IsNullOrWhiteSpace(_settings.AccentColor) ||
                         string.Equals(_settings.AccentColor, "Auto", StringComparison.OrdinalIgnoreCase)
                ? palette.DefaultAccentHex
                : _settings.AccentColor;
            return ParseColor(hex, palette.DefaultAccentHex);
        }

        private void ApplyThemeAndAccent()
        {
            WidgetThemePalette palette = ThemeCatalog.Resolve(_settings.Theme);
            _settings.Theme = palette.Id;

            double opacity = Math.Max(0.45, Math.Min(1.0, _settings.GlassOpacity));
            double effectiveAlpha = Math.Max(0.28, Math.Min(0.98, opacity * palette.OpacityMultiplier));
            byte aTop = (byte)Math.Round(effectiveAlpha * 255);
            byte aBottom = (byte)Math.Round(Math.Min(0.99, effectiveAlpha + 0.05) * 255);

            Color topBase = ParseColor(palette.BgTopHex, "#0B1324");
            Color botBase = ParseColor(palette.BgBottomHex, "#060B16");
            GlassTopStop.Color = Color.FromArgb(aTop, topBase.R, topBase.G, topBase.B);
            GlassBottomStop.Color = Color.FromArgb(aBottom, botBase.R, botBase.G, botBase.B);

            RimTopStop.Color = ParseColor(palette.BorderTopHex, "#44FFFFFF");
            RimMidStop.Color = ParseColor(palette.BorderMidHex, "#16FFFFFF");
            RimBottomStop.Color = ParseColor(palette.BorderBottomHex, "#0BFFFFFF");

            Color accent = ResolveAccentColor(palette);
            Color accentText = palette.IsLight ? DarkenColor(accent, 0.72) : LightenColor(accent, 0.35);
            Color accentPillBg = Color.FromArgb(palette.IsLight ? (byte)32 : (byte)28, accent.R, accent.G, accent.B);
            Color accentPillBorder = Color.FromArgb(palette.IsLight ? (byte)85 : (byte)64, accent.R, accent.G, accent.B);

            SetBrush("PrimaryTextBrush", palette.PrimaryTextHex);
            SetBrush("SecondaryTextBrush", palette.SecondaryTextHex);
            SetBrush("MutedTextBrush", palette.MutedTextHex);
            Resources["AccentTextBrush"] = new SolidColorBrush(accentText);
            Resources["AccentPillBgBrush"] = new SolidColorBrush(accentPillBg);
            Resources["AccentPillBorderBrush"] = new SolidColorBrush(accentPillBorder);
            SetBrush("SubCardBgBrush", palette.SubCardBgHex);
            SetBrush("SubCardBorderBrush", palette.SubCardBorderHex);
            SetBrush("DividerBrush", palette.DividerHex);
            SetBrush("HeaderBtnBgBrush", palette.HeaderBtnBgHex);
            SetBrush("HeaderBtnBorderBrush", palette.HeaderBtnBorderHex);
            SetBrush("HeaderBtnFgBrush", palette.HeaderBtnFgHex);
            SetBrush("ForecastHoverBgBrush", palette.ForecastHoverBgHex);
            SetBrush("ForecastTrackBgBrush", palette.ForecastTrackBgHex);
            SetBrush("HighTempBrush", palette.HighTempHex);
            SetBrush("LowTempBrush", palette.LowTempHex);
            Resources["PrecipBrush"] = new SolidColorBrush(accent);

            UpdateWeatherSwitchColors(palette);
            ApplyGlowColors(palette);
        }

        private void ApplyGlowColors(WidgetThemePalette palette)
        {
            bool customAccent = !string.IsNullOrWhiteSpace(_settings.AccentColor) &&
                                !string.Equals(_settings.AccentColor, "Auto", StringComparison.OrdinalIgnoreCase);

            if (customAccent)
            {
                Color accent = ResolveAccentColor(palette);
                PrimaryGlowStop.Color = accent;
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

            Color accent = ResolveAccentColor(ThemeCatalog.Resolve(_settings.Theme));
            PinIconPath.Fill = _settings.LayerMode == "Topmost"
                ? new SolidColorBrush(accent)
                : Brushes.Transparent;

            if (_trayService != null)
            {
                _trayService.SetVisible(_settings.ShowTrayIcon);
                _trayService.SyncState(
                    _settings.ShowWeather,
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

            _settingsWindow = new SettingsWindow(_settings, _geocodingService, _updateService, _availableUpdate);
            _settingsWindow.SettingsApplied += ApplyAllSettingsLive;
            _settingsWindow.UpdateFound += info => ApplyUpdateAvailability(info);
            _settingsWindow.InstallUpdateRequested += async () => await StartSelfUpdateAsync();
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
                SyncMenuAndTrayState();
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
                ApplyUpdateAvailability(update);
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
            _weatherCts?.Cancel();
            _settingsWindow?.Close();
            _trayClockBar?.Close();
            _layerManager.Dispose();
            _trayService?.Dispose();
        }
    }
}
