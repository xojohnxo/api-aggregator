using System.Text.Json;
using ApiAggregator.Api.Models;

namespace ApiAggregator.Api.Sources;

/// <summary>News stories via the Hacker News Algolia search API (no key).</summary>
public sealed class HackerNewsSource(HttpClient http) : IExternalApiSource
{
    public const string SourceName = "HackerNews";
    public const string SourceCategory = "news";
    public string Name => SourceName;
    public string Category => SourceCategory;

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(string query, CancellationToken ct)
    {
        var url = $"https://hn.algolia.com/api/v1/search?tags=story&hitsPerPage=10&query={Uri.EscapeDataString(query)}";
        using var resp = await http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return Parse(doc.RootElement);
    }

    internal static IReadOnlyList<AggregatedItem> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("hits", out var hits)) return [];
        var list = new List<AggregatedItem>();
        foreach (var h in hits.EnumerateArray())
        {
            var title = h.TryGetProperty("title", out var t) ? t.GetString() : null;
            if (string.IsNullOrWhiteSpace(title)) continue;
            var points = h.TryGetProperty("points", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
            var created = h.TryGetProperty("created_at_i", out var c) && c.ValueKind == JsonValueKind.Number
                ? DateTimeOffset.FromUnixTimeSeconds(c.GetInt64()) : DateTimeOffset.UtcNow;
            list.Add(new AggregatedItem(SourceName, title!, null,
                h.TryGetProperty("url", out var u) ? u.GetString() : null, SourceCategory, created, points));
        }
        return list;
    }
}
