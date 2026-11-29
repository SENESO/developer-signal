namespace DeveloperSignal.Domain;

public sealed record StoryCandidate(
    long StoryId,
    string Headline,
    string Text,
    List<StoredItem> Items);

public static class DigestScorer
{
    // score = 0.5 * relevance + 0.3 * recency + 0.2 * source_diversity, every
    // component in 0..1:
    //   relevance       average over followed topics of the fraction of the
    //                   topic's tokens present in the story text
    //   recency         linear decay of the story's newest item over the window
    //   source_diversity  1 - (share of the story's dominant source among all
    //                   candidate items in the window)
    public static List<DigestEntry> Score(
        IReadOnlyList<StoryCandidate> candidates,
        IReadOnlyList<string> topics,
        DateTimeOffset now,
        TimeSpan window,
        int top = 10)
    {
        DateTimeOffset windowStart = now - window;
        var inWindow = candidates
            .Select(c => new
            {
                Candidate = c,
                Items = c.Items.Where(i => i.PublishedAt >= windowStart).ToList()
            })
            .Where(x => x.Items.Count > 0)
            .ToList();

        var windowItems = inWindow.SelectMany(x => x.Items).ToList();
        var sourceCounts = windowItems
            .GroupBy(i => i.Source)
            .ToDictionary(g => g.Key, g => g.Count());

        var topicTokens = topics
            .Select(t => TextTokens.TokenSet(t))
            .Where(s => s.Count > 0)
            .ToList();

        var entries = new List<DigestEntry>();
        foreach (var x in inWindow)
        {
            var textTokens = TextTokens.TokenSet(x.Candidate.Text);
            double relevance = 0;
            if (topicTokens.Count > 0)
            {
                double sum = 0;
                foreach (var topic in topicTokens)
                    sum += (double)topic.Intersect(textTokens).Count() / topic.Count;
                relevance = sum / topicTokens.Count;
            }

            DateTimeOffset latest = x.Items.Max(i => i.PublishedAt);
            double ageHours = (now - latest).TotalHours;
            double recency = Math.Clamp(1.0 - ageHours / window.TotalHours, 0, 1);

            string dominantSource = x.Items
                .GroupBy(i => i.Source)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .First().Key;
            double diversity = windowItems.Count == 0
                ? 0
                : 1.0 - (double)sourceCounts[dominantSource] / windowItems.Count;

            double score = 0.5 * relevance + 0.3 * recency + 0.2 * diversity;
            string url = x.Items.OrderByDescending(i => i.PublishedAt).First().CanonicalUrl;
            entries.Add(new DigestEntry(
                x.Candidate.StoryId,
                x.Candidate.Headline,
                url,
                score, relevance, recency, diversity,
                x.Candidate.Items.Count,
                latest));
        }

        return entries
            .OrderByDescending(e => e.Score)
            .ThenByDescending(e => e.LatestPublishedAt)
            .ThenBy(e => e.StoryId)
            .Take(top)
            .ToList();
    }
}
