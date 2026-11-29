using System;
using System.Collections.Generic;
using System.Globalization;

namespace TehranWidget.Models
{
    public sealed class CityOption
    {
        public string Name { get; init; } = "Tehran";
        public string Country { get; init; } = "Iran";
        public string? Admin1 { get; init; }
        public double Latitude { get; init; } = 35.6892;
        public double Longitude { get; init; } = 51.3890;
        public string Timezone { get; init; } = "Asia/Tehran";

        public string ShortLabel => string.IsNullOrWhiteSpace(Country) ? Name : $"{Name}, {Country}";

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Admin1) &&
                    !string.Equals(Admin1, Name, StringComparison.OrdinalIgnoreCase))
                {
                    return $"{Name}, {Admin1}, {Country}";
                }
                return ShortLabel;
            }
        }

        public string CoordinatesLabel => string.Format(
            CultureInfo.InvariantCulture,
            "{0:F2}°, {1:F2}°",
            Latitude,
            Longitude);

        public override string ToString() => DisplayName;
    }

    public static class CityCatalog
    {
        public static CityOption DefaultTehran => BuiltInCities[0];

        public static IReadOnlyList<CityOption> BuiltInCities { get; } = new List<CityOption>
        {
            new CityOption { Name = "Tehran", Country = "Iran", Latitude = 35.6892, Longitude = 51.3890, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Mashhad", Country = "Iran", Admin1 = "Razavi Khorasan", Latitude = 36.2605, Longitude = 59.6168, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Isfahan", Country = "Iran", Latitude = 32.6539, Longitude = 51.6660, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Shiraz", Country = "Iran", Admin1 = "Fars", Latitude = 29.5918, Longitude = 52.5837, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Tabriz", Country = "Iran", Admin1 = "East Azerbaijan", Latitude = 38.0962, Longitude = 46.2738, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Karaj", Country = "Iran", Admin1 = "Alborz", Latitude = 35.8327, Longitude = 50.9915, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Ahvaz", Country = "Iran", Admin1 = "Khuzestan", Latitude = 31.3183, Longitude = 48.6706, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Qom", Country = "Iran", Latitude = 34.6416, Longitude = 50.8746, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Rasht", Country = "Iran", Admin1 = "Gilan", Latitude = 37.2808, Longitude = 49.5832, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Kish", Country = "Iran", Admin1 = "Hormozgan", Latitude = 26.5578, Longitude = 53.9803, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Yazd", Country = "Iran", Latitude = 31.8974, Longitude = 54.3569, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Kerman", Country = "Iran", Latitude = 30.2839, Longitude = 57.0834, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Urmia", Country = "Iran", Admin1 = "West Azerbaijan", Latitude = 37.5527, Longitude = 45.0761, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Kermanshah", Country = "Iran", Latitude = 34.3142, Longitude = 47.0650, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Bandar Abbas", Country = "Iran", Admin1 = "Hormozgan", Latitude = 27.1865, Longitude = 56.2808, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Sari", Country = "Iran", Admin1 = "Mazandaran", Latitude = 36.5633, Longitude = 53.0601, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Hamedan", Country = "Iran", Latitude = 34.7982, Longitude = 48.5146, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Ardabil", Country = "Iran", Latitude = 38.2498, Longitude = 48.2933, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Qazvin", Country = "Iran", Latitude = 36.2688, Longitude = 50.0041, Timezone = "Asia/Tehran" },
            new CityOption { Name = "Zanjan", Country = "Iran", Latitude = 36.6736, Longitude = 48.4787, Timezone = "Asia/Tehran" },
            new CityOption { Name = "London", Country = "United Kingdom", Latitude = 51.5072, Longitude = -0.1276, Timezone = "Europe/London" },
            new CityOption { Name = "New York", Country = "United States", Latitude = 40.7128, Longitude = -74.0060, Timezone = "America/New_York" },
            new CityOption { Name = "Toronto", Country = "Canada", Latitude = 43.6532, Longitude = -79.3832, Timezone = "America/Toronto" },
            new CityOption { Name = "Dubai", Country = "UAE", Latitude = 25.2048, Longitude = 55.2708, Timezone = "Asia/Dubai" },
            new CityOption { Name = "Istanbul", Country = "Turkey", Latitude = 41.0082, Longitude = 28.9784, Timezone = "Europe/Istanbul" },
            new CityOption { Name = "Berlin", Country = "Germany", Latitude = 52.5200, Longitude = 13.4050, Timezone = "Europe/Berlin" },
            new CityOption { Name = "Paris", Country = "France", Latitude = 48.8566, Longitude = 2.3522, Timezone = "Europe/Paris" },
            new CityOption { Name = "Tokyo", Country = "Japan", Latitude = 35.6762, Longitude = 139.6503, Timezone = "Asia/Tokyo" },
            new CityOption { Name = "Sydney", Country = "Australia", Latitude = -33.8688, Longitude = 151.2093, Timezone = "Australia/Sydney" },
            new CityOption { Name = "Los Angeles", Country = "United States", Latitude = 34.0522, Longitude = -118.2437, Timezone = "America/Los_Angeles" }
        };
    }
}
