using Microsoft.Data.Sqlite;

namespace DevPlan.Agent;

/// <summary>Локальная очередь отправки и состояние агента в SQLite. Переживает перезапуск и офлайн.</summary>
public sealed class SpoolStore : IDisposable
{
    private readonly SqliteConnection connection;

    public SpoolStore(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        connection = new SqliteConnection($"Data Source={path};Cache=Shared");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            create table if not exists outbox (
                id integer primary key autoincrement,
                batch_id text not null unique,
                payload text not null,
                attempts integer not null default 0,
                next_attempt_at text not null,
                last_error text null,
                created_at text not null
            );
            create table if not exists session_state (
                session_id text primary key,
                revision integer not null,
                hash text not null,
                is_final integer not null,
                updated_at text not null
            );
            create table if not exists commit_state (
                repository text not null,
                sha text not null,
                primary key (repository, sha)
            );
            create table if not exists state (
                key text primary key,
                value text not null
            );
            """;
        command.ExecuteNonQuery();
    }

    public void Enqueue(string batchId, string payload, DateTimeOffset now)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            insert into outbox (batch_id, payload, attempts, next_attempt_at, created_at)
            values ($batch, $payload, 0, $next, $created)
            on conflict(batch_id) do nothing
            """;
        command.Parameters.AddWithValue("$batch", batchId);
        command.Parameters.AddWithValue("$payload", payload);
        command.Parameters.AddWithValue("$next", now.ToString("O"));
        command.Parameters.AddWithValue("$created", now.ToString("O"));
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<OutboxItem> Pending(DateTimeOffset now, int limit = 50)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            select id, batch_id, payload, attempts, next_attempt_at
            from outbox
            where next_attempt_at <= $now
            order by id
            limit $limit
            """;
        command.Parameters.AddWithValue("$now", now.ToString("O"));
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var result = new List<OutboxItem>();
        while (reader.Read())
        {
            result.Add(new OutboxItem(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt32(3),
                DateTimeOffset.Parse(reader.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind)));
        }

        return result;
    }

    public void Complete(long id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "delete from outbox where id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void Fail(long id, string error, DateTimeOffset nextAttemptAt)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            update outbox
            set attempts = attempts + 1, next_attempt_at = $next, last_error = $error
            where id = $id
            """;
        command.Parameters.AddWithValue("$next", nextAttemptAt.ToString("O"));
        command.Parameters.AddWithValue("$error", Truncate(error, 500));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public int CountPending()
    {
        using var command = connection.CreateCommand();
        command.CommandText = "select count(*) from outbox";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public SessionState? GetSessionState(string sessionId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "select revision, hash, is_final from session_state where session_id = $id";
        command.Parameters.AddWithValue("$id", sessionId);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new SessionState(reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2) != 0)
            : null;
    }

    public void SetSessionState(string sessionId, SessionState state, DateTimeOffset now)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            insert into session_state (session_id, revision, hash, is_final, updated_at)
            values ($id, $revision, $hash, $final, $updated)
            on conflict(session_id) do update set
                revision = excluded.revision,
                hash = excluded.hash,
                is_final = excluded.is_final,
                updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("$id", sessionId);
        command.Parameters.AddWithValue("$revision", state.Revision);
        command.Parameters.AddWithValue("$hash", state.Hash);
        command.Parameters.AddWithValue("$final", state.IsFinal ? 1 : 0);
        command.Parameters.AddWithValue("$updated", now.ToString("O"));
        command.ExecuteNonQuery();
    }

    public bool HasCommit(string repository, string sha)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "select 1 from commit_state where repository = $repo and sha = $sha";
        command.Parameters.AddWithValue("$repo", repository);
        command.Parameters.AddWithValue("$sha", sha);
        return command.ExecuteScalar() is not null;
    }

    public void MarkCommit(string repository, string sha)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "insert or ignore into commit_state (repository, sha) values ($repo, $sha)";
        command.Parameters.AddWithValue("$repo", repository);
        command.Parameters.AddWithValue("$sha", sha);
        command.ExecuteNonQuery();
    }

    public string? GetState(string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "select value from state where key = $key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    public void SetState(string key, string value)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            insert into state (key, value) values ($key, $value)
            on conflict(key) do update set value = excluded.value
            """;
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    /// <summary>Удаляет старые/лишние батчи; возвращает число удалённых.</summary>
    public int Cleanup(DateTimeOffset now, int maxDays, int maxMb)
    {
        var deleted = 0;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "delete from outbox where created_at < $before";
            command.Parameters.AddWithValue("$before", now.AddDays(-maxDays).ToString("O"));
            deleted += command.ExecuteNonQuery();
        }

        var length = new FileInfo(connection.DataSource).Length;
        if (length > maxMb * 1024L * 1024L)
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                delete from outbox
                where id in (select id from outbox order by id limit 100)
                """;
            deleted += command.ExecuteNonQuery();
            using var vacuum = connection.CreateCommand();
            vacuum.CommandText = "vacuum";
            vacuum.ExecuteNonQuery();
        }

        return deleted;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value[..maxLength] : value;

    public void Dispose() => connection.Dispose();
}

public sealed record OutboxItem(long Id, string BatchId, string Payload, int Attempts, DateTimeOffset NextAttemptAt);

public sealed record SessionState(int Revision, string Hash, bool IsFinal);
