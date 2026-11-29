using DeveloperSignal.Domain;

namespace DeveloperSignal.Data;

public sealed class StoryStore(AppDb db)
{
    public long CreateStory(DateTimeOffset createdAt)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT INTO stories(created_at) VALUES($created); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$created", AppDb.Stamp(createdAt));
        return (long)cmd.ExecuteScalar()!;
    }

    public void AddItemToStory(long storyId, long itemId, double confidence)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO story_items(story_id, item_id, confidence) VALUES($story, $item, $confidence)
            """;
        cmd.Parameters.AddWithValue("$story", storyId);
        cmd.Parameters.AddWithValue("$item", itemId);
        cmd.Parameters.AddWithValue("$confidence", confidence);
        cmd.ExecuteNonQuery();
    }

    public List<Story> AllStories()
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, created_at FROM stories ORDER BY id";
        var stories = new List<Story>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
                stories.Add(new Story(reader.GetInt64(0), AppDb.ParseStamp(reader.GetString(1)), new List<StoredItem>()));
        }
        foreach (var story in stories)
            story.Items.AddRange(ItemsOfStory(connection, story.Id));
        return stories;
    }

    public Story? GetStory(long id)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, created_at FROM stories WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;
        var story = new Story(reader.GetInt64(0), AppDb.ParseStamp(reader.GetString(1)), new List<StoredItem>());
        reader.Close();
        story.Items.AddRange(ItemsOfStory(connection, id));
        return story;
    }

    private static List<StoredItem> ItemsOfStory(Microsoft.Data.Sqlite.SqliteConnection connection, long storyId)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT i.id, i.source, i.external_id, i.canonical_url, i.title, i.published_at, i.fetched_at, i.description
            FROM items i
            JOIN story_items si ON si.item_id = i.id
            WHERE si.story_id = $story
            ORDER BY i.published_at, i.id
            """;
        cmd.Parameters.AddWithValue("$story", storyId);
        return ItemStore.ReadItems(cmd);
    }

    public StoryEnrichment? GetEnrichment(long storyId)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT headline, summary, why_it_matters, member_hash, uncertain, enriched_at
            FROM enrichments WHERE story_id = $story
            """;
        cmd.Parameters.AddWithValue("$story", storyId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;
        return new StoryEnrichment(
            storyId,
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetInt64(4) != 0,
            AppDb.ParseStamp(reader.GetString(5)));
    }

    public void SaveEnrichments(IReadOnlyList<StoryEnrichment> enrichments)
    {
        using var connection = db.Open();
        using var tx = connection.BeginTransaction();
        foreach (var e in enrichments)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO enrichments(story_id, headline, summary, why_it_matters, member_hash, uncertain, enriched_at)
                VALUES($story, $headline, $summary, $why, $hash, $uncertain, $at)
                ON CONFLICT(story_id) DO UPDATE SET
                    headline = excluded.headline,
                    summary = excluded.summary,
                    why_it_matters = excluded.why_it_matters,
                    member_hash = excluded.member_hash,
                    uncertain = excluded.uncertain,
                    enriched_at = excluded.enriched_at
                """;
            cmd.Parameters.AddWithValue("$story", e.StoryId);
            cmd.Parameters.AddWithValue("$headline", e.Headline);
            cmd.Parameters.AddWithValue("$summary", e.Summary);
            cmd.Parameters.AddWithValue("$why", e.WhyItMatters);
            cmd.Parameters.AddWithValue("$hash", e.MemberHash);
            cmd.Parameters.AddWithValue("$uncertain", e.Uncertain ? 1 : 0);
            cmd.Parameters.AddWithValue("$at", AppDb.Stamp(e.EnrichedAt));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    // Candidates for the digest: stories with at least one item inside the
    // window. Relevance text is headline + summary + member titles.
    public List<StoryCandidate> DigestCandidates(DateTimeOffset windowStart)
    {
        var candidates = new List<StoryCandidate>();
        foreach (var story in AllStories())
        {
            if (!story.Items.Any(i => i.PublishedAt >= windowStart))
                continue;
            var enrichment = GetEnrichment(story.Id);
            string headline = enrichment?.Headline ?? story.Items
                .OrderByDescending(i => i.PublishedAt).First().Title;
            string text = string.Join(" ",
                new[] { headline, enrichment?.Summary ?? "" }
                    .Concat(story.Items.Select(i => i.Title)));
            candidates.Add(new StoryCandidate(story.Id, headline, text, story.Items));
        }
        return candidates;
    }
}
