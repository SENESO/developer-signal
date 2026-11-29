using DeveloperSignal.Fetching;
using DurableExecution.History;
using DurableExecution.Sqlite;

namespace DeveloperSignal.Tests;

public class HackerNewsWorkflowTests
{
    private const string TopUrl = "https://hacker-news.firebaseio.com/v0/topstories.json";

    private static string ItemUrl(long id) => $"https://hacker-news.firebaseio.com/v0/item/{id}.json";

    private static string ItemJson(long id, string title, string url, DateTimeOffset published) =>
        $"{{\"id\":{id},\"type\":\"story\",\"title\":\"{title}\",\"url\":\"{url}\",\"time\":{published.ToUnixTimeSeconds()}}}";

    private static void MapThreeStories(FakeFetcher fetcher)
    {
        var now = DateTimeOffset.UtcNow;
        fetcher.Map(TopUrl, "[101,102,103]");
        fetcher.Map(ItemUrl(101), ItemJson(101, "First story", "https://example.com/first", now.AddHours(-1)));
        fetcher.Map(ItemUrl(102), ItemJson(102, "Second story", "https://example.com/second", now.AddHours(-2)));
        fetcher.Map(ItemUrl(103), ItemJson(103, "Third story", "https://example.com/third", now.AddHours(-3)));
    }

    [Fact]
    public async Task RunTwice_NoDuplicates()
    {
        using var app = new TestApp();
        MapThreeStories(app.Fetcher);

        var first = await app.Services.RunCollectorAsync("hn", "collect-hn-test-1", "w1");
        int afterFirst = app.Services.Items.Count();
        var second = await app.Services.RunCollectorAsync("hn", "collect-hn-test-2", "w2");
        int afterSecond = app.Services.Items.Count();

        Assert.NotNull(first);
        Assert.Equal(3, first!.Inserted);
        Assert.Equal(3, afterFirst);
        Assert.NotNull(second);
        Assert.Equal(0, second!.Inserted);
        Assert.Equal(3, second.Duplicates);
        Assert.Equal(afterFirst, afterSecond);
    }

    [Fact]
    public async Task Transient500_RetriedWithBackoff_ThenSucceeds()
    {
        using var app = new TestApp();
        var now = DateTimeOffset.UtcNow;
        app.Fetcher.Map(TopUrl, attempt =>
            attempt < 3
                ? throw new TransientFetchException("HTTP 500")
                : "[101]");
        app.Fetcher.Map(ItemUrl(101), ItemJson(101, "Recovered story", "https://example.com/recovered", now.AddHours(-1)));

        var result = await app.Services.RunCollectorAsync("hn", "collect-hn-retry-1", "w1");

        Assert.NotNull(result);
        Assert.Equal(1, result!.Inserted);
        Assert.Equal(3, app.Fetcher.Attempts(TopUrl));

        string stateDir = Path.Combine(app.Dir, "history", "collect-hn-retry-1");
        using var store = new SqliteHistoryStore(stateDir);
        var load = store.Load();
        int failedAttempts = load.Events.Count(e => e.Type == HistoryEventTypes.ActivityAttemptFailed);
        Assert.Equal(2, failedAttempts);
    }

    [Fact]
    public async Task FanOut_NeverExceedsGateLimit()
    {
        using var app = new TestApp();
        app.Fetcher.Delay = TimeSpan.FromMilliseconds(50);
        var now = DateTimeOffset.UtcNow;
        var ids = Enumerable.Range(200, 12).ToList();
        app.Fetcher.Map(TopUrl, "[" + string.Join(",", ids) + "]");
        foreach (long id in ids)
            app.Fetcher.Map(ItemUrl(id), ItemJson(id, $"Story {id}", $"https://example.com/{id}", now.AddHours(-1)));

        var result = await app.Services.RunCollectorAsync("hn", "collect-hn-gate-1", "w1");

        Assert.NotNull(result);
        Assert.Equal(12, result!.Inserted);
        Assert.True(app.Fetcher.MaxInFlight <= 3,
            $"gate limit 3 exceeded: max in-flight was {app.Fetcher.MaxInFlight}");
        Assert.True(app.Fetcher.MaxInFlight >= 2,
            $"expected real concurrency, max in-flight was {app.Fetcher.MaxInFlight}");
    }
}
