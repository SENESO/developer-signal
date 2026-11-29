using System.Text.Json;

namespace DeveloperSignal.Config;

public sealed record AppConfig
{
    public List<string> GitHubRepos { get; init; } = new() { "dotnet/runtime", "vercel/next.js" };

    public bool GitHubSkipPrereleases { get; init; } = true;

    public List<string> RssFeeds { get; init; } = new()
    {
        "https://devblogs.microsoft.com/dotnet/feed/",
        "https://github.blog/feed/",
        "https://martinfowler.com/feed.atom",
        "https://blog.cloudflare.com/rss/"
    };

    public int HnMaxItems { get; init; } = 30;

    public Dictionary<string, int> ConcurrencyLimits { get; init; } = new()
    {
        ["hn"] = 4,
        ["github"] = 4,
        ["rss"] = 2
    };

    public int DefaultConcurrency { get; init; } = 4;
    public double ClusterThreshold { get; init; } = 0.5;
    public int RetryMaxAttempts { get; init; } = 4;
    public int RetryInitialDelayMs { get; init; } = 500;
    public int DigestWindowHours { get; init; } = 48;
    public string DigestTime { get; init; } = "07:00";
    public List<string> DigestTopics { get; init; } = new() { ".NET", "distributed systems", "PostgreSQL" };

    public static AppConfig Load(string? path)
    {
        path ??= FindSettingsFile();
        if (path is null || !File.Exists(path))
            return new AppConfig();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
    }

    private static string? FindSettingsFile()
    {
        string inAppDir = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(inAppDir))
            return inAppDir;
        string inCwd = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
        return File.Exists(inCwd) ? inCwd : null;
    }
}
