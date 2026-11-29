namespace DeveloperSignal.Data;

public sealed record RunRecord(
    string InstanceId,
    string Definition,
    string InputJson,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string? Error);

public sealed class RunRegistry(AppDb db)
{
    public void StartRun(string instanceId, string definition, string inputJson, DateTimeOffset now)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO runs(instance_id, definition, input_json, status, started_at)
            VALUES($id, $definition, $input, 'Running', $started)
            """;
        cmd.Parameters.AddWithValue("$id", instanceId);
        cmd.Parameters.AddWithValue("$definition", definition);
        cmd.Parameters.AddWithValue("$input", inputJson);
        cmd.Parameters.AddWithValue("$started", AppDb.Stamp(now));
        cmd.ExecuteNonQuery();
    }

    public void FinishRun(string instanceId, string status, string? error, DateTimeOffset now)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE runs SET status = $status, finished_at = $finished, error = $error
            WHERE instance_id = $id
            """;
        cmd.Parameters.AddWithValue("$id", instanceId);
        cmd.Parameters.AddWithValue("$status", status);
        cmd.Parameters.AddWithValue("$finished", AppDb.Stamp(now));
        cmd.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public RunRecord? GetRun(string instanceId)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT instance_id, definition, input_json, status, started_at, finished_at, error
            FROM runs WHERE instance_id = $id
            """;
        cmd.Parameters.AddWithValue("$id", instanceId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public List<RunRecord> Recent(int limit)
    {
        using var connection = db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT instance_id, definition, input_json, status, started_at, finished_at, error
            FROM runs ORDER BY started_at DESC LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        var runs = new List<RunRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            runs.Add(Read(reader));
        return runs;
    }

    private static RunRecord Read(Microsoft.Data.Sqlite.SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        AppDb.ParseStamp(reader.GetString(4)),
        reader.IsDBNull(5) ? null : AppDb.ParseStamp(reader.GetString(5)),
        reader.IsDBNull(6) ? null : reader.GetString(6));
}
