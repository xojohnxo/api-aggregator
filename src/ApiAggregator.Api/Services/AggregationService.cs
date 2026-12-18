using ApiAggregator.Api.Infrastructure;
using ApiAggregator.Api.Models;
using ApiAggregator.Api.Options;
using ApiAggregator.Api.Sources;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Api.Services;

public interface IAggregationService
{
    Task<AggregationResult> AggregateAsync(AggregationQuery query, CancellationToken ct);
}

/// <summary>
/// Calls the selected sources in parallel, caches each source's result, falls back to the last
/// good (stale) result when a source fails, then merges, filters and sorts.
/// A per-key lock makes concurrent requests for the same source and query share one external call.
/// </summary>
public sealed class AggregationService(
    IEnumerable<IExternalApiSource> sources,
    IMemoryCache cache,
    KeyedAsyncLock locks,
    IOptions<CacheOptions> cacheOptions,
    ILogger<AggregationService> logger) : IAggregationService
{
    private readonly CacheOptions _opt = cacheOptions.Value;

    public async Task<AggregationResult> AggregateAsync(AggregationQuery query, CancellationToken ct)
    {
        var selected = SelectSources(query.Sources, query.Category);
        var outcomes = await Task.WhenAll(selected.Select(s => FetchWithFallbackAsync(s, query.Query, ct)));

        var items = outcomes.SelectMany(o => o.Items).AsEnumerable();
        items = Filter(items, query);
        var sorted = Sort(items, query).Take(Math.Clamp(query.Limit, 1, 500)).ToList();
        return new AggregationResult(sorted, outcomes.Select(o => o.Status).ToList());
    }

    /// <summary>
    /// Applies the "sources" filter and skips sources of another category
    /// (category=weather calls only Open-Meteo).
    /// </summary>
    private IEnumerable<IExternalApiSource> SelectSources(string? nameFilter, string? category)
    {
        var selected = sources;
        if (!string.IsNullOrWhiteSpace(nameFilter))
        {
            var names = nameFilter.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            selected = selected.Where(s => names.Contains(s.Name));
        }
        if (!string.IsNullOrWhiteSpace(category))
            selected = selected.Where(s => s.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        return selected;
    }

    private async Task<(IReadOnlyList<AggregatedItem> Items, SourceStatus Status)> FetchWithFallbackAsync(
        IExternalApiSource source, string query, CancellationToken ct)
    {
        var freshKey = $"fresh:{source.Name}:{query.ToLowerInvariant()}";
        var staleKey = $"stale:{source.Name}:{query.ToLowerInvariant()}";

        if (TryGetFresh(freshKey, source, out var cached)) return cached;

        // Only one request fetches a given source and query; the others wait and then read the cache.
        using var _ = await locks.AcquireAsync(freshKey, ct);
        if (TryGetFresh(freshKey, source, out cached)) return cached;

        try
        {
            var items = await source.FetchAsync(query, ct);
            cache.Set(freshKey, items, TimeSpan.FromSeconds(_opt.FreshSeconds));
            cache.Set(staleKey, items, TimeSpan.FromMinutes(_opt.StaleMinutes));
            return (items, new SourceStatus(source.Name, SourceState.Ok, items.Count, null));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the caller went away, not a source failure
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Source {Source} failed", source.Name);
            if (cache.TryGetValue(staleKey, out IReadOnlyList<AggregatedItem>? stale) && stale is not null)
                return (stale, new SourceStatus(source.Name, SourceState.Fallback, stale.Count, ex.Message));
            return ([], new SourceStatus(source.Name, SourceState.Failed, 0, ex.Message));
        }
    }

    private bool TryGetFresh(string key, IExternalApiSource source,
        out (IReadOnlyList<AggregatedItem> Items, SourceStatus Status) result)
    {
        if (cache.TryGetValue(key, out IReadOnlyList<AggregatedItem>? hit) && hit is not null)
        {
            result = (hit, new SourceStatus(source.Name, SourceState.Cached, hit.Count, null));
            return true;
        }
        result = default;
        return false;
    }

    internal static IEnumerable<AggregatedItem> Filter(IEnumerable<AggregatedItem> items, AggregationQuery q)
    {
        if (!string.IsNullOrWhiteSpace(q.Category))
            items = items.Where(i => i.Category.Equals(q.Category, StringComparison.OrdinalIgnoreCase));
        if (q.From is { } from) items = items.Where(i => i.PublishedAt >= from);
        if (q.To is { } to) items = items.Where(i => i.PublishedAt <= to);
        return items;
    }

    internal static IEnumerable<AggregatedItem> Sort(IEnumerable<AggregatedItem> items, AggregationQuery q) =>
        (q.SortBy, q.Descending) switch
        {
            (SortField.Relevance, true) => items.OrderByDescending(i => i.Relevance).ThenByDescending(i => i.PublishedAt),
            (SortField.Relevance, false) => items.OrderBy(i => i.Relevance).ThenBy(i => i.PublishedAt),
            (_, true) => items.OrderByDescending(i => i.PublishedAt),
            _ => items.OrderBy(i => i.PublishedAt),
        };
}
