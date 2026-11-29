using System.Collections.Concurrent;

namespace DeveloperSignal.Fetching;

// One semaphore per external API, shared by every collector and fan-out
// branch, so concurrent calls to an API never exceed its configured limit.
public sealed class ApiGate
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, int> _limits;
    private readonly int _defaultLimit;

    public ApiGate(IReadOnlyDictionary<string, int> limits, int defaultLimit = 4)
    {
        _limits = limits;
        _defaultLimit = defaultLimit;
    }

    public int LimitFor(string source) =>
        _limits.TryGetValue(source, out var limit) ? limit : _defaultLimit;

    public async Task<IDisposable> AcquireAsync(string source, CancellationToken ct = default)
    {
        var semaphore = _gates.GetOrAdd(source,
            s => new SemaphoreSlim(LimitFor(s), LimitFor(s)));
        await semaphore.WaitAsync(ct);
        return new Releaser(semaphore);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                semaphore.Release();
        }
    }
}
