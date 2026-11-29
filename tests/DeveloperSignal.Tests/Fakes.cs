using DeveloperSignal.Config;
using DeveloperSignal.Domain;
using DeveloperSignal.Enrichment;
using DeveloperSignal.Fetching;

namespace DeveloperSignal.Tests;

public sealed class FakeFetcher : IFetcher
{
    private readonly Dictionary<string, Func<int, string>> _routes = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _attempts = new();
    private int _inFlight;

    public TimeSpan Delay { get; set; } = TimeSpan.Zero;
    public int MaxInFlight;

    public void Map(string url, string body) => _routes[url] = _ => body;

    public void Map(string url, Func<int, string> handler) => _routes[url] = handler;

    public int Attempts(string url) => _attempts.TryGetValue(url, out var n) ? n : 0;

    public async Task<string> GetStringAsync(string url, CancellationToken ct = default)
    {
        int attempt = _attempts.AddOrUpdate(url, 1, (_, n) => n + 1);
        int current = Interlocked.Increment(ref _inFlight);
        int observed;
        while ((observed = MaxInFlight) < current)
            Interlocked.CompareExchange(ref MaxInFlight, current, observed);
        try
        {
            if (Delay > TimeSpan.Zero)
                await Task.Delay(Delay, ct);
            if (!_routes.TryGetValue(url, out var handler))
                throw new PermanentFetchException($"no fake route for {url}");
            return handler(attempt);
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }
}

public sealed class CountingSummarizer : IStorySummarizer
{
    private readonly LocalStorySummarizer _inner = new();
    public int Calls;

    public StoryEnrichment Summarize(Story story, double clusterConfidence, DateTimeOffset now)
    {
        Interlocked.Increment(ref Calls);
        return _inner.Summarize(story, clusterConfidence, now);
    }
}

public static class TestConfig
{
    public static AppConfig Default => new()
    {
        GitHubRepos = new List<string> { "dotnet/runtime" },
        RssFeeds = new List<string>
        {
            "https://good.example/feed.xml",
            "https://bad.example/missing.xml",
            "https://bad.example/malformed.xml"
        },
        HnMaxItems = 30,
        RetryMaxAttempts = 4,
        RetryInitialDelayMs = 20,
        ClusterThreshold = 0.5,
        ConcurrencyLimits = new Dictionary<string, int> { ["hn"] = 3, ["github"] = 2, ["rss"] = 2 },
        DefaultConcurrency = 3
    };
}

public sealed class TestApp : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "devsignal-tests", Guid.NewGuid().ToString("N")[..8]);
    public FakeFetcher Fetcher { get; } = new();
    public AppServices Services { get; }

    public TestApp(AppConfig? config = null, IStorySummarizer? summarizer = null)
    {
        Services = AppServices.Create(Dir, config ?? TestConfig.Default, Fetcher, summarizer);
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, recursive: true); }
        catch { /* temp cleanup only */ }
    }
}
