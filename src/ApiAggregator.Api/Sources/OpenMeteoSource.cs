using System.Globalization;
using System.Text.Json;
using ApiAggregator.Api.Models;

namespace ApiAggregator.Api.Sources;

/// <summary>Weather via Open-Meteo (no API key). The query is treated as a city name.</summary>
public sealed class OpenMeteoSource(HttpClient http) : IExternalApiSource
{
    public const string SourceName = "OpenMeteo";
    public const string SourceCategory = "weather";
    public string Name => SourceName;
    public string Category => SourceCategory;

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(string query, CancellationToken ct)
    {
        var geoUrl = $"https://geocoding-api.open-meteo.com/v1/search?count=1&name={Uri.EscapeDataString(query)}";
        using var geoDoc = await GetJsonAsync(geoUrl, ct);
        if (!geoDoc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return [];

        var place = results[0];
        var lat = place.GetProperty("latitude").GetDouble().ToString(CultureInfo.InvariantCulture);
        var lon = place.GetProperty("longitude").GetDouble().ToString(CultureInfo.InvariantCulture);
        var city = place.GetProperty("name").GetString() ?? query;

        var url = $"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current_weather=true";
        using var doc = await GetJsonAsync(url, ct);
        return Parse(doc.RootElement, city);
    }

    internal static IReadOnlyList<AggregatedItem> Parse(JsonElement root, string city)
    {
        if (!root.TryGetProperty("current_weather", out var cw)) return [];
        var temp = cw.GetProperty("temperature").GetDouble();
        var wind = cw.GetProperty("windspeed").GetDouble();
        var time = DateTime.TryParse(cw.GetProperty("time").GetString(), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            ? new DateTimeOffset(t, TimeSpan.Zero) : DateTimeOffset.UtcNow;

        return [new AggregatedItem(SourceName, string.Create(CultureInfo.InvariantCulture, $"Weather in {city}: {temp:0.#}°C"),
            string.Create(CultureInfo.InvariantCulture, $"Wind {wind:0.#} km/h"), null, SourceCategory, time, 1.0)];
    }

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        using var resp = await http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }
}
