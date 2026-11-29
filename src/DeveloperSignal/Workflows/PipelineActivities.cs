using DeveloperSignal.Data;
using DeveloperSignal.Domain;
using DeveloperSignal.Enrichment;

namespace DeveloperSignal.Workflows;

public sealed class ClusterActivity(ItemStore items, StoryStore stories, double threshold)
{
    // Assigns every unassigned item to a story: the best-matching existing
    // story at or above the threshold, or a new story. Returns the ids of
    // stories whose membership changed. Safe to re-run: assigned items are
    // never moved.
    public List<long> Run()
    {
        var unassigned = items.Unassigned();
        var touched = new List<long>();
        if (unassigned.Count == 0)
            return touched;

        var existing = stories.AllStories()
            .Select(s => new WorkingStory(s.Id, s.Items.Select(i => i.Title).ToList()))
            .ToList();

        foreach (var item in unassigned)
        {
            WorkingStory? best = null;
            double bestScore = threshold;
            foreach (var story in existing)
            {
                double score = ClusterScoring.ConfidenceAgainstStory(item.Title, story.Titles);
                if (score >= bestScore)
                {
                    best = story;
                    bestScore = score;
                }
            }
            if (best is not null)
            {
                stories.AddItemToStory(best.Id, item.Id, bestScore);
                best.Titles.Add(item.Title);
                if (!touched.Contains(best.Id))
                    touched.Add(best.Id);
            }
            else
            {
                long id = stories.CreateStory(DateTimeOffset.UtcNow);
                stories.AddItemToStory(id, item.Id, 1.0);
                existing.Add(new WorkingStory(id, new List<string> { item.Title }));
                touched.Add(id);
            }
        }
        return touched;
    }

    private sealed class WorkingStory(long id, List<string> titles)
    {
        public long Id { get; } = id;
        public List<string> Titles { get; } = titles;
    }
}

public sealed class EnrichActivity(StoryStore stories, IStorySummarizer summarizer)
{
    // Returns null when the stored enrichment already matches the story's
    // current membership hash — the summarizer is not called again.
    public StoryEnrichment? Enrich(long storyId)
    {
        var story = stories.GetStory(storyId);
        if (story is null || story.Items.Count == 0)
            return null;
        string hash = MemberHash.Of(story.Items.Select(i => i.Id));
        var existing = stories.GetEnrichment(storyId);
        if (existing is not null && existing.MemberHash == hash)
            return null;

        double confidence = story.Items.Count > 1 ? LowestLinkConfidence(story) : 1.0;
        return summarizer.Summarize(story, confidence, DateTimeOffset.UtcNow);
    }

    // The merge confidence a story carries into enrichment is the weakest
    // pairwise link between its members; a story built from items that only
    // matched the combined titles can still be weak, and the summarizer
    // flags it uncertain.
    private static double LowestLinkConfidence(Story story)
    {
        double lowest = 1.0;
        for (int i = 0; i < story.Items.Count; i++)
        for (int j = i + 1; j < story.Items.Count; j++)
        {
            double c = ClusterScoring.Confidence(story.Items[i].Title, story.Items[j].Title);
            if (c < lowest)
                lowest = c;
        }
        return lowest;
    }
}

public sealed class DigestActivity(StoryStore stories)
{
    public List<DigestEntry> Build(IReadOnlyList<string> topics, int windowHours, DateTimeOffset now)
    {
        var window = TimeSpan.FromHours(windowHours);
        var candidates = stories.DigestCandidates(now - window);
        return DigestScorer.Score(candidates, topics, now, window, top: 10);
    }
}
