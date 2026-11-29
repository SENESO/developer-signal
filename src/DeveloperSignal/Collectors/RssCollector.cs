using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeveloperSignal.Domain;
using DeveloperSignal.Fetching;

namespace DeveloperSignal.Collectors;

public sealed partial class RssCollector(IFetcher fetcher, ApiGate gate)
{
    public const string Source = "rss";

    // Fetch failures propagate (the workflow's retry policy handles transient
    // ones); a body that cannot be parsed comes back as a FeedResult error so
    // one bad feed never fails the run.
    public async Task<FeedResult> GetFeedAsync(string feedUrl, CancellationToken ct = default)
    {
        string xml;
        using (await gate.AcquireAsync(Source, ct))
            xml = await fetcher.GetStringAsync(feedUrl, ct);
        try
        {
            return new FeedResult(feedUrl, Parse(xml, feedUrl), null);
        }
        catch (Exception ex)
        {
            return new FeedResult(feedUrl, new List<RawItem>(), $"parse error: {ex.Message}");
        }
    }

    public static List<RawItem> Parse(string xml, string feedUrl)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new FormatException("empty feed document");
        var items = new List<RawItem>();
        if (root.Name.LocalName == "rss" || root.Name.LocalName == "RDF")
        {
            foreach (var item in Descendants(root, "item"))
            {
                string title = Child(item, "title") ?? "";
                string link = Child(item, "link") ?? "";
                if (title.Length == 0 || link.Length == 0)
                    continue;
                string externalId = Child(item, "guid") ?? link;
                var published = ParseDate(Child(item, "pubDate") ?? Child(item, "date"));
                string? description = CleanText(Child(item, "description"));
                items.Add(new RawItem(Source, externalId, link, title, published, description));
            }
        }
        else if (root.Name.LocalName == "feed")
        {
            foreach (var entry in Descendants(root, "entry"))
            {
                string title = Child(entry, "title") ?? "";
                string link = entry.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "link" &&
                        (e.Attribute("rel")?.Value is null || e.Attribute("rel")?.Value == "alternate"))
                    ?.Attribute("href")?.Value ?? "";
                if (title.Length == 0 || link.Length == 0)
                    continue;
                string externalId = Child(entry, "id") ?? link;
                var published = ParseDate(Child(entry, "published") ?? Child(entry, "updated"));
                string? description = CleanText(Child(entry, "summary") ?? Child(entry, "content"));
                items.Add(new RawItem(Source, externalId, link, title, published, description));
            }
        }
        else
        {
            throw new FormatException($"unrecognised feed root <{root.Name.LocalName}>");
        }
        return items;
    }

    private static IEnumerable<XElement> Descendants(XElement root, string localName) =>
        root.Descendants().Where(e => e.Name.LocalName == localName);

    private static string? Child(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

    private static DateTimeOffset ParseDate(string? text)
    {
        if (text is not null &&
            DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed;
        return DateTimeOffset.UtcNow;
    }

    private static string? CleanText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;
        string text = TagRegex().Replace(html, " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= 600 ? text : text[..600];
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();
}
