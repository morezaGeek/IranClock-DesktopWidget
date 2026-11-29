using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TehranWidget.Models;

namespace TehranWidget.Services
{
    public sealed class GeocodingService
    {
        private readonly HttpClient _httpClient;

        public GeocodingService()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(8)
            };
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("IranClockDesktopWidget/1.1");
        }

        public async Task<List<CityOption>> SearchCitiesAsync(string query, CancellationToken cancellationToken = default)
        {
            var results = new List<CityOption>();
            string trimmed = query?.Trim() ?? string.Empty;
            if (trimmed.Length < 2)
            {
                return results;
            }

            try
            {
                string url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(trimmed)}&count=8&language=en&format=json";
                string json = await _httpClient.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(json);

                if (!doc.RootElement.TryGetProperty("results", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                {
                    return results;
                }

                foreach (JsonElement item in arr.EnumerateArray())
                {
                    string name = item.TryGetProperty("name", out JsonElement nEl) ? (nEl.GetString() ?? "") : "";
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    string country = item.TryGetProperty("country", out JsonElement cEl) ? (cEl.GetString() ?? "") : "";
                    string? admin1 = item.TryGetProperty("admin1", out JsonElement aEl) ? aEl.GetString() : null;
                    double lat = item.TryGetProperty("latitude", out JsonElement latEl) ? latEl.GetDouble() : 0;
                    double lon = item.TryGetProperty("longitude", out JsonElement lonEl) ? lonEl.GetDouble() : 0;
                    string tz = item.TryGetProperty("timezone", out JsonElement tzEl) ? (tzEl.GetString() ?? "auto") : "auto";

                    results.Add(new CityOption
                    {
                        Name = name,
                        Country = country,
                        Admin1 = admin1,
                        Latitude = lat,
                        Longitude = lon,
                        Timezone = tz
                    });
                }
            }
            catch
            {
                // Return empty list gracefully on offline/network errors.
            }

            return results;
        }
    }
}
