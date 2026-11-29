using DeveloperSignal.Domain;
using DeveloperSignal.Workflows;

namespace DeveloperSignal.Tests;

public class ClusteringTests
{
    [Fact]
    public void ReleaseAndBlogPost_ScoreAboveThreshold()
    {
        double confidence = ClusterScoring.Confidence(".NET 8.0.11", "Announcing .NET 8.0.11");
        Assert.True(confidence >= 0.5, $"expected >= 0.5, got {confidence:F3}");
    }

    [Fact]
    public void UnrelatedItemsSharingOneWord_DoNotMerge()
    {
        double confidence = ClusterScoring.Confidence(
            "PostgreSQL 17.1 released", "PostgreSQL performance tips for busy teams");
        Assert.True(confidence < 0.5, $"expected < 0.5, got {confidence:F3}");
    }

    [Fact]
    public void DifferentVersionsOfSameProduct_DoNotMerge()
    {
        double confidence = ClusterScoring.Confidence(".NET 8.0.11", ".NET 8.0.12");
        Assert.True(confidence < 0.5, $"expected < 0.5, got {confidence:F3}");
    }

    [Fact]
    public void AdjacentCanaryReleases_DoNotMerge()
    {
        double confidence = ClusterScoring.Confidence(
            "vercel/next.js v16.5.0-canary.70", "vercel/next.js v16.5.0-canary.72");
        Assert.True(confidence < 0.5, $"expected < 0.5, got {confidence:F3}");
    }

    [Fact]
    public void ClusterActivity_GroupsReleaseWithBlogPost_KeepsUnrelatedSeparate()
    {
        using var app = new TestApp();
        var now = DateTimeOffset.UtcNow;
        var store = app.Services.Items;
        store.InsertItems(new[]
        {
            new RawItem("github", "dotnet/runtime:1",
                "https://github.com/dotnet/runtime/releases/tag/v8.0.11",
                "dotnet/runtime .NET 8.0.11", now.AddHours(-2), "Release notes"),
            new RawItem("rss", "blog-post-1",
                "https://devblogs.microsoft.com/dotnet/announcing-net-8-0-11/",
                "Announcing .NET 8.0.11", now.AddHours(-1), null),
            new RawItem("hn", "555",
                "https://example.com/pg-tips",
                "PostgreSQL performance tips for busy teams", now.AddMinutes(-30), null)
        }, now);

        var cluster = new ClusterActivity(app.Services.Items, app.Services.Stories, 0.5);
        var touched = cluster.Run();

        var stories = app.Services.Stories.AllStories();
        Assert.Equal(2, stories.Count);
        Assert.Equal(2, touched.Count);
        var merged = Assert.Single(stories, s => s.Items.Count == 2);
        Assert.Contains(merged.Items, i => i.Source == "github");
        Assert.Contains(merged.Items, i => i.Source == "rss");
        Assert.Single(stories, s => s.Items.Count == 1);

        // Re-running changes nothing: no unassigned items remain.
        Assert.Empty(cluster.Run());
    }
}
