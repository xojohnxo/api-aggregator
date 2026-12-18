using ApiAggregator.Api.Models;

namespace ApiAggregator.Api.Sources;

/// <summary>
/// Implemented by every external API. To add one, implement this interface and add an
/// AddSource&lt;T&gt;() line in Program.cs.
/// </summary>
public interface IExternalApiSource
{
    /// <summary>Unique name, used in stats, cache keys and the "sources" filter.</summary>
    string Name { get; }

    /// <summary>
    /// Category of the items this source returns, e.g. "weather". Requests filtered by another
    /// category don't call this source.
    /// </summary>
    string Category { get; }

    Task<IReadOnlyList<AggregatedItem>> FetchAsync(string query, CancellationToken ct);
}
