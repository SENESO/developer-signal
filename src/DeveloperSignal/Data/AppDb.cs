using Microsoft.Data.Sqlite;

namespace DeveloperSignal.Data;

public sealed class AppDb
{
    private readonly string _connectionString;

    public AppDb(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        string path = Path.Combine(dataDirectory, "developer-signal.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
        EnsureSchema();
    }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void EnsureSchema()
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS items(
                id INTEGER PRIMARY KEY,
                source TEXT NOT NULL,
                external_id TEXT NOT NULL,
                canonical_url TEXT NOT NULL,
                title TEXT NOT NULL,
                description TEXT,
                published_at TEXT NOT NULL,
                fetched_at TEXT NOT NULL,
                UNIQUE(source, external_id)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ix_items_canonical_url ON items(canonical_url);
            CREATE TABLE IF NOT EXISTS stories(
                id INTEGER PRIMARY KEY,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS story_items(
                story_id INTEGER NOT NULL REFERENCES stories(id),
                item_id INTEGER NOT NULL REFERENCES items(id),
                confidence REAL NOT NULL,
                PRIMARY KEY(story_id, item_id),
                UNIQUE(item_id)
            );
            CREATE TABLE IF NOT EXISTS enrichments(
                story_id INTEGER PRIMARY KEY REFERENCES stories(id),
                headline TEXT NOT NULL,
                summary TEXT NOT NULL,
                why_it_matters TEXT NOT NULL,
                member_hash TEXT NOT NULL,
                uncertain INTEGER NOT NULL,
                enriched_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS runs(
                instance_id TEXT PRIMARY KEY,
                definition TEXT NOT NULL,
                input_json TEXT NOT NULL,
                status TEXT NOT NULL,
                started_at TEXT NOT NULL,
                finished_at TEXT,
                error TEXT
            );
            """;
        cmd.ExecuteNonQuery();
    }

    internal static string Stamp(DateTimeOffset value) => value.UtcDateTime.ToString("o");

    internal static DateTimeOffset ParseStamp(string text) =>
        DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
}
