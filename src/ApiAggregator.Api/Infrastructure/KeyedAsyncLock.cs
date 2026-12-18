namespace ApiAggregator.Api.Infrastructure;

/// <summary>
/// One async lock per key. Callers with the same key run one at a time; different keys don't
/// wait on each other. An entry is removed when its last holder releases it.
/// </summary>
public sealed class KeyedAsyncLock
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public async Task<IDisposable> AcquireAsync(string key, CancellationToken ct)
    {
        Entry entry;
        lock (_entries)
        {
            if (!_entries.TryGetValue(key, out entry!)) _entries[key] = entry = new Entry();
            entry.RefCount++;
        }

        try
        {
            await entry.Semaphore.WaitAsync(ct);
        }
        catch
        {
            Release(key, entry, releaseSemaphore: false);
            throw;
        }
        return new Releaser(this, key, entry);
    }

    /// <summary>Number of keys currently held or waited on (for tests).</summary>
    internal int ActiveKeys { get { lock (_entries) return _entries.Count; } }

    private void Release(string key, Entry entry, bool releaseSemaphore)
    {
        if (releaseSemaphore) entry.Semaphore.Release();
        lock (_entries)
        {
            if (--entry.RefCount == 0) _entries.Remove(key);
        }
    }

    private sealed class Entry
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);
        public int RefCount;
    }

    private sealed class Releaser(KeyedAsyncLock owner, string key, Entry entry) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) owner.Release(key, entry, releaseSemaphore: true);
        }
    }
}
