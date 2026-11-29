using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using TehranWidget.Models;

namespace TehranWidget.Services
{
    public sealed class SettingsService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private readonly string _settingsPath;

        public SettingsService()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appDataDir = Path.Combine(localAppData, "IranClockDesktopWidget");
            Directory.CreateDirectory(appDataDir);
            _settingsPath = Path.Combine(appDataDir, "settings.json");

            // Seamless migration from legacy TehranDesktopWidget settings
            if (!File.Exists(_settingsPath))
            {
                try
                {
                    string legacySettings = Path.Combine(localAppData, "TehranDesktopWidget", "settings.json");
                    if (File.Exists(legacySettings))
                    {
                        File.Copy(legacySettings, _settingsPath, overwrite: false);
                    }
                }
                catch
                {
                    // Ignore migration failure and fall back cleanly.
                }
            }
        }

        public WidgetSettings Load()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath);
                    WidgetSettings? loaded = JsonSerializer.Deserialize<WidgetSettings>(json);
                    if (loaded != null)
                    {
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to default settings if corrupted.
            }
            return new WidgetSettings();
        }

        public void Save(WidgetSettings settings)
        {
            try
            {
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                File.WriteAllText(_settingsPath, json);
            }
            catch
            {
                // Ignore transient disk lock errors.
            }
        }

        public static (double Left, double Top) GetDefaultPosition(double windowWidth, double windowHeight)
        {
            Rect workArea = SystemParameters.WorkArea;
            // Card has 24px shadow padding on all sides, so +4px window offset yields ~28px visual margin.
            double left = workArea.Right - windowWidth + 4.0;
            double top = workArea.Top + 4.0;
            return ClampToVirtualScreen(left, top, windowWidth, windowHeight);
        }

        public static (double Left, double Top) ClampToVirtualScreen(
            double left, double top, double windowWidth, double windowHeight)
        {
            double minLeft = SystemParameters.VirtualScreenLeft - 24.0;
            double maxLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - windowWidth + 24.0;
            double minTop = SystemParameters.VirtualScreenTop - 24.0;
            double maxTop = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Math.Min(windowHeight, 200.0);

            if (maxLeft < minLeft) maxLeft = minLeft;
            if (maxTop < minTop) maxTop = minTop;

            double clampedLeft = Math.Max(minLeft, Math.Min(maxLeft, left));
            double clampedTop = Math.Max(minTop, Math.Min(maxTop, top));
            return (clampedLeft, clampedTop);
        }
    }
}
