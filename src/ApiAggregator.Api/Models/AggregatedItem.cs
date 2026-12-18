namespace ApiAggregator.Api.Models;

/// <summary>Unified item shape produced by every external source.</summary>
public sealed record AggregatedItem(
    string Source,
    string Title,
    string? Description,
    string? Url,
    string Category,
    DateTimeOffset PublishedAt,
    double Relevance);
