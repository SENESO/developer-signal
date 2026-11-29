using System.Text.Json;
using System.Text.RegularExpressions;
using DeveloperSignal.Domain;
using DeveloperSignal.Fetching;

namespace DeveloperSignal.Collectors;

public sealed partial class HackerNewsCollector(IFetcher fetcher, ApiGate gate, int maxItems)
{
    public const string Source = "hn";
    private const string BaseUrl = "https://hacker-news.firebaseio.com/v0";

    public async Task<IReadOnlyList<long>> GetTopIdsAsync(CancellationToken ct = default)
    {
        string json;
        using (await gate.AcquireAsync(Source, ct))
            json = await fetcher.GetStringAsync($"{BaseUrl}/topstories.json", ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateArray().Take(maxItems).Select(e => e.GetInt64()).ToList();
    }

    public async Task<ItemFetchResult> GetItemAsync(long id, CancellationToken ct = default)
    {
        string json;
        using (await gate.AcquireAsync(Source, ct))
            json = await fetcher.GetStringAsync($"{BaseUrl}/item/{id}.json", ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return new ItemFetchResult(id, null);
        if (root.TryGetProperty("deleted", out var deleted) && deleted.GetBoolean())
            return new ItemFetchResult(id, null);
        if (root.TryGetProperty("dead", out var dead) && dead.GetBoolean())
            return new ItemFetchResult(id, null);
        string type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
        if (type != "story")
            return new ItemFetchResult(id, null);
        string title = root.TryGetProperty("title", out var titleEl) ? titleEl.GetString() ?? "" : "";
        if (title.Length == 0)
            return new ItemFetchResult(id, null);

        string url = root.TryGetProperty("url", out var urlEl) && urlEl.GetString() is { Length: > 0 } u
            ? u
            : $"https://news.ycombinator.com/item?id={id}";
        long time = root.TryGetProperty("time", out var timeEl) ? timeEl.GetInt64() : 0;
        string? text = root.TryGetProperty("text", out var textEl) ? StripHtml(textEl.GetString()) : null;

        var item = new RawItem(
            Source,
            id.ToString(),
            url,
            title,
            DateTimeOffset.FromUnixTimeSeconds(time),
            string.IsNullOrWhiteSpace(text) ? null : text);
        return new ItemFetchResult(id, item);
    }

    private static string? StripHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;
        string text = TagRegex().Replace(html, " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        return string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();
}
