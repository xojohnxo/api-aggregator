using ApiAggregator.Api.Models;
using ApiAggregator.Api.Sources;

namespace ApiAggregator.Tests;

public sealed class FakeSource(string name, Func<string, Task<IReadOnlyList<AggregatedItem>>> fetch,
    string category = "news") : IExternalApiSource
{
    public int Calls;
    public string Name => name;
    public string Category => category;
    public Task<IReadOnlyList<AggregatedItem>> FetchAsync(string query, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        return fetch(query);
    }
}

public sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        await Task.Yield();
        return respond(r);
    }
}

public static class Items
{
    public static AggregatedItem Make(string source = "S", string title = "t", string category = "news",
        DateTimeOffset? at = null, double relevance = 1) =>
        new(source, title, null, null, category, at ?? DateTimeOffset.Parse("2024-01-01T00:00:00Z"), relevance);
}
