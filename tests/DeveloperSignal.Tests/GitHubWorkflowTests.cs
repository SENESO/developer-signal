namespace DeveloperSignal.Tests;

public class GitHubWorkflowTests
{
    private const string ReleasesUrl = "https://api.github.com/repos/dotnet/runtime/releases?per_page=10";

    private static string ReleaseJson(long id, string tag, bool prerelease, DateTimeOffset published) =>
        $"{{\"id\":{id},\"tag_name\":\"{tag}\",\"name\":\"{tag}\"," +
        $"\"html_url\":\"https://github.com/dotnet/runtime/releases/tag/{tag}\"," +
        $"\"published_at\":\"{published.UtcDateTime:yyyy-MM-ddTHH:mm:ss}Z\"," +
        $"\"prerelease\":{(prerelease ? "true" : "false")},\"draft\":false," +
        $"\"body\":\"Release notes for {tag}\"}}";

    private static void MapMixedReleases(FakeFetcher fetcher)
    {
        var now = DateTimeOffset.UtcNow;
        string payload = "[" + string.Join(",", new[]
        {
            ReleaseJson(1, "v10.0.0", false, now.AddHours(-1)),
            ReleaseJson(2, "v10.0.1-preview.1", true, now.AddHours(-2)),
            ReleaseJson(3, "v10.0.1-preview.2", true, now.AddHours(-3)),
            ReleaseJson(4, "v9.0.10", false, now.AddHours(-4))
        }) + "]";
        fetcher.Map(ReleasesUrl, payload);
    }

    [Fact]
    public async Task SkipPrereleasesOn_StoresOnlyStableReleases()
    {
        using var app = new TestApp();
        MapMixedReleases(app.Fetcher);

        var result = await app.Services.RunCollectorAsync("github", "collect-github-stable-1", "w1");

        Assert.NotNull(result);
        Assert.Equal(2, result!.Fetched);
        Assert.Equal(2, result.Inserted);
        Assert.Equal(2, app.Services.Items.Count());
        var titles = app.Services.Items.Recent(10).Select(i => i.Title).ToList();
        Assert.Contains(titles, t => t.Contains("v10.0.0"));
        Assert.Contains(titles, t => t.Contains("v9.0.10"));
        Assert.DoesNotContain(titles, t => t.Contains("preview"));
    }

    [Fact]
    public async Task SkipPrereleasesOff_StoresPrereleasesToo()
    {
        var config = TestConfig.Default with { GitHubSkipPrereleases = false };
        using var app = new TestApp(config);
        MapMixedReleases(app.Fetcher);

        var result = await app.Services.RunCollectorAsync("github", "collect-github-all-1", "w1");

        Assert.NotNull(result);
        Assert.Equal(4, result!.Fetched);
        Assert.Equal(4, result.Inserted);
        Assert.Equal(4, app.Services.Items.Count());
    }
}
