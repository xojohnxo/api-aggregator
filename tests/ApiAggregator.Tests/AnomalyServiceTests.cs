using ApiAggregator.Api.Stats;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests;

public class AnomalyServiceTests
{
    private static PerformanceAnomalyService Create(ApiStatsStore store) =>
        new(store, NullLogger<PerformanceAnomalyService>.Instance, new ConfigurationBuilder().Build());

    [Fact]
    public void Flags_api_whose_recent_average_is_over_50_percent_above_overall()
    {
        var clock = new FakeTimeProvider();
        var store = new ApiStatsStore(clock);
        for (var i = 0; i < 20; i++) store.Record("Slowing", TimeSpan.FromMilliseconds(100)); // old, fast
        clock.Advance(TimeSpan.FromMinutes(10));
        for (var i = 0; i < 5; i++) store.Record("Slowing", TimeSpan.FromMilliseconds(400));  // recent, slow
        for (var i = 0; i < 20; i++) store.Record("Steady", TimeSpan.FromMilliseconds(100));

        Assert.Equal(["Slowing"], Create(store).Analyze());
    }
}
