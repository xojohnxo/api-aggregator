# API Aggregator

A solution to the .NET "API Aggregation" assignment: an ASP.NET Core 8 Web API that calls three
public APIs at the same time, merges the results into one list and returns it from a single endpoint that you can
filter and sort. It also has a request statistics endpoint, and both optional parts are implemented (JWT authentication and a
background service that logs performance anomalies).

The three APIs need no key or sign-up, so it runs straight away:

- Open-Meteo: current weather for the city given in `query` (category `weather`)
- GitHub search: repositories matching `query` (category `repository`, relevance = stars)
- Hacker News (Algolia): stories matching `query` (category `news`, relevance = points)

## Running it

You need the .NET 8 SDK.

```bash
dotnet test
dotnet run --project src/ApiAggregator.Api
```

The tests (15) don't touch the network. The API listens on http://localhost:5201 (from `launchSettings.json`). If that port is busy, add `--urls http://localhost:<port>`.
Swagger is at http://localhost:5201/swagger. To use it there, call `POST /api/auth/token`, copy the `accessToken`,
and paste it into the Authorize dialog.

## Trying it with curl

The demo user is `demo` / `demo` (set in `appsettings.json`).

```bash
TOKEN=$(curl -s -X POST http://localhost:5201/api/auth/token \
  -H 'Content-Type: application/json' -d '{"username":"demo","password":"demo"}' \
  | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')

# everything for "athens": weather in Athens, GitHub repos and HN stories
curl -s "http://localhost:5201/api/aggregate?query=athens" -H "Authorization: Bearer $TOKEN"

# only news, highest points first, at most 5
curl -s "http://localhost:5201/api/aggregate?query=dotnet&category=news&sortBy=relevance&order=desc&limit=5" \
  -H "Authorization: Bearer $TOKEN"

# request statistics per API
curl -s http://localhost:5201/api/stats -H "Authorization: Bearer $TOKEN"
```

Without a token both endpoints return 401.

## Endpoints

`POST /api/auth/token` takes `{"username","password"}` and returns `{"accessToken","expiresInMinutes"}`, or 401.

`GET /api/aggregate` accepts these query parameters, all optional:

| Parameter | Default | Notes |
|---|---|---|
| `query` | `athens` | search term, and the city name for the weather source |
| `category` | all | `weather`, `news` or `repository` |
| `from`, `to` | none | ISO-8601 dates, applied to `publishedAt` |
| `sources` | all | comma separated, e.g. `GitHub,HackerNews` |
| `sortBy` | `date` | `date` or `relevance` |
| `order` | `desc` | `asc` or `desc` |
| `limit` | 50 | clamped to 1-500 |

A missing or empty `query` uses the default. A wrong `order` or `from` after `to` gives a 400 with an `error`
message, and an unknown `sortBy` gives the standard 400 validation response. The response has
the merged `items` and a `sources` list that says what happened with each API:

```json
{
  "items": [
    { "source": "GitHub", "title": "gomods/athens", "description": "A Go module datastore and proxy",
      "url": "https://github.com/gomods/athens", "category": "repository",
      "publishedAt": "2026-12-15T20:48:51+00:00", "relevance": 4840 }
  ],
  "sources": [
    { "source": "OpenMeteo", "state": "Ok", "itemCount": 1, "error": null },
    { "source": "GitHub", "state": "Cached", "itemCount": 10, "error": null },
    { "source": "HackerNews", "state": "Fallback", "itemCount": 10, "error": "Response status code does not indicate success: 503" }
  ]
}
```

`state` is `Ok` (called the API now), `Cached` (served from cache), `Fallback` (the API failed, so the last good
result is returned) or `Failed` (the API failed and there was nothing to fall back to).

`GET /api/stats` returns, for each API, the total number of requests, the average response time, and the count and
average for the fast / average / slow buckets.

## Where each requirement is

Paths are under `src/ApiAggregator.Api/`.

| Requirement | Where |
|---|---|
| ASP.NET Core aggregation service | `Program.cs`, `Controllers/` |
| Easy to add new APIs | `Sources/IExternalApiSource.cs` plus one `AddSource<T>()` line in `Program.cs` |
| Three APIs called in parallel | `Sources/*Source.cs`, `Task.WhenAll` in `Services/AggregationService.cs` |
| Aggregated endpoint with filtering and sorting | `Controllers/AggregateController.cs`, `Filter` / `Sort` in `AggregationService` |
| Error handling and fallback | retries, circuit breaker and timeouts via `AddStandardResilienceHandler()` in `Program.cs`; per-source try/catch and stale-cache fallback in `AggregationService.FetchWithFallbackAsync` |
| Caching | `IMemoryCache` in `AggregationService`, with `Infrastructure/KeyedAsyncLock.cs` |
| Statistics endpoint | `Stats/StatsHandler.cs`, `Stats/ApiStatsStore.cs`, `Controllers/StatsController.cs` |
| Unit tests | `tests/ApiAggregator.Tests` |
| Optional: JWT authentication | `Program.cs`, `Auth/TokenService.cs`, `Controllers/AuthController.cs` |
| Optional: anomaly logging | `Stats/PerformanceAnomalyService.cs` |

## Design notes

Every source implements `IExternalApiSource` (a name, a category and `FetchAsync`) and maps its own response into a
shared `AggregatedItem`. Caching, fallback, retries, statistics and filtering live outside the sources, so a new API
is one class and one registration line.

Results are cached per source and query rather than per whole request, so changing filters or sort order reuses data that is
already cached. Each result is kept twice: a fresh copy for 60 seconds and a stale copy for 30 minutes that is only
used as a fallback when the API fails. When several requests arrive for the same uncached key, a per-key lock makes
sure the API is called only once and the others read the result. Sources whose category doesn't match the
`category` filter are skipped and not called at all.

The endpoint always returns 200 with the per-source status instead of failing the whole request when one API is
down. Partial data is more useful, but it means a client that needs complete results has to check `sources`.

Statistics are collected in one place, `Stats/StatsHandler.cs`. Every call to an external API passes through this
handler, which times it and counts it. The sources contain no statistics code.

- Each outgoing HTTP call counts once. A retry is a new call, so it counts again.
- Open-Meteo makes two calls per search (city lookup, then forecast), so it counts twice.
- Fast means under 100 ms and slow means over 200 ms. Both can be changed with `Stats:FastBelowMs` and
  `Stats:SlowAboveMs`.
- Real internet calls usually take more than 200 ms, so most of them land in `slow`.
- Each API has its own lock, so updates to one API never wait for another.

The anomaly service runs every 60 seconds and logs a warning when an API's average over the last 5 minutes is more
than 50% above its overall average. It needs at least 3 recent requests so a single slow call doesn't trigger it.
Anomaly warnings appear in the console as `warn: ...PerformanceAnomalyService`, and each search is logged as one
`info` line with its parameters, item count, time and source states. A fresh run never shows a warning in its first
5 minutes, because the recent and overall averages are then the same. The rule can be tuned under `Anomaly`
(`IntervalSeconds`, `WindowSeconds`, `Threshold`, `MinSamples`). To see a warning right away, run
`Anomaly__IntervalSeconds=5 Anomaly__Threshold=0 dotnet run --project src/ApiAggregator.Api` and make a few searches.

Other settings (cache times, JWT key and lifetime, an optional GitHub token) are in `appsettings.json` and can be
overridden with environment variables such as `Jwt__Key`.

## Tests

`dotnet test` runs 15 xUnit tests with fake sources and stubbed HTTP handlers, so they are fast and don't need the
network. They cover the parallel fetch and merge, a failing source, the stale fallback, caching, filtering and
sorting, the stats buckets and thread safety, the anomaly rule, 401/200 on the endpoints, and parsing one sample
response per API. They focus on the main behaviour rather than every edge case.

## Known limitations

- Cache and statistics are in memory, so they reset on restart and aren't shared between instances. Redis and a
  proper metrics store would be the next step.
- Authentication is a demo: one user from configuration and a symmetric key stored in `appsettings.json`.
- Each source returns at most 10 items per query and there is no paging.
- Relevance isn't normalized across sources (GitHub stars vs HN points), so sorting mixed results by relevance
  favours popular repositories.
- Without a token GitHub allows 10 searches per minute. Caching keeps normal use under that.
- There is no rate limiting or health check on the service itself.
