using System;
using System.Collections.Generic;

namespace TehranWidget.Models
{
    public enum WeatherIconKind
    {
        ClearDay,
        ClearNight,
        PartlyCloudyDay,
        PartlyCloudyNight,
        Cloudy,
        Fog,
        Drizzle,
        Rain,
        HeavyRain,
        Snow,
        Storm
    }

    public sealed class DailyForecastItem
    {
        public DateOnly GregorianDate { get; init; }
        public string WeekdayShort { get; init; } = "";
        public string WeekdayFull { get; init; } = "";
        public string JalaliShort { get; init; } = "";
        public string JalaliFull { get; init; } = "";
        public int WeatherCode { get; init; }
        public string ConditionText { get; init; } = "";
        public WeatherIconKind IconKind { get; init; }
        public double MinTempC { get; init; }
        public double MaxTempC { get; init; }
        public int PrecipProbability { get; init; }
        public double BarLeftPx { get; init; }
        public double BarWidthPx { get; init; }
        public string BarStartHex { get; init; } = "#38BDF8";
        public string BarEndHex { get; init; } = "#FBBF24";
        public string TooltipText { get; init; } = "";

        public string MinTempDisplay => $"{(int)Math.Round(MinTempC)}°";
        public string MaxTempDisplay => $"{(int)Math.Round(MaxTempC)}°";
        public bool ShowPrecip => PrecipProbability >= 15;
        public string PrecipDisplay => $"{PrecipProbability}%";
    }

    public sealed class WeatherSnapshot
    {
        public string CityName { get; init; } = "Tehran";
        public string CityCountry { get; init; } = "Iran";
        public double CurrentTempC { get; init; }
        public double ApparentTempC { get; init; }
        public int HumidityPercent { get; init; }
        public double WindSpeedKmh { get; init; }
        public int WeatherCode { get; init; }
        public string ConditionText { get; init; } = "";
        public WeatherIconKind IconKind { get; init; }
        public bool IsDay { get; init; } = true;
        public double TodayHighC { get; init; }
        public double TodayLowC { get; init; }
        public DateTime FetchedAtTehran { get; init; }
        public List<DailyForecastItem> NextFiveDays { get; init; } = new List<DailyForecastItem>();
        public bool IsCachedFallback { get; init; }
        public string PrimaryGlowHex { get; init; } = "#38BDF8";
        public string SecondaryGlowHex { get; init; } = "#1D4ED8";
    }

    public sealed class WidgetSettings
    {
        public double? Left { get; set; }
        public double? Top { get; set; }
        public string LayerMode { get; set; } = "Desktop";
        public bool LockPosition { get; set; } = false;
        public bool Use24Hour { get; set; } = true;
        public string Theme { get; set; } = "Obsidian";
        public double GlassOpacity { get; set; } = 0.88;
        public string AccentColor { get; set; } = "Auto";
        public string TextContrast { get; set; } = "Default";
        public string FontId { get; set; } = "Roboto";

        public bool ShowWeather { get; set; } = false;
        public bool ForecastCollapsed { get; set; } = false;
        public bool ShowHardware { get; set; } = true;
        public bool ShowPowerInput { get; set; } = false;
        public int HardwareRefreshSeconds { get; set; } = 1;
        public bool ShowSeconds { get; set; } = false;

        public string CityName { get; set; } = "Tehran";
        public string CityCountry { get; set; } = "Iran";
        public double CityLatitude { get; set; } = 35.6892;
        public double CityLongitude { get; set; } = 51.3890;
        public string CityTimezone { get; set; } = "Asia/Tehran";

        public bool ShowTrayClockBar { get; set; } = false;
        public string TrayPlacementMode { get; set; } = "OverClock";
        public string TrayDateFormat { get; set; } = "Numeric";
        public int TrayClockOffsetX { get; set; } = 0;
        public bool ShowTrayIcon { get; set; } = true;
        public bool HideDesktopWidget { get; set; } = false;
        public bool ShowInTaskbarButton { get; set; } = false;

        public CityOption ToCityOption() => new CityOption
        {
            Name = CityName,
            Country = CityCountry,
            Latitude = CityLatitude,
            Longitude = CityLongitude,
            Timezone = CityTimezone
        };

        public void ApplyCity(CityOption city)
        {
            CityName = city.Name;
            CityCountry = city.Country;
            CityLatitude = city.Latitude;
            CityLongitude = city.Longitude;
            CityTimezone = string.IsNullOrWhiteSpace(city.Timezone) ? "auto" : city.Timezone;
        }
    }
}
