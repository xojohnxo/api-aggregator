using ApiAggregator.Api.Options;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Api.Stats;

public sealed record BucketStats(int Count, double AverageMs);

public sealed record ApiStatsSnapshot(
    string Api,
    long TotalRequests,
    double AverageResponseMs,
    IReadOnlyDictionary<string, BucketStats> Buckets);

public readonly record struct Sample(DateTimeOffset At, double Ms);

/// <summary>
/// Thread-safe in-memory request statistics. Each API has its own entry guarded by a lock,
/// so recording for different APIs never contends and a snapshot is always consistent.
/// Bucket thresholds come from <see cref="StatsOptions"/> (config section "Stats").
/// </summary>
public sealed class ApiStatsStore
{
    private static readonly string[] BucketNames = ["fast", "average", "slow"];
    private readonly TimeProvider clock;

    public ApiStatsStore(TimeProvider clock, IOptions<StatsOptions>? options = null)
    {
        this.clock = clock;
        var o = options?.Value ?? new StatsOptions();
        if (o.FastBelowMs <= 0 || o.SlowAboveMs < o.FastBelowMs)
            throw new ArgumentException(
                $"Invalid Stats thresholds: need 0 < FastBelowMs <= SlowAboveMs (got {o.FastBelowMs} / {o.SlowAboveMs}).");
        FastBelowMs = o.FastBelowMs;
        SlowAboveMs = o.SlowAboveMs;
    }

    public double FastBelowMs { get; }
    public double SlowAboveMs { get; }

    private readonly Dictionary<string, Entry> _entries = new();
    private readonly object _dictLock = new();

    public void Record(string api, TimeSpan elapsed)
    {
        var ms = elapsed.TotalMilliseconds;
        var entry = GetEntry(api);
        lock (entry)
        {
            entry.Total++;
            entry.TotalMs += ms;
            var b = BucketIndex(ms);
            entry.BucketCount[b]++;
            entry.BucketMs[b] += ms;
            entry.Samples.Enqueue(new Sample(clock.GetUtcNow(), ms));
            // keep memory bounded: only the most recent samples are needed for anomaly detection
            while (entry.Samples.Count > 5000) entry.Samples.Dequeue();
        }
    }

    public IReadOnlyList<ApiStatsSnapshot> GetSnapshots()
    {
        KeyValuePair<string, Entry>[] all;
        lock (_dictLock) all = _entries.ToArray();

        return all.OrderBy(k => k.Key).Select(kv =>
        {
            lock (kv.Value)
            {
                var e = kv.Value;
                var buckets = BucketNames.Select((n, i) => (n, i)).ToDictionary(
                    x => x.n,
                    x => new BucketStats(e.BucketCount[x.i],
                        e.BucketCount[x.i] == 0 ? 0 : Math.Round(e.BucketMs[x.i] / e.BucketCount[x.i], 2)));
                return new ApiStatsSnapshot(kv.Key, e.Total,
                    e.Total == 0 ? 0 : Math.Round(e.TotalMs / e.Total, 2), buckets);
            }
        }).ToList();
    }

    /// <summary>Returns overall average and the average over the window, or null when no data.</summary>
    public (double Overall, double Recent, int RecentCount)? GetAverages(string api, TimeSpan window)
    {
        Entry? entry;
        lock (_dictLock) _entries.TryGetValue(api, out entry);
        if (entry is null) return null;

        var cutoff = clock.GetUtcNow() - window;
        lock (entry)
        {
            if (entry.Total == 0) return null;
            var recent = entry.Samples.Where(s => s.At >= cutoff).ToList();
            return (entry.TotalMs / entry.Total,
                recent.Count == 0 ? 0 : recent.Average(s => s.Ms), recent.Count);
        }
    }

    public IReadOnlyList<string> Apis()
    {
        lock (_dictLock) return _entries.Keys.ToList();
    }

    private int BucketIndex(double ms) => ms < FastBelowMs ? 0 : ms <= SlowAboveMs ? 1 : 2;

    private Entry GetEntry(string api)
    {
        lock (_dictLock)
        {
            if (!_entries.TryGetValue(api, out var e)) _entries[api] = e = new Entry();
            return e;
        }
    }

    private sealed class Entry
    {
        public long Total;
        public double TotalMs;
        public readonly int[] BucketCount = new int[3];
        public readonly double[] BucketMs = new double[3];
        public readonly Queue<Sample> Samples = new();
    }
}
