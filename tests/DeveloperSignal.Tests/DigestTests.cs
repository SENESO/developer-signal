using DeveloperSignal.Domain;
using DeveloperSignal.Workflows;

namespace DeveloperSignal.Tests;

public class DigestTests
{
    private static RawItem Item(string source, string externalId, string title, DateTimeOffset published) =>
        new(source, externalId, $"https://example.com/{source}-{externalId}", title, published, null);

    [Fact]
    public async Task Digest_FavoursFollowedTopics_AndExcludesOldStories()
    {
        using var app = new TestApp();
        var now = DateTimeOffset.UtcNow;
        app.Services.Items.InsertItems(new[]
        {
            Item("hn", "a1", ".NET performance in distributed systems", now.AddHours(-2)),
            Item("rss", "b1", "PostgreSQL partitioning guide", now.AddHours(-5)),
            Item("hn", "c1", "Rust borrow checker tips", now.AddHours(-3)),
            Item("github", "d1", "dotnet/runtime .NET 9.0.1", now.AddHours(-100))
        }, now);
        await app.Services.RunClusterAsync("cluster-digest-1", "test");

        var digest = new DigestActivity(app.Services.Stories);
        var entries = digest.Build(new[] { ".NET", "distributed systems", "PostgreSQL" }, 48, now);

        Assert.Equal(3, entries.Count);
        Assert.Contains(entries, e => e.Headline.Contains("performance"));
        Assert.DoesNotContain(entries, e => e.Headline.Contains("9.0.1"));
        var matching = entries.Where(e => e.Relevance > 0).ToList();
        var nonMatching = entries.Where(e => e.Relevance == 0).ToList();
        Assert.Equal(2, matching.Count);
        Assert.Single(nonMatching);
        Assert.True(entries.IndexOf(matching[0]) < entries.IndexOf(nonMatching[0]),
            "matching stories must rank above the non-matching one");
        Assert.All(entries, e => Assert.InRange(e.Score, 0, 1));
    }

    [Fact]
    public async Task Digest_ReturnsAtMostTen()
    {
        using var app = new TestApp();
        var now = DateTimeOffset.UtcNow;
        string[] titles =
        {
            "alpha bravo charlie", "delta echo foxtrot", "golf hotel india",
            "juliett kilo lima", "mike november oscar", "papa quebec romeo",
            "sierra tango uniform", "victor whiskey xray", "yankee zulu apple",
            "banana cherry dragon", "eagle falcon gorilla", "harbor island jungle"
        };
        var items = titles
            .Select((title, i) => Item("hn", $"s{i + 1}", title, now.AddHours(-(i + 1))))
            .ToArray();
        app.Services.Items.InsertItems(items, now);
        await app.Services.RunClusterAsync("cluster-digest-1", "test");

        var digest = new DigestActivity(app.Services.Stories);
        var entries = digest.Build(new[] { "zebra" }, 48, now);

        Assert.Equal(10, entries.Count);
    }
}
