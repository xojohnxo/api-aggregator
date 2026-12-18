namespace ApiAggregator.Api.Stats;

/// <summary>
/// Background service that periodically compares each API's average response time over the
/// last 5 minutes with its overall average and logs a warning when it is >50% higher.
/// </summary>
public sealed class PerformanceAnomalyService(
    ApiStatsStore store,
    ILogger<PerformanceAnomalyService> logger,
    IConfiguration config) : BackgroundService
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    public const double Threshold = 1.5;
    public const int MinSamples = 3;

    // Defaults above can be overridden in config ("Anomaly" section), e.g. to demo a warning.
    private readonly TimeSpan window = TimeSpan.FromSeconds(config.GetValue("Anomaly:WindowSeconds", Window.TotalSeconds));
    private readonly double threshold = config.GetValue("Anomaly:Threshold", Threshold);
    private readonly int minSamples = config.GetValue("Anomaly:MinSamples", MinSamples);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(config.GetValue("Anomaly:IntervalSeconds", 60));
        using var timer = new PeriodicTimer(interval);
        while (await WaitAsync(timer, stoppingToken))
            Analyze();
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>Runs one analysis pass; returns the APIs flagged as anomalous.</summary>
    public IReadOnlyList<string> Analyze()
    {
        var flagged = new List<string>();
        foreach (var api in store.Apis())
        {
            if (store.GetAverages(api, window) is not { } a || a.RecentCount < minSamples) continue;
            if (a.Recent > a.Overall * threshold)
            {
                flagged.Add(api);
                logger.LogWarning(
                    "Performance anomaly for {Api}: last {WindowSeconds:0} s average {Recent:0.0} ms is {Percent:0}% above overall average {Overall:0.0} ms",
                    api, window.TotalSeconds, a.Recent, (a.Recent / a.Overall - 1) * 100, a.Overall);
            }
        }
        return flagged;
    }
}
