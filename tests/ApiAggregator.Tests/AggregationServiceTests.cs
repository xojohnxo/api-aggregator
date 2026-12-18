using System.Diagnostics;
using ApiAggregator.Api.Infrastructure;
using ApiAggregator.Api.Models;
using ApiAggregator.Api.Options;
using ApiAggregator.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Tests;

public class AggregationServiceTests
{
    private static AggregationService Create(params FakeSource[] sources) =>
        new(sources, new MemoryCache(new MemoryCacheOptions()), new KeyedAsyncLock(),
            Options.Create(new CacheOptions()),
            NullLogger<AggregationService>.Instance);

    private static Task<IReadOnlyList<AggregatedItem>> Ok(params AggregatedItem[] items) =>
        Task.FromResult<IReadOnlyList<AggregatedItem>>(items);

    [Fact]
    public async Task Calls_sources_in_parallel_and_merges_results()
    {
        async Task<IReadOnlyList<AggregatedItem>> Slow() { await Task.Delay(300); return [Items.Make()]; }
        var svc = Create(new FakeSource("A", _ => Slow()), new FakeSource("B", _ => Slow()), new FakeSource("C", _ => Slow()));
        var sw = Stopwatch.StartNew();
        var r = await svc.AggregateAsync(new AggregationQuery(), default);
        Assert.Equal(3, r.Items.Count); // merged
        Assert.True(sw.ElapsedMilliseconds < 800, $"took {sw.ElapsedMilliseconds}ms, expected parallel execution");
    }

    [Fact]
    public async Task Failed_source_does_not_break_the_response()
    {
        var svc = Create(new FakeSource("A", _ => Ok(Items.Make("A"))),
            new FakeSource("B", _ => throw new HttpRequestException("boom")));
        var r = await svc.AggregateAsync(new AggregationQuery(), default);
        Assert.Single(r.Items);
        var b = r.Sources.Single(s => s.Source == "B");
        Assert.Equal(SourceState.Failed, b.State);
        Assert.Equal("boom", b.Error);
    }

    [Fact]
    public async Task Falls_back_to_last_good_data_when_source_fails_after_cache_expiry()
    {
        var fail = false;
        var cache = new MemoryCache(new MemoryCacheOptions());
        var src = new FakeSource("A", _ => fail ? throw new HttpRequestException("down") : Ok(Items.Make("A", "old")));
        var svc = new AggregationService([src], cache, new KeyedAsyncLock(),
            Microsoft.Extensions.Options.Options.Create(new CacheOptions()), NullLogger<AggregationService>.Instance);

        await svc.AggregateAsync(new AggregationQuery(), default);
        cache.Remove("fresh:A:athens"); // simulate the fresh entry expiring
        fail = true;
        var r = await svc.AggregateAsync(new AggregationQuery(), default);

        Assert.Equal("old", Assert.Single(r.Items).Title);
        Assert.Equal(SourceState.Fallback, r.Sources[0].State);
    }

    [Fact]
    public async Task Second_call_is_served_from_cache()
    {
        var src = new FakeSource("A", _ => Ok(Items.Make()));
        var svc = Create(src);
        await svc.AggregateAsync(new AggregationQuery(), default);
        var r = await svc.AggregateAsync(new AggregationQuery(), default);
        Assert.Equal(1, src.Calls);
        Assert.Equal(SourceState.Cached, r.Sources[0].State);
    }

    [Fact]
    public async Task Filters_by_category_and_date_range()
    {
        var d = (int day) => new DateTimeOffset(2024, 1, day, 0, 0, 0, TimeSpan.Zero);
        var svc = Create(new FakeSource("A", _ => Ok(
            Items.Make(title: "n1", category: "news", at: d(1)),
            Items.Make(title: "n2", category: "news", at: d(10)),
            Items.Make(title: "r1", category: "repository", at: d(10)))));

        var r = await svc.AggregateAsync(new AggregationQuery { Category = "NEWS", From = d(5), To = d(15) }, default);
        Assert.Equal("n2", Assert.Single(r.Items).Title);
    }

    [Fact]
    public async Task Sorts_by_relevance_and_date_in_both_directions()
    {
        var d = (int day) => new DateTimeOffset(2024, 1, day, 0, 0, 0, TimeSpan.Zero);
        var svc = Create(new FakeSource("A", _ => Ok(
            Items.Make(title: "a", at: d(1), relevance: 30),
            Items.Make(title: "b", at: d(2), relevance: 10),
            Items.Make(title: "c", at: d(3), relevance: 20))));

        async Task<string> Run(SortField f, bool desc) => string.Concat((await svc.AggregateAsync(
            new AggregationQuery { SortBy = f, Descending = desc }, default)).Items.Select(i => i.Title));

        Assert.Equal("cba", await Run(SortField.Date, true));
        Assert.Equal("abc", await Run(SortField.Date, false));
        Assert.Equal("acb", await Run(SortField.Relevance, true));
        Assert.Equal("bca", await Run(SortField.Relevance, false));
    }
}
