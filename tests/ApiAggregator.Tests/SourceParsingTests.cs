using System.Net;
using System.Text.Json;
using ApiAggregator.Api.Sources;

namespace ApiAggregator.Tests;

public class SourceParsingTests
{
    private static HttpClient Client(Func<HttpRequestMessage, string> body) =>
        new(new StubHandler(r => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body(r)) }));

    [Fact]
    public async Task OpenMeteo_geocodes_then_reads_current_weather()
    {
        var src = new OpenMeteoSource(Client(r => r.RequestUri!.Host.StartsWith("geocoding")
            ? """{"results":[{"name":"Athens","latitude":37.98,"longitude":23.72}]}"""
            : """{"current_weather":{"temperature":18.5,"windspeed":7,"time":"2024-05-01T12:00"}}"""));
        var item = Assert.Single(await src.FetchAsync("Athens", default));
        Assert.Equal("weather", item.Category);
        Assert.Contains("Athens", item.Title);
        Assert.Contains("18.5", item.Title);
    }

    [Fact]
    public void GitHub_maps_repositories_with_stars_as_relevance()
    {
        using var doc = JsonDocument.Parse("""
            {"items":[{"full_name":"a/b","description":"d","html_url":"http://g/a/b","stargazers_count":42,"updated_at":"2024-02-03T04:05:06Z"}]}
            """);
        var item = Assert.Single(GitHubSource.Parse(doc.RootElement));
        Assert.Equal(("a/b", "repository", 42), (item.Title, item.Category, (int)item.Relevance));
        Assert.Equal(new DateTimeOffset(2024, 2, 3, 4, 5, 6, TimeSpan.Zero), item.PublishedAt);
    }

    [Fact]
    public void HackerNews_maps_stories_and_skips_untitled_hits()
    {
        using var doc = JsonDocument.Parse("""
            {"hits":[{"title":"Hello","url":"http://x","points":10,"created_at_i":1700000000},{"title":null}]}
            """);
        var item = Assert.Single(HackerNewsSource.Parse(doc.RootElement));
        Assert.Equal(("Hello", "news", 10), (item.Title, item.Category, (int)item.Relevance));
    }
}
