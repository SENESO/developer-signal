using DeveloperSignal.Domain;
using Microsoft.Data.Sqlite;

namespace DeveloperSignal.Data;

public sealed class ItemStore(AppDb db)
{
    // Idempotent by construction: an item is a duplicate when its
    // (source, external_id) key or its canonical URL is already stored.
    public StoreResult InsertItems(IReadOnlyList<RawItem> items, DateTimeOffset fetchedAt)
    {
        int inserted = 0, duplicates = 0;
        using var connection = db.Open();
        using var tx = connection.BeginTransaction();
        foreach (var item in items)
        {
            string canonical = UrlCanonicalizer.Canonicalize(item.Url);
            using var check = connection.CreateCommand();
            check.Transaction = tx;
            check.CommandText = """
                SELECT COUNT(*) FROM items
                WHERE (source = $source AND external_id = $externalId) OR canonical_url = $canonical
                """;
            check.Parameters.AddWithValue("$source", item.Source);
            check.Parameters.AddWithValue("$externalId", item.ExternalId);
            check.Parameters.AddWithValue("$canonical", canonical);
            long exists = (long)check.ExecuteScalar()!;
            if (exists > 0)
            {
                duplicates++;
                continue;
            }
            using var insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO items(source, external_id, canonical_url, title, description, published_at, fetched_at)
                VALUES($source, $externalId, $canonical, $title, $description, $published, $fetched)
                """;
            insert.Parameters.AddWithValue("$source", item.Source);
            insert.Parameters.AddWithValue("$externalId", item.ExternalId);
            insert.Parameters.AddWithValue("$canonical", canonical);
            insert.Parameters.AddWithValue("$title", item.Title);
            insert.Parameters.AddWithValue("$description", (object?)item.Description ?? DBNull.Value);
            insert.Parameters.AddWithValue("$published", AppDb.Stamp(item.PublishedAt));
            insert.Parameters.AddWithValue("$fetched", AppDb.Stamp(fetchedAt));
            insert.ExecuteNonQuery();
            inserted++;
        }
        tx.Commit();
        return new StoreResult(inserted, duplicates);
    }

    public int Count()
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM items";
        return (int)(long)cmd.ExecuteScalar()!;
    }

    public List<StoredItem> Recent(int limit)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, source, external_id, canonical_url, title, published_at, fetched_at, description
            FROM items ORDER BY published_at DESC, id DESC LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        return ReadItems(cmd);
    }

    public List<StoredItem> Unassigned()
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT i.id, i.source, i.external_id, i.canonical_url, i.title, i.published_at, i.fetched_at, i.description
            FROM items i
            LEFT JOIN story_items si ON si.item_id = i.id
            WHERE si.item_id IS NULL
            ORDER BY i.published_at, i.id
            """;
        return ReadItems(cmd);
    }

    internal static List<StoredItem> ReadItems(SqliteCommand cmd)
    {
        var items = new List<StoredItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            items.Add(new StoredItem(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                AppDb.ParseStamp(reader.GetString(5)),
                AppDb.ParseStamp(reader.GetString(6)),
                reader.IsDBNull(7) ? null : reader.GetString(7)));
        }
        return items;
    }
}
