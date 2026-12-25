using System;
using System.Collections.Generic;
using System.IO;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using TehranWidget.Models;

namespace TehranWidget.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly Forms.NotifyIcon _notifyIcon;
        private readonly Forms.ToolStripMenuItem _updateAvailableItem;
        private readonly Forms.ToolStripMenuItem _showWeatherItem;
        private readonly Forms.ToolStripMenuItem _showHardwareItem;
        private readonly Forms.ToolStripMenuItem _trayClockBarItem;
        private readonly Forms.ToolStripMenuItem _layerDesktopItem;
        private readonly Forms.ToolStripMenuItem _layerTopmostItem;
        private readonly Forms.ToolStripMenuItem _layerNormalItem;
        private readonly Dictionary<string, Forms.ToolStripMenuItem> _themeItems = new Dictionary<string, Forms.ToolStripMenuItem>(StringComparer.OrdinalIgnoreCase);
        private readonly Forms.ToolStripMenuItem _use24HourItem;
        private readonly Forms.ToolStripMenuItem _lockPositionItem;
        private readonly Forms.ToolStripMenuItem _startupItem;

        public event Action? RefreshRequested;
        public event Action? UpdateRequested;
        public event Action? SettingsRequested;
        public event Action? ToggleWeatherRequested;
        public event Action? ToggleHardwareRequested;
        public event Action? ToggleTrayClockBarRequested;
        public event Action<string>? LayerModeRequested;
        public event Action<string>? ThemeRequested;
        public event Action? Toggle24HourRequested;
        public event Action? ToggleLockPositionRequested;
        public event Action? ResetPositionRequested;
        public event Action? ToggleStartupRequested;
        public event Action? BringToFrontRequested;
        public event Action? ExitRequested;

        public TrayIconService()
        {
            Drawing.Icon? icon = LoadTrayIcon();
            var menu = new Forms.ContextMenuStrip();

            var showItem = new Forms.ToolStripMenuItem("Show Widget", null, (_, _) => BringToFrontRequested?.Invoke());
            _updateAvailableItem = new Forms.ToolStripMenuItem("Update Available", null, (_, _) => UpdateRequested?.Invoke())
            {
                Visible = false
            };
            var settingsItem = new Forms.ToolStripMenuItem("Settings & Themes...", null, (_, _) => SettingsRequested?.Invoke());
            _showWeatherItem = new Forms.ToolStripMenuItem("Show Weather", null, (_, _) => ToggleWeatherRequested?.Invoke());
            _showHardwareItem = new Forms.ToolStripMenuItem("Show System Monitor", null, (_, _) => ToggleHardwareRequested?.Invoke());
            _trayClockBarItem = new Forms.ToolStripMenuItem("2-Line Tray Clock & Date", null, (_, _) => ToggleTrayClockBarRequested?.Invoke());
            var refreshItem = new Forms.ToolStripMenuItem("Refresh Weather", null, (_, _) => RefreshRequested?.Invoke());

            var layerMenu = new Forms.ToolStripMenuItem("Window Layer");
            _layerDesktopItem = new Forms.ToolStripMenuItem("Pin to Desktop", null, (_, _) => LayerModeRequested?.Invoke("Desktop"));
            _layerTopmostItem = new Forms.ToolStripMenuItem("Always on Top", null, (_, _) => LayerModeRequested?.Invoke("Topmost"));
            _layerNormalItem = new Forms.ToolStripMenuItem("Normal Window", null, (_, _) => LayerModeRequested?.Invoke("Normal"));
            layerMenu.DropDownItems.AddRange(new Forms.ToolStripItem[] { _layerDesktopItem, _layerTopmostItem, _layerNormalItem });

            var themeMenu = new Forms.ToolStripMenuItem("Widget Theme");
            foreach (WidgetThemePalette theme in ThemeCatalog.Themes)
            {
                string id = theme.Id;
                var item = new Forms.ToolStripMenuItem(theme.DisplayName, null, (_, _) => ThemeRequested?.Invoke(id));
                _themeItems[id] = item;
                themeMenu.DropDownItems.Add(item);
            }

            _use24HourItem = new Forms.ToolStripMenuItem("24-Hour Clock", null, (_, _) => Toggle24HourRequested?.Invoke());
            _lockPositionItem = new Forms.ToolStripMenuItem("Lock Position", null, (_, _) => ToggleLockPositionRequested?.Invoke());
            var resetPosItem = new Forms.ToolStripMenuItem("Reset Position (Top-Right)", null, (_, _) => ResetPositionRequested?.Invoke());
            _startupItem = new Forms.ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartupRequested?.Invoke());
            var exitItem = new Forms.ToolStripMenuItem("Exit", null, (_, _) => ExitRequested?.Invoke());

            menu.Items.Add(showItem);
            menu.Items.Add(_updateAvailableItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_showWeatherItem);
            menu.Items.Add(_showHardwareItem);
            menu.Items.Add(_trayClockBarItem);
            menu.Items.Add(refreshItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(layerMenu);
            menu.Items.Add(themeMenu);
            menu.Items.Add(_use24HourItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_lockPositionItem);
            menu.Items.Add(resetPosItem);
            menu.Items.Add(_startupItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            _notifyIcon = new Forms.NotifyIcon
            {
                Icon = icon ?? Drawing.SystemIcons.Application,
                Text = "IranClock&DesktopWidget",
                ContextMenuStrip = menu,
                Visible = true
            };
            _notifyIcon.DoubleClick += (_, _) => BringToFrontRequested?.Invoke();
        }

        public void SetVisible(bool visible)
        {
            _notifyIcon.Visible = visible;
        }

        public void UpdateTooltip(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _notifyIcon.Text = text.Length <= 63 ? text : text.Substring(0, 63);
        }

        public void SetUpdateAvailable(UpdateInfo? update)
        {
            if (update != null)
            {
                _updateAvailableItem.Text = $"Update Available ({update.TagName})";
                _updateAvailableItem.Visible = true;
            }
            else
            {
                _updateAvailableItem.Visible = false;
            }
        }

        public void SyncState(
            bool showWeather,
            bool showHardware,
            bool showTrayClockBar,
            string layerMode,
            string theme,
            bool use24Hour,
            bool lockPosition,
            bool startupEnabled)
        {
            _showWeatherItem.Checked = showWeather;
            _showHardwareItem.Checked = showHardware;
            _trayClockBarItem.Checked = showTrayClockBar;

            _layerDesktopItem.Checked = layerMode == "Desktop";
            _layerTopmostItem.Checked = layerMode == "Topmost";
            _layerNormalItem.Checked = layerMode == "Normal";

            string resolvedThemeId = ThemeCatalog.Resolve(theme).Id;
            foreach (var kvp in _themeItems)
            {
                kvp.Value.Checked = string.Equals(kvp.Key, resolvedThemeId, StringComparison.OrdinalIgnoreCase);
            }

            _use24HourItem.Checked = use24Hour;
            _lockPositionItem.Checked = lockPosition;
            _startupItem.Checked = startupEnabled;
        }

        private static Drawing.Icon? LoadTrayIcon()
        {
            try
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    return Drawing.Icon.ExtractAssociatedIcon(exePath);
                }
            }
            catch
            {
                // Fallback below.
            }
            return null;
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
    }
}
