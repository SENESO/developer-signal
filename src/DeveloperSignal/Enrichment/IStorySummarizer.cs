using System.Security.Cryptography;
using System.Text;
using DeveloperSignal.Domain;

namespace DeveloperSignal.Enrichment;

public interface IStorySummarizer
{
    StoryEnrichment Summarize(Story story, double clusterConfidence, DateTimeOffset now);
}

public static class MemberHash
{
    // Version marker for a story's membership: re-enrichment is skipped while
    // this hash matches the one stored with the current enrichment.
    public static string Of(IEnumerable<long> itemIds)
    {
        string joined = string.Join(",", itemIds.OrderBy(id => id));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined))).ToLowerInvariant();
    }
}

// Deterministic local summarizer. An LLM-backed implementation can replace
// it behind IStorySummarizer without touching the pipeline.
public sealed class LocalStorySummarizer : IStorySummarizer
{
    public StoryEnrichment Summarize(Story story, double clusterConfidence, DateTimeOffset now)
    {
        var items = story.Items.OrderBy(i => i.PublishedAt).ToList();
        var headlineSource = items
            .OrderBy(i => SourceRank(i.Source))
            .ThenByDescending(i => i.Title.Length)
            .First();
        string headline = headlineSource.Title;

        var sentences = new List<string>();
        foreach (var item in items.Take(3))
        {
            string sentence = $"{SourceLabel(item.Source)} reported \"{item.Title}\"";
            if (!string.IsNullOrWhiteSpace(item.Description))
                sentence += $" — {FirstSentence(item.Description!)}";
            sentences.Add(sentence + ".");
        }
        string summary = string.Join(" ", sentences);
        if (summary.Length > 700)
            summary = summary[..700];

        var sources = items.Select(i => i.Source).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        string why = sources.Count > 1
            ? $"Covered by {sources.Count} sources ({string.Join(", ", sources.Select(SourceLabel))}), so the event is corroborated beyond a single announcement."
            : $"Single-source story from {SourceLabel(sources[0])}; no independent coverage yet.";

        // Uncertain when the story rests on one item, or on a pairwise link
        // weaker than the merge threshold (0.5).
        bool uncertain = items.Count == 1 || clusterConfidence < 0.5;
        string memberHash = MemberHash.Of(items.Select(i => i.Id));
        return new StoryEnrichment(story.Id, headline, summary, why, memberHash, uncertain, now);
    }

    private static int SourceRank(string source) => source switch
    {
        "github" => 0,
        "rss" => 1,
        _ => 2
    };

    private static string SourceLabel(string source) => source switch
    {
        "github" => "GitHub",
        "rss" => "a blog feed",
        "hn" => "Hacker News",
        _ => source
    };

    private static string FirstSentence(string text)
    {
        string flat = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        int end = flat.IndexOf(". ", StringComparison.Ordinal);
        string sentence = end > 0 ? flat[..end] : flat;
        return sentence.Length <= 200 ? sentence : sentence[..200];
    }
}
