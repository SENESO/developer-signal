using DeveloperSignal.Domain;

namespace DeveloperSignal.Tests;

public class EnrichmentTests
{
    private static void SeedReleaseAndBlog(TestApp app, DateTimeOffset now)
    {
        app.Services.Items.InsertItems(new[]
        {
            new RawItem("github", "dotnet/runtime:1",
                "https://github.com/dotnet/runtime/releases/tag/v8.0.11",
                "dotnet/runtime .NET 8.0.11", now.AddHours(-2), "Release notes for the November update"),
            new RawItem("rss", "blog-post-1",
                "https://devblogs.microsoft.com/dotnet/announcing-net-8-0-11/",
                "Announcing .NET 8.0.11", now.AddHours(-1), null)
        }, now);
    }

    [Fact]
    public async Task UnchangedMembership_EnrichmentNotRedone()
    {
        var summarizer = new CountingSummarizer();
        using var app = new TestApp(summarizer: summarizer);
        var now = DateTimeOffset.UtcNow;
        SeedReleaseAndBlog(app, now);

        var first = await app.Services.RunClusterAsync("cluster-enrich-1", "test");
        Assert.NotNull(first);
        Assert.Equal(1, first!.Enriched);
        Assert.Equal(1, summarizer.Calls);

        var story = Assert.Single(app.Services.Stories.AllStories());
        var enrichmentBefore = app.Services.Stories.GetEnrichment(story.Id);
        Assert.NotNull(enrichmentBefore);
        Assert.False(enrichmentBefore!.Uncertain);
        Assert.Contains("8.0.11", enrichmentBefore.Headline);

        var second = await app.Services.RunClusterAsync("cluster-enrich-2", "test");
        Assert.NotNull(second);
        Assert.Equal(0, second!.StoriesTouched);
        Assert.Equal(1, summarizer.Calls);

        var enrichmentAfter = app.Services.Stories.GetEnrichment(story.Id);
        Assert.Equal(enrichmentBefore.EnrichedAt, enrichmentAfter!.EnrichedAt);
        Assert.Equal(enrichmentBefore.MemberHash, enrichmentAfter.MemberHash);
    }

    [Fact]
    public async Task MembershipChange_EnrichmentRedone()
    {
        var summarizer = new CountingSummarizer();
        using var app = new TestApp(summarizer: summarizer);
        var now = DateTimeOffset.UtcNow;
        SeedReleaseAndBlog(app, now);
        await app.Services.RunClusterAsync("cluster-enrich-1", "test");
        Assert.Equal(1, summarizer.Calls);

        app.Services.Items.InsertItems(new[]
        {
            new RawItem("rss", "blog-post-2",
                "https://example.com/windows-net-8-0-11",
                "Announcing .NET 8.0.11 for Windows", now.AddMinutes(-10), null)
        }, now);

        var result = await app.Services.RunClusterAsync("cluster-enrich-2", "test");
        Assert.NotNull(result);
        Assert.Equal(1, result!.Enriched);
        Assert.Equal(2, summarizer.Calls);

        var story = Assert.Single(app.Services.Stories.AllStories());
        Assert.Equal(3, story.Items.Count);
    }

    [Fact]
    public async Task SingleItemStory_IsFlaggedUncertain()
    {
        using var app = new TestApp();
        var now = DateTimeOffset.UtcNow;
        app.Services.Items.InsertItems(new[]
        {
            new RawItem("hn", "777", "https://example.com/lonely", "A lonely story", now.AddHours(-1), null)
        }, now);

        await app.Services.RunClusterAsync("cluster-enrich-1", "test");

        var story = Assert.Single(app.Services.Stories.AllStories());
        var enrichment = app.Services.Stories.GetEnrichment(story.Id);
        Assert.NotNull(enrichment);
        Assert.True(enrichment!.Uncertain);
    }
}
