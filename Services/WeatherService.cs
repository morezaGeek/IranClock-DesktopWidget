using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TehranWidget.Models;

namespace TehranWidget.Services
{
    public sealed class WeatherService
    {
        private const double ForecastBarTrackWidthPx = 92.0;

        private readonly HttpClient _httpClient;
        private readonly TehranClockService _clockService;
        private readonly string _cacheDir;

        public WeatherService(TehranClockService clockService)
        {
            _clockService = clockService;
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(12)
            };
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("IranClockDesktopWidget/1.1");

            _cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "IranClockDesktopWidget");
            Directory.CreateDirectory(_cacheDir);
        }

        public async Task<WeatherSnapshot> GetWeatherAsync(CityOption city, CancellationToken cancellationToken = default)
        {
            string tzParam = string.IsNullOrWhiteSpace(city.Timezone) ? "auto" : city.Timezone;
            string url = string.Format(
                CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:F4}&longitude={1:F4}" +
                "&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,weather_code,wind_speed_10m" +
                "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
                "&timezone={2}&forecast_days=6",
                city.Latitude,
                city.Longitude,
                Uri.EscapeDataString(tzParam));

            string cachePath = Path.Combine(
                _cacheDir,
                string.Format(CultureInfo.InvariantCulture, "weather_cache_{0:F2}_{1:F2}.json", city.Latitude, city.Longitude));

            try
            {
                string json = await _httpClient.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                WeatherSnapshot snapshot = ParseOpenMeteoJson(json, city, isCachedFallback: false);
                try
                {
                    await File.WriteAllTextAsync(cachePath, json, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    // Cache write failures should not fail live updates.
                }
                return snapshot;
            }
            catch
            {
                if (File.Exists(cachePath))
                {
                    string cachedJson = await File.ReadAllTextAsync(cachePath, cancellationToken).ConfigureAwait(false);
                    return ParseOpenMeteoJson(cachedJson, city, isCachedFallback: true);
                }
                throw;
            }
        }

        private WeatherSnapshot ParseOpenMeteoJson(string json, CityOption city, bool isCachedFallback)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            JsonElement current = root.GetProperty("current");
            JsonElement daily = root.GetProperty("daily");

            double currentTemp = current.GetProperty("temperature_2m").GetDouble();
            double apparentTemp = current.GetProperty("apparent_temperature").GetDouble();
            int humidity = (int)Math.Round(current.GetProperty("relative_humidity_2m").GetDouble());
            double windSpeed = current.GetProperty("wind_speed_10m").GetDouble();
            int currentCode = current.GetProperty("weather_code").GetInt32();
            bool isDay = current.TryGetProperty("is_day", out JsonElement isDayEl) && isDayEl.GetInt32() == 1;

            (string currentText, WeatherIconKind currentIcon, string primaryGlow, string secondaryGlow) =
                MapWeatherCode(currentCode, isDay);

            JsonElement datesArr = daily.GetProperty("time");
            JsonElement codesArr = daily.GetProperty("weather_code");
            JsonElement maxArr = daily.GetProperty("temperature_2m_max");
            JsonElement minArr = daily.GetProperty("temperature_2m_min");
            bool hasPrecip = daily.TryGetProperty("precipitation_probability_max", out JsonElement precipArr);

            int totalDays = datesArr.GetArrayLength();
            double todayHigh = totalDays > 0 ? maxArr[0].GetDouble() : currentTemp;
            double todayLow = totalDays > 0 ? minArr[0].GetDouble() : currentTemp;

            var rawDays = new List<(DateOnly date, int code, double minC, double maxC, int precip)>();
            double globalMin = double.MaxValue;
            double globalMax = double.MinValue;

            int endIdx = Math.Min(totalDays - 1, 5);
            for (int i = 1; i <= endIdx; i++)
            {
                string? dateStr = datesArr[i].GetString();
                if (!DateOnly.TryParseExact(dateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly gDate))
                {
                    continue;
                }

                int code = codesArr[i].GetInt32();
                double maxC = maxArr[i].GetDouble();
                double minC = minArr[i].GetDouble();
                int precip = hasPrecip && i < precipArr.GetArrayLength() && precipArr[i].ValueKind == JsonValueKind.Number
                    ? precipArr[i].GetInt32()
                    : 0;

                if (minC < globalMin) globalMin = minC;
                if (maxC > globalMax) globalMax = maxC;
                rawDays.Add((gDate, code, minC, maxC, precip));
            }

            double span = Math.Max(1.0, globalMax - globalMin);
            var nextFiveDays = new List<DailyForecastItem>(rawDays.Count);

            foreach (var d in rawDays)
            {
                (string condText, WeatherIconKind iconKind, _, _) = MapWeatherCode(d.code, isDay: true);
                DateTime dt = d.date.ToDateTime(TimeOnly.MinValue);
                string weekdayShort = dt.ToString("ddd", CultureInfo.InvariantCulture);
                string weekdayFull = dt.ToString("dddd", CultureInfo.InvariantCulture);
                string jalaliShort = _clockService.FormatShortJalali(d.date);
                string jalaliFull = _clockService.FormatFullJalali(d.date);

                double leftRatio = (d.minC - globalMin) / span;
                double widthRatio = (d.maxC - d.minC) / span;
                double barLeft = Math.Max(0.0, Math.Round(leftRatio * ForecastBarTrackWidthPx, 1));
                double barWidth = Math.Max(14.0, Math.Round(widthRatio * ForecastBarTrackWidthPx, 1));
                if (barLeft + barWidth > ForecastBarTrackWidthPx)
                {
                    barLeft = Math.Max(0.0, ForecastBarTrackWidthPx - barWidth);
                }

                string startHex = TempToColorHex(d.minC);
                string endHex = TempToColorHex(d.maxC);

                string tooltip = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1})\n{2}  ·  Low {3:0}°C / High {4:0}°C  ·  Rain {5}%",
                    jalaliFull,
                    d.date.ToString("MMM d", CultureInfo.InvariantCulture),
                    condText,
                    Math.Round(d.minC),
                    Math.Round(d.maxC),
                    d.precip);

                nextFiveDays.Add(new DailyForecastItem
                {
                    GregorianDate = d.date,
                    WeekdayShort = weekdayShort,
                    WeekdayFull = weekdayFull,
                    JalaliShort = jalaliShort,
                    JalaliFull = jalaliFull,
                    WeatherCode = d.code,
                    ConditionText = condText,
                    IconKind = iconKind,
                    MinTempC = d.minC,
                    MaxTempC = d.maxC,
                    PrecipProbability = d.precip,
                    BarLeftPx = barLeft,
                    BarWidthPx = barWidth,
                    BarStartHex = startHex,
                    BarEndHex = endHex,
                    TooltipText = tooltip
                });
            }

            return new WeatherSnapshot
            {
                CityName = city.Name,
                CityCountry = city.Country,
                CurrentTempC = currentTemp,
                ApparentTempC = apparentTemp,
                HumidityPercent = humidity,
                WindSpeedKmh = windSpeed,
                WeatherCode = currentCode,
                ConditionText = currentText,
                IconKind = currentIcon,
                IsDay = isDay,
                TodayHighC = todayHigh,
                TodayLowC = todayLow,
                FetchedAtTehran = _clockService.GetTehranNow(),
                NextFiveDays = nextFiveDays,
                IsCachedFallback = isCachedFallback,
                PrimaryGlowHex = primaryGlow,
                SecondaryGlowHex = secondaryGlow
            };
        }

        private static string TempToColorHex(double tempC)
        {
            if (tempC <= 5.0) return "#38BDF8";
            if (tempC <= 14.0) return "#2DD4BF";
            if (tempC <= 24.0) return "#FBBF24";
            return "#FB7185";
        }

        public static (string Description, WeatherIconKind Icon, string PrimaryGlowHex, string SecondaryGlowHex) MapWeatherCode(
            int code, bool isDay)
        {
            return code switch
            {
                0 => isDay
                    ? ("Clear Sky", WeatherIconKind.ClearDay, "#F59E0B", "#0EA5E9")
                    : ("Clear Night", WeatherIconKind.ClearNight, "#6366F1", "#0284C7"),
                1 => isDay
                    ? ("Mainly Clear", WeatherIconKind.ClearDay, "#F59E0B", "#0284C7")
                    : ("Mostly Clear", WeatherIconKind.ClearNight, "#6366F1", "#1D4ED8"),
                2 => isDay
                    ? ("Partly Cloudy", WeatherIconKind.PartlyCloudyDay, "#FBBF24", "#0EA5E9")
                    : ("Partly Cloudy", WeatherIconKind.PartlyCloudyNight, "#818CF8", "#1E40AF"),
                3 => ("Overcast", WeatherIconKind.Cloudy, "#64748B", "#1E293B"),
                45 or 48 => ("Foggy", WeatherIconKind.Fog, "#94A3B8", "#334155"),
                51 or 53 or 55 or 56 or 57 => ("Drizzle", WeatherIconKind.Drizzle, "#38BDF8", "#0369A1"),
                61 or 63 or 66 or 80 => ("Rain Showers", WeatherIconKind.Rain, "#0EA5E9", "#1D4ED8"),
                65 or 67 or 81 or 82 => ("Heavy Rain", WeatherIconKind.HeavyRain, "#0284C7", "#1E3A8A"),
                71 or 73 or 75 or 77 or 85 or 86 => ("Snow", WeatherIconKind.Snow, "#BAE6FD", "#38BDF8"),
                95 or 96 or 99 => ("Thunderstorm", WeatherIconKind.Storm, "#8B5CF6", "#0284C7"),
                _ => isDay
                    ? ("Partly Cloudy", WeatherIconKind.PartlyCloudyDay, "#38BDF8", "#1D4ED8")
                    : ("Cloudy Night", WeatherIconKind.PartlyCloudyNight, "#6366F1", "#1E40AF")
            };
        }
    }
}
