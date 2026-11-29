using DeveloperSignal.Fetching;

namespace DeveloperSignal.Tests;

public class RssWorkflowTests
{
    private const string GoodFeed = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0"><channel><title>Good Blog</title>
        <item><title>First Post</title><link>https://good.example/first</link><guid>post-1</guid><pubDate>Wed, 26 Nov 2026 10:00:00 GMT</pubDate><description>About the first post</description></item>
        <item><title>Second Post</title><link>https://good.example/second</link><guid>post-2</guid><pubDate>Wed, 26 Nov 2026 11:00:00 GMT</pubDate></item>
        </channel></rss>
        """;

    [Fact]
    public async Task BadFeeds_AreSkipped_GoodFeedStillLands()
    {
        using var app = new TestApp();
        app.Fetcher.Map("https://good.example/feed.xml", GoodFeed);
        app.Fetcher.Map("https://bad.example/missing.xml",
            _ => throw new PermanentFetchException("HTTP 404 fetching https://bad.example/missing.xml"));
        app.Fetcher.Map("https://bad.example/malformed.xml", "<not-xml-at-all");

        var result = await app.Services.RunCollectorAsync("rss", "collect-rss-test-1", "w1");

        Assert.NotNull(result);
        Assert.Equal(2, result!.Inserted);
        Assert.Equal(2, app.Services.Items.Count());
        Assert.NotNull(result.Feeds);
        Assert.Equal(3, result.Feeds!.Count);
        Assert.Contains(result.Feeds, f => f.FeedUrl.Contains("good.example") && f.Error is null && f.Items.Count == 2);
        Assert.Contains(result.Feeds, f => f.FeedUrl.Contains("missing.xml") && f.Error is not null);
        Assert.Contains(result.Feeds, f => f.FeedUrl.Contains("malformed.xml") && f.Error is not null);

        var run = app.Services.Runs.GetRun("collect-rss-test-1");
        Assert.NotNull(run);
        Assert.Equal("Completed", run!.Status);
    }
}
