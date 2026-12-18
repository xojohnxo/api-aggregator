using ApiAggregator.Api.Stats;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/stats")]
public sealed class StatsController(ApiStatsStore store) : ControllerBase
{
    /// <summary>Per-API request count, average response time and fast/average/slow buckets.</summary>
    [HttpGet]
    public ActionResult<IReadOnlyList<ApiStatsSnapshot>> Get() => Ok(store.GetSnapshots());
}
