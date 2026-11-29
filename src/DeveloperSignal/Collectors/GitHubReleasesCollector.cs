using System.Text.Json;
using DeveloperSignal.Domain;
using DeveloperSignal.Fetching;

namespace DeveloperSignal.Collectors;

public sealed class GitHubReleasesCollector(IFetcher fetcher, ApiGate gate, bool skipPrereleases)
{
    public const string Source = "github";

    public async Task<List<RawItem>> GetReleasesAsync(string repo, CancellationToken ct = default)
    {
        string json;
        using (await gate.AcquireAsync(Source, ct))
            json = await fetcher.GetStringAsync($"https://api.github.com/repos/{repo}/releases?per_page=10", ct);

        using var doc = JsonDocument.Parse(json);
        var items = new List<RawItem>();
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (skipPrereleases
                && release.TryGetProperty("prerelease", out var pre)
                && pre.ValueKind == JsonValueKind.True)
                continue;
            long id = release.GetProperty("id").GetInt64();
            string tag = release.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string name = release.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "" : "";
            string title = name.Length > 0 ? name : tag;
            if (title.Length == 0)
                continue;
            string url = release.GetProperty("html_url").GetString() ?? "";
            string dateText = release.TryGetProperty("published_at", out var pub) && pub.ValueKind == JsonValueKind.String
                ? pub.GetString()!
                : release.GetProperty("created_at").GetString()!;
            var published = DateTimeOffset.Parse(dateText);
            string? body = release.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String
                ? Truncate(bodyEl.GetString(), 600)
                : null;

            items.Add(new RawItem(
                Source,
                $"{repo}:{id}",
                url,
                $"{repo} {title}",
                published,
                body));
        }
        return items;
    }

    private static string? Truncate(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        text = text.Trim();
        return text.Length <= max ? text : text[..max];
    }
}
