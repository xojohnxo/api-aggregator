namespace ApiAggregator.Api.Models;

public enum SortField { Date, Relevance }

/// <summary>Parameters of GET /api/aggregate.</summary>
public sealed record AggregationQuery
{
    /// <summary>Search term sent to the sources (also used as weather city).</summary>
    public string Query { get; init; } = "athens";
    /// <summary>Only items with this category (weather, news, repository).</summary>
    public string? Category { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    /// <summary>Comma separated source names to restrict the call to.</summary>
    public string? Sources { get; init; }
    public SortField SortBy { get; init; } = SortField.Date;
    public bool Descending { get; init; } = true;
    public int Limit { get; init; } = 50;
}
