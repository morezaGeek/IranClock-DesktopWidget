using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TehranWidget.Models;
using TehranWidget.Services;

namespace TehranWidget
{
    public partial class SettingsWindow : Window
    {
        private sealed class ThemeSwatchVm
        {
            public string Id { get; init; } = "";
            public string DisplayName { get; init; } = "";
            public string SwatchTopHex { get; init; } = "";
            public string SwatchBottomHex { get; init; } = "";
            public string AccentHex { get; init; } = "";
            public string TitleColor { get; init; } = "#FFFFFF";
            public string BorderColor { get; init; } = "#22FFFFFF";
            public Visibility SelectedVisibility { get; init; } = Visibility.Collapsed;
        }

        private sealed class AccentChipVm
        {
            public string Id { get; init; } = "";
            public string Label { get; init; } = "";
            public string SwatchHex { get; init; } = "";
            public string RingBrush { get; init; } = "#24FFFFFF";
            public Visibility AutoLabelVisibility { get; init; } = Visibility.Collapsed;
        }

        private sealed class FontChoiceVm
        {
            public string Id { get; init; } = "";
            public string DisplayName { get; init; } = "";
            public FontFamily Family { get; init; } = new FontFamily("Segoe UI");
        }

        private readonly WidgetSettings _settings;
        private readonly GeocodingService _geocodingService;
        private readonly UpdateService _updateService;
        private bool _isInitializing = true;

        public event Action? SettingsApplied;
        public event Action<CityOption>? CitySelected;
        public event Action<bool>? StartupToggled;
        public event Action<bool>? ElevatedStartupToggled;
        public event Action<UpdateInfo?>? UpdateFound;
        public event Action? InstallUpdateRequested;
        public event Action? RunAsAdminRequested;

        public SettingsWindow(
            WidgetSettings settings,
            GeocodingService geocodingService,
            UpdateService updateService,
            UpdateInfo? availableUpdate = null,
            HardwareSnapshot? initialHardware = null)
        {
            InitializeComponent();
            _settings = settings;
            _geocodingService = geocodingService;
            _updateService = updateService;

            Loaded += SettingsWindow_Loaded;
            PopulateControls(availableUpdate, initialHardware);
            _isInitializing = false;
        }

        private void SettingsWindow_Loaded(object sender, RoutedEventArgs e)
        {
            double maxH = Math.Min(820, Math.Max(480, SystemParameters.WorkArea.Height - 40));
            MaxHeight = maxH;
            SettingsScrollViewer.MaxHeight = Math.Max(340, maxH - 125);
        }

        private void PopulateControls(UpdateInfo? availableUpdate, HardwareSnapshot? initialHardware)
        {
            RefreshThemeSwatches();
            RefreshAccentChips();
            RefreshContrastButtons();
            PopulateFontChoices();

            int opacityPct = (int)Math.Round(Math.Max(0.45, Math.Min(1.0, _settings.GlassOpacity)) * 100);
            OpacitySlider.Value = opacityPct;
            OpacityValueText.Text = $"{opacityPct}%";

            var cities = new List<CityOption>(CityCatalog.BuiltInCities);
            CityOption current = _settings.ToCityOption();
            int matchIdx = cities.FindIndex(c =>
                string.Equals(c.Name, current.Name, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(c.Latitude - current.Latitude) < 0.15);

            if (matchIdx < 0)
            {
                cities.Insert(0, current);
                matchIdx = 0;
            }

            CityComboBox.ItemsSource = cities;
            CityComboBox.SelectedIndex = matchIdx;
            UpdateActiveCityBadge(current);

            ShowWeatherToggle.IsChecked = _settings.ShowWeather;
            ShowHardwareToggle.IsChecked = _settings.ShowHardware;
            ShowPowerInputToggle.IsChecked = _settings.ShowPowerInput;
            TrayClockBarToggle.IsChecked = _settings.ShowTrayClockBar;
            TrayIconToggle.IsChecked = _settings.ShowTrayIcon;
            HideDesktopToggle.IsChecked = _settings.HideDesktopWidget;
            Use24HourToggle.IsChecked = _settings.Use24Hour;
            ShowSecondsToggle.IsChecked = _settings.ShowSeconds;
            LockPositionToggle.IsChecked = _settings.LockPosition;
            StartupToggle.IsChecked = StartupManager.IsStartupEnabled();
            ElevatedStartupToggle.IsChecked = StartupManager.IsElevatedStartupEnabled();
            TaskbarButtonToggle.IsChecked = _settings.ShowInTaskbarButton;

            TrayOffsetText.Text = $"{_settings.TrayClockOffsetX} px";
            SelectComboByTag(HardwareIntervalComboBox, Math.Clamp(_settings.HardwareRefreshSeconds, 1, 5).ToString());
            SelectComboByTag(TrayPlacementComboBox, _settings.TrayPlacementMode);
            SelectComboByTag(TrayFormatComboBox, _settings.TrayDateFormat);
            SelectComboByTag(LayerComboBox, _settings.LayerMode);

            VersionLabelText.Text = $"IranClock&DesktopWidget {UpdateService.GetCurrentVersionDisplay()}";
            SetUpdateInfo(availableUpdate);
            UpdateHardwareStatus(initialHardware);
        }

        public void UpdateHardwareStatus(HardwareSnapshot? snap)
        {
            bool elevated = snap?.IsElevated ?? HardwareMonitorService.CheckIsElevated();
            if (snap?.CpuTempC.HasValue == true)
            {
                HardwareSensorStatusText.Text = $"All sensors active · CPU Temp via {snap.CpuTempSource} · GPU via {snap.GpuSource}";
                HardwareSensorStatusText.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                RunAsAdminButton.Visibility = Visibility.Collapsed;
            }
            else if (elevated)
            {
                HardwareSensorStatusText.Text = "Running as Administrator · Install PawnIO if CPU temp is N/A";
                HardwareSensorStatusText.Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252));
                RunAsAdminButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                HardwareSensorStatusText.Text = "CPU Clock/Power & GPU active · Run as Admin for CPU Temp";
                HardwareSensorStatusText.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                RunAsAdminButton.Visibility = Visibility.Visible;
            }
        }

        public void SetUpdateInfo(UpdateInfo? info)
        {
            if (info != null)
            {
                UpdateStatusText.Text = $"Update available: {info.TagName}";
                UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                InstallUpdateButton.Content = $"Update to {info.TagName}";
                InstallUpdateButton.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateStatusText.Text = "Up to date · Checks GitHub every 1 hour";
                UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(126, 147, 179));
                InstallUpdateButton.Visibility = Visibility.Collapsed;
            }
        }

        public void SetUpdateDownloading(int pct)
        {
            InstallUpdateButton.IsEnabled = false;
            InstallUpdateButton.Content = $"Downloading {pct}%";
        }

        private void RefreshContrastButtons()
        {
            bool strong = string.Equals(_settings.TextContrast, "Strong", StringComparison.OrdinalIgnoreCase);
            ContrastDefaultButton.Tag = strong ? null : "Selected";
            ContrastStrongButton.Tag = strong ? "Selected" : null;
        }

        private void PopulateFontChoices()
        {
            var list = new List<FontChoiceVm>();
            foreach (FontOption f in FontCatalog.Available)
            {
                list.Add(new FontChoiceVm
                {
                    Id = f.Id,
                    DisplayName = f.DisplayName,
                    Family = new FontFamily(f.FamilyChain)
                });
            }
            FontComboBox.ItemsSource = list;

            string activeId = FontCatalog.Resolve(_settings.FontId).Id;
            int idx = list.FindIndex(v => string.Equals(v.Id, activeId, StringComparison.OrdinalIgnoreCase));
            FontComboBox.SelectedIndex = idx >= 0 ? idx : 0;
        }

        private void ContrastDefaultButton_Click(object sender, RoutedEventArgs e) => SetContrast("Default");
        private void ContrastStrongButton_Click(object sender, RoutedEventArgs e) => SetContrast("Strong");

        private void SetContrast(string mode)
        {
            if (string.Equals(_settings.TextContrast, mode, StringComparison.OrdinalIgnoreCase)) return;
            _settings.TextContrast = mode;
            RefreshContrastButtons();
            SettingsApplied?.Invoke();
        }

        private void FontComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (FontComboBox.SelectedItem is FontChoiceVm vm &&
                !string.Equals(_settings.FontId, vm.Id, StringComparison.OrdinalIgnoreCase))
            {
                _settings.FontId = vm.Id;
                SettingsApplied?.Invoke();
            }
        }

        private void RefreshThemeSwatches()
        {
            string activeId = ThemeCatalog.Resolve(_settings.Theme).Id;
            var list = new List<ThemeSwatchVm>(ThemeCatalog.Themes.Count);
            foreach (WidgetThemePalette t in ThemeCatalog.Themes)
            {
                bool selected = string.Equals(t.Id, activeId, StringComparison.OrdinalIgnoreCase);
                list.Add(new ThemeSwatchVm
                {
                    Id = t.Id,
                    DisplayName = t.DisplayName,
                    SwatchTopHex = t.SwatchTopHex,
                    SwatchBottomHex = t.SwatchBottomHex,
                    AccentHex = t.DefaultAccentHex,
                    TitleColor = t.IsLight ? t.PrimaryTextHex : "#F8FAFC",
                    BorderColor = selected ? "#38BDF8" : (t.IsLight ? "#7794A3B8" : "#34FFFFFF"),
                    SelectedVisibility = selected ? Visibility.Visible : Visibility.Collapsed
                });
            }
            ThemeSwatchesList.ItemsSource = list;
        }

        private void RefreshAccentChips()
        {
            string activeAccentId = ThemeCatalog.FindAccentPreset(_settings.AccentColor)?.Id ?? "Auto";
            var list = new List<AccentChipVm>(ThemeCatalog.AccentPresets.Count);
            foreach (AccentPreset p in ThemeCatalog.AccentPresets)
            {
                bool selected = string.Equals(p.Id, activeAccentId, StringComparison.OrdinalIgnoreCase);
                list.Add(new AccentChipVm
                {
                    Id = p.Id,
                    Label = p.Label,
                    SwatchHex = p.SwatchHex,
                    RingBrush = selected ? "#FFFFFF" : "#30FFFFFF",
                    AutoLabelVisibility = p.IsAuto ? Visibility.Visible : Visibility.Collapsed
                });
            }
            AccentChipsList.ItemsSource = list;
        }

        private static void SelectComboByTag(ComboBox combo, string tag)
        {
            foreach (object item in combo.Items)
            {
                if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = cbi;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private void UpdateActiveCityBadge(CityOption city)
        {
            ActiveCityBadge.Text = $"Active: {city.ShortLabel} ({city.CoordinatesLabel})";
        }

        private void WindowCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            if (e.OriginalSource is DependencyObject source && IsInteractiveControl(source)) return;

            try { DragMove(); } catch { }
        }

        private static bool IsInteractiveControl(DependencyObject obj)
        {
            DependencyObject? cur = obj;
            while (cur != null)
            {
                if (cur is ButtonBase ||
                    cur is TextBoxBase ||
                    cur is ComboBox ||
                    cur is ComboBoxItem ||
                    cur is Slider ||
                    cur is Thumb ||
                    cur is ScrollBar)
                {
                    return true;
                }
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void ThemeSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is ThemeSwatchVm vm)
            {
                _settings.Theme = vm.Id;
                RefreshThemeSwatches();
                SettingsApplied?.Invoke();
            }
        }

        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing) return;
            int pct = (int)Math.Round(OpacitySlider.Value);
            OpacityValueText.Text = $"{pct}%";
            _settings.GlassOpacity = pct / 100.0;
            SettingsApplied?.Invoke();
        }

        private void AccentChip_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is AccentChipVm vm)
            {
                _settings.AccentColor = vm.Id;
                RefreshAccentChips();
                SettingsApplied?.Invoke();
            }
        }

        private void ShowWeatherToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowWeather = ShowWeatherToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void ShowHardwareToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowHardware = ShowHardwareToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void ShowPowerInputToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowPowerInput = ShowPowerInputToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void HardwareIntervalComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (HardwareIntervalComboBox.SelectedItem is ComboBoxItem cbi &&
                cbi.Tag is string tag &&
                int.TryParse(tag, out int secs))
            {
                _settings.HardwareRefreshSeconds = Math.Clamp(secs, 1, 10);
                SettingsApplied?.Invoke();
            }
        }

        public void SyncStartupToggles()
        {
            StartupToggle.IsChecked = StartupManager.IsStartupEnabled();
            ElevatedStartupToggle.IsChecked = StartupManager.IsElevatedStartupEnabled();
        }

        private void RunAsAdminButton_Click(object sender, RoutedEventArgs e)
        {
            RunAsAdminRequested?.Invoke();
        }

        private void ElevatedStartupToggle_Click(object sender, RoutedEventArgs e)
        {
            ElevatedStartupToggled?.Invoke(ElevatedStartupToggle.IsChecked == true);
        }

        private void CityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (CityComboBox.SelectedItem is CityOption city)
            {
                UpdateActiveCityBadge(city);
                CitySelected?.Invoke(city);
            }
        }

        private async void SearchCityButton_Click(object sender, RoutedEventArgs e) => await PerformCitySearchAsync();

        private async void CitySearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) await PerformCitySearchAsync();
        }

        private async System.Threading.Tasks.Task PerformCitySearchAsync()
        {
            string q = CitySearchBox.Text.Trim();
            if (q.Length < 2)
            {
                SearchResultsList.Visibility = Visibility.Collapsed;
                return;
            }

            SearchCityButton.IsEnabled = false;
            SearchCityButton.Content = "...";
            try
            {
                List<CityOption> results = await _geocodingService.SearchCitiesAsync(q);
                SearchResultsList.ItemsSource = results;
                SearchResultsList.Visibility = results.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            finally
            {
                SearchCityButton.Content = "Search";
                SearchCityButton.IsEnabled = true;
            }
        }

        private void SearchResultItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is CityOption city)
            {
                _isInitializing = true;
                var list = (CityComboBox.ItemsSource as IEnumerable<CityOption>)?.ToList() ?? new List<CityOption>();
                int idx = list.FindIndex(c =>
                    string.Equals(c.Name, city.Name, StringComparison.OrdinalIgnoreCase) &&
                    Math.Abs(c.Latitude - city.Latitude) < 0.05);
                if (idx < 0)
                {
                    list.Insert(0, city);
                    CityComboBox.ItemsSource = list;
                    idx = 0;
                }
                CityComboBox.SelectedIndex = idx;
                _isInitializing = false;

                SearchResultsList.Visibility = Visibility.Collapsed;
                UpdateActiveCityBadge(city);
                CitySelected?.Invoke(city);
            }
        }

        private void TrayClockBarToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowTrayClockBar = TrayClockBarToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void TrayPlacementComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (TrayPlacementComboBox.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
            {
                _settings.TrayPlacementMode = tag;
                SettingsApplied?.Invoke();
            }
        }

        private void TrayFormatComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (TrayFormatComboBox.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
            {
                _settings.TrayDateFormat = tag;
                SettingsApplied?.Invoke();
            }
        }

        private void TrayOffsetLeft_Click(object sender, RoutedEventArgs e)
        {
            _settings.TrayClockOffsetX = Math.Max(-400, _settings.TrayClockOffsetX - 10);
            TrayOffsetText.Text = $"{_settings.TrayClockOffsetX} px";
            SettingsApplied?.Invoke();
        }

        private void TrayOffsetRight_Click(object sender, RoutedEventArgs e)
        {
            _settings.TrayClockOffsetX = Math.Min(400, _settings.TrayClockOffsetX + 10);
            TrayOffsetText.Text = $"{_settings.TrayClockOffsetX} px";
            SettingsApplied?.Invoke();
        }

        private void TrayOffsetReset_Click(object sender, RoutedEventArgs e)
        {
            _settings.TrayClockOffsetX = 0;
            TrayOffsetText.Text = "0 px";
            SettingsApplied?.Invoke();
        }

        private void TrayIconToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowTrayIcon = TrayIconToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void HideDesktopToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.HideDesktopWidget = HideDesktopToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void Use24HourToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.Use24Hour = Use24HourToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void ShowSecondsToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowSeconds = ShowSecondsToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void LayerComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (LayerComboBox.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
            {
                _settings.LayerMode = tag;
                SettingsApplied?.Invoke();
            }
        }

        private void LockPositionToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.LockPosition = LockPositionToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void StartupToggle_Click(object sender, RoutedEventArgs e)
        {
            StartupToggled?.Invoke(StartupToggle.IsChecked == true);
        }

        private void TaskbarButtonToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowInTaskbarButton = TaskbarButtonToggle.IsChecked == true;
            SettingsApplied?.Invoke();
        }

        private void GitHubLinkButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = UpdateService.RepoUrl,
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
        {
            CheckUpdatesButton.IsEnabled = false;
            CheckUpdatesButton.Content = "Checking...";
            UpdateStatusText.Text = "Checking GitHub releases...";
            UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252));

            try
            {
                UpdateInfo? info = await _updateService.CheckForUpdateAsync();
                SetUpdateInfo(info);
                UpdateFound?.Invoke(info);
            }
            catch
            {
                UpdateStatusText.Text = "Could not reach GitHub. Try again later.";
                UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165));
            }
            finally
            {
                CheckUpdatesButton.Content = "Check for Updates";
                CheckUpdatesButton.IsEnabled = true;
            }
        }

        private void InstallUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            InstallUpdateRequested?.Invoke();
        }
    }
}
