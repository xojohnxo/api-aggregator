namespace ApiAggregator.Api.Models;

public enum SourceState { Ok, Cached, Fallback, Failed }

/// <summary>Per-source outcome so callers can see partial failures.</summary>
public sealed record SourceStatus(string Source, SourceState State, int ItemCount, string? Error);

public sealed record AggregationResult(
    IReadOnlyList<AggregatedItem> Items,
    IReadOnlyList<SourceStatus> Sources);
