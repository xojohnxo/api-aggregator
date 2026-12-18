using ApiAggregator.Api.Infrastructure;
using ApiAggregator.Api.Models;
using ApiAggregator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/aggregate")]
public sealed class AggregateController(IAggregationService service, ILogger<AggregateController> logger) : ControllerBase
{
    /// <summary>Aggregated data from all configured external APIs.</summary>
    /// <param name="query" example="athens">Search term (city for weather).</param>
    /// <param name="category">weather, news or repository.</param>
    /// <param name="from">ISO 8601 date, e.g. 2026-01-01.</param>
    /// <param name="to">ISO 8601 date, e.g. 2026-12-31.</param>
    /// <param name="sources" example="OpenMeteo,GitHub,HackerNews">Comma separated: OpenMeteo, GitHub, HackerNews.</param>
    /// <param name="sortBy">Date or Relevance.</param>
    /// <param name="order">asc or desc.</param>
    /// <param name="limit" example="50">1-500.</param>
    [HttpGet]
    [ProducesResponseType(typeof(AggregationResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<AggregationResult>> Get(
        [FromQuery] string query = "athens",
        [FromQuery] string? category = null,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        [FromQuery] string? sources = null,
        [FromQuery] SortField sortBy = SortField.Date,
        [FromQuery, SwaggerParameter(AllowedValues = ["asc", "desc"])] string order = "desc",
        [FromQuery, SwaggerParameter(Minimum = 1, Maximum = 500)] int limit = 50,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return BadRequest(new { error = "query must not be empty" });
        if (order is not ("asc" or "desc")) return BadRequest(new { error = "order must be asc or desc" });
        if (from is not null && to is not null && from > to) return BadRequest(new { error = "from must be <= to" });

        var q = new AggregationQuery
        {
            Query = query, Category = category, From = from, To = to, Sources = sources,
            SortBy = sortBy, Descending = order == "desc", Limit = limit,
        };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = await service.AggregateAsync(q, ct);
        logger.LogInformation(
            "Search query={Query} category={Category} sources={Sources} sortBy={SortBy} -> {Count} items in {ElapsedMs} ms [{States}]",
            query, category ?? "all", sources ?? "all", sortBy, result.Items.Count, sw.ElapsedMilliseconds,
            string.Join(", ", result.Sources.Select(s => $"{s.Source}:{s.State}")));
        return Ok(result);
    }
}
