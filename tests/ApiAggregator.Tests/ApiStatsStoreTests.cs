using ApiAggregator.Api.Stats;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests;

public class ApiStatsStoreTests
{
    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Groups_requests_into_buckets_with_average_per_bucket()
    {
        var store = new ApiStatsStore(new FakeTimeProvider());
        foreach (var ms in new[] { 50, 70, 150, 250, 350 }) store.Record("A", Ms(ms));

        var s = Assert.Single(store.GetSnapshots());
        Assert.Equal(5, s.TotalRequests);
        Assert.Equal(174, s.AverageResponseMs);
        Assert.Equal(new BucketStats(2, 60), s.Buckets["fast"]);
        Assert.Equal(new BucketStats(1, 150), s.Buckets["average"]);
        Assert.Equal(new BucketStats(2, 300), s.Buckets["slow"]);
    }

    [Fact]
    public async Task Is_thread_safe_under_concurrent_writes_and_reads()
    {
        var store = new ApiStatsStore(new FakeTimeProvider());
        var writers = Enumerable.Range(0, 16).Select(i => Task.Run(() =>
        {
            for (var n = 0; n < 2000; n++) store.Record(i % 2 == 0 ? "A" : "B", Ms(n % 300));
        }));
        var reader = Task.Run(() => { for (var n = 0; n < 500; n++) store.GetSnapshots(); });
        await Task.WhenAll(writers.Append(reader));

        var snaps = store.GetSnapshots();
        Assert.Equal(32000, snaps.Sum(s => s.TotalRequests));
        Assert.All(snaps, s => Assert.Equal(s.TotalRequests, s.Buckets.Values.Sum(b => b.Count)));
    }
}
