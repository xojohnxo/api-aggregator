using System.Diagnostics;

namespace ApiAggregator.Api.Stats;

/// <summary>
/// DelegatingHandler that times every outgoing HTTP call (including failed ones)
/// and records it in <see cref="ApiStatsStore"/> under the API's name.
/// </summary>
public sealed class StatsHandler(string apiName, ApiStatsStore store) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            return await base.SendAsync(request, ct);
        }
        finally
        {
            store.Record(apiName, Stopwatch.GetElapsedTime(start));
        }
    }
}
