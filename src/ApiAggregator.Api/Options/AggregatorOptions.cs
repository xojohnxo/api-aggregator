namespace ApiAggregator.Api.Options;

public sealed class CacheOptions
{
    /// <summary>How long a fresh result is served from cache.</summary>
    public int FreshSeconds { get; set; } = 60;
    /// <summary>How long the last good result is kept as a fallback if the API fails.</summary>
    public int StaleMinutes { get; set; } = 30;
}

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "ApiAggregator";
    public string Audience { get; set; } = "ApiAggregator.Clients";
    /// <summary>HMAC key, at least 32 characters. Override via env var Jwt__Key in real deployments.</summary>
    public string Key { get; set; } = "";
    public int ExpiryMinutes { get; set; } = 60;
    public string DemoUsername { get; set; } = "demo";
    public string DemoPassword { get; set; } = "demo";
}

/// <summary>Performance bucket thresholds for /api/stats (section "Stats").</summary>
public sealed class StatsOptions
{
    /// <summary>Responses faster than this are "fast".</summary>
    public double FastBelowMs { get; set; } = 100;
    /// <summary>Responses slower than this are "slow"; everything in between is "average".</summary>
    public double SlowAboveMs { get; set; } = 200;
}
