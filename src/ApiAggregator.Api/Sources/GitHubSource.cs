using System.Globalization;
using System.Text.Json;
using ApiAggregator.Api.Models;

namespace ApiAggregator.Api.Sources;

/// <summary>Repository search via the GitHub REST API (token optional, see config).</summary>
public sealed class GitHubSource(HttpClient http) : IExternalApiSource
{
    public const string SourceName = "GitHub";
    public const string SourceCategory = "repository";
    public string Name => SourceName;
    public string Category => SourceCategory;

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(string query, CancellationToken ct)
    {
        var url = $"https://api.github.com/search/repositories?per_page=10&q={Uri.EscapeDataString(query)}";
        using var resp = await http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return Parse(doc.RootElement);
    }

    internal static IReadOnlyList<AggregatedItem> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("items", out var items)) return [];
        var list = new List<AggregatedItem>();
        foreach (var r in items.EnumerateArray())
        {
            var stars = r.TryGetProperty("stargazers_count", out var s) ? s.GetInt32() : 0;
            var updated = r.TryGetProperty("updated_at", out var u) && u.GetString() is { } us
                ? DateTimeOffset.Parse(us, CultureInfo.InvariantCulture) : DateTimeOffset.UtcNow;
            list.Add(new AggregatedItem(
                SourceName,
                r.GetProperty("full_name").GetString() ?? "",
                r.TryGetProperty("description", out var d) ? d.GetString() : null,
                r.TryGetProperty("html_url", out var h) ? h.GetString() : null,
                SourceCategory,
                updated,
                stars));
        }
        return list;
    }
}
