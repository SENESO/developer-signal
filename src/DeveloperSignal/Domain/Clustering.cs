namespace DeveloperSignal.Domain;

public static class ClusterScoring
{
    // confidence = 0.7 * title-token Jaccard + 0.3 * shared-entity ratio,
    // minus 0.2 * the entity mismatch when both sides carry entities.
    // Entities are number-carrying tokens (versions, model numbers): two
    // titles about the same release share them; titles whose numbers
    // disagree (8.0.11 vs 8.0.12, canary.70 vs canary.72) are different
    // events even when every other word matches.
    public static double Confidence(string titleA, string titleB)
    {
        var tokensA = TextTokens.TokenSet(titleA);
        var tokensB = TextTokens.TokenSet(titleB);
        double jaccard = Jaccard(tokensA, tokensB);

        var entitiesA = TextTokens.EntitySet(titleA);
        var entitiesB = TextTokens.EntitySet(titleB);
        double entityScore = EntityScore(entitiesA, entitiesB, out double mismatch);
        return 0.7 * jaccard + 0.3 * entityScore - 0.2 * mismatch;
    }

    // An item joins a story when it is similar to the story's combined titles.
    public static double ConfidenceAgainstStory(string itemTitle, IEnumerable<string> storyTitles)
    {
        string combined = string.Join(" ", storyTitles);
        var itemTokens = TextTokens.TokenSet(itemTitle);
        var storyTokens = TextTokens.TokenSet(combined);
        double jaccard = Jaccard(itemTokens, storyTokens);

        var itemEntities = TextTokens.EntitySet(itemTitle);
        var storyEntities = TextTokens.EntitySet(combined);
        double entityScore = EntityScore(itemEntities, storyEntities, out double mismatch);
        return 0.7 * jaccard + 0.3 * entityScore - 0.2 * mismatch;
    }

    private static double EntityScore(HashSet<string> a, HashSet<string> b, out double mismatch)
    {
        mismatch = 0;
        if (a.Count == 0 || b.Count == 0)
            return 0;
        int shared = a.Intersect(b).Count();
        double score = (double)shared / Math.Min(a.Count, b.Count);
        mismatch = 1.0 - score;
        return score;
    }

    private static double Jaccard(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0)
            return 0;
        int shared = a.Intersect(b).Count();
        int union = a.Union(b).Count();
        return (double)shared / union;
    }
}
