using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ApiAggregator.Api.Models;
using ApiAggregator.Api.Sources;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ApiAggregator.Tests;

public class ApiEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private HttpClient CreateClient() => factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
    {
        s.RemoveAll<IExternalApiSource>();
        s.AddTransient<IExternalApiSource>(_ => new FakeSource("Fake",
            _ => Task.FromResult<IReadOnlyList<AggregatedItem>>([Items.Make("Fake", "hello")])));
    })).CreateClient();

    private static async Task Login(HttpClient c, string pw = "demo")
    {
        var r = await c.PostAsJsonAsync("/api/auth/token", new { username = "demo", password = pw });
        if (!r.IsSuccessStatusCode) return;
        var token = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    [Theory]
    [InlineData("/api/aggregate")]
    [InlineData("/api/stats")]
    public async Task Protected_endpoints_require_a_token(string url)
    {
        var r = await CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Aggregate_returns_items_with_valid_token()
    {
        var c = CreateClient();
        await Login(c);
        var r = await c.GetAsync("/api/aggregate?query=x");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("hello", await r.Content.ReadAsStringAsync());
    }
}
