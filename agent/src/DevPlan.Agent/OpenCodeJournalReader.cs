using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace DevPlan.Agent;

/// <summary>Определяет ветку git по каталогу и моменту времени. Нужен для привязки сессий к стадиям.</summary>
public interface IGitBranchResolver
{
    string? BranchAt(string directory, DateTimeOffset at);
}

/// <summary>
/// Читает базу OpenCode (<c>opencode.db</c>) и извлекает те же метаданные, что и из журналов Claude Code:
/// время, ветку, модель, токены и инструменты. Тексты сообщений и содержимое инструментов не сохраняются.
/// </summary>
public sealed class OpenCodeJournalReader(AgentConfig config, IGitBranchResolver? branches = null)
{
    private const int ParameterChunk = 400;
    private readonly IGitBranchResolver branches = branches ?? new GitBranchResolver();

    public JournalScan Scan(CancellationToken cancellationToken = default)
    {
        var path = config.OpenCodeDb;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new AgentException($"Нет базы OpenCode: {path}");
        }

        var scan = new JournalScan();
        try
        {
            using var connection = new SqliteConnection(
                $"Data Source={path};Mode=ReadOnly;Pooling=False;Default Timeout=5");
            connection.Open();
            Read(connection, scan, cancellationToken);
        }
        catch (SqliteException exception)
        {
            throw new AgentException($"Не удалось прочитать базу OpenCode: {exception.Message}");
        }

        return scan;
    }

    private void Read(SqliteConnection connection, JournalScan scan, CancellationToken cancellationToken)
    {
        var matched = new List<MatchedSession>();
        foreach (var row in ReadSessions(connection))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var repository = RepositoryMatcher.Match(config.Repositories, row.Worktree)
                ?? RepositoryMatcher.Match(config.Repositories, row.Directory);
            if (repository is not null)
            {
                matched.Add(new MatchedSession(row, repository));
            }
        }

        if (matched.Count == 0)
        {
            return;
        }

        var byId = matched.ToDictionary(session => session.Row.Id, StringComparer.Ordinal);
        foreach (var session in matched)
        {
            var root = session;
            var guard = 0;
            while (root.Row.ParentId is { } parentId
                   && byId.TryGetValue(parentId, out var parent)
                   && guard++ < 32)
            {
                root = parent;
            }

            session.Root = root;
        }

        // Дочерние сессии OpenCode — субагенты: учитываем их токены, но не создаём отдельные сессии.
        var roots = matched
            .Where(session => session.Root == session)
            .ToList();
        var included = matched
            .Where(session => roots.Contains(session.Root, ReferenceEqualityComparer.Instance))
            .ToList();
        if (included.Count == 0)
        {
            return;
        }

        var messages = ReadMessages(connection, included.Select(session => session.Row.Id), cancellationToken);
        var tools = ReadTools(connection, messages.Select(message => message.Id), cancellationToken);
        scan.FilesRead += included.Count;

        foreach (var root in roots)
        {
            var own = messages
                .Where(message => message.SessionId == root.Row.Id)
                .OrderBy(message => message.Timestamp)
                .ThenBy(message => message.Human ? 1 : 0)
                .ToList();
            if (!own.Any(message => message.Human))
            {
                continue;
            }

            foreach (var message in own)
            {
                var branch = Branch(root, message.Timestamp);
                if (message.Human)
                {
                    scan.Records.Add(new JournalRecord(
                        root.Row.Id,
                        message.Timestamp,
                        branch,
                        true,
                        false,
                        message.Id,
                        0,
                        [],
                        null,
                        root.Repository));
                    continue;
                }

                tools.TryGetValue(message.Id, out var calls);
                AddTokens(scan, root, message, branch, subagent: false);
                scan.Records.Add(new JournalRecord(
                    root.Row.Id,
                    message.Timestamp,
                    branch,
                    false,
                    false,
                    message.Id,
                    calls.Calls,
                    calls.Names ?? [],
                    message.Model,
                    root.Repository));
            }

            foreach (var child in included.Where(session => session.Root == root && session.Row.Id != root.Row.Id))
            {
                foreach (var message in messages.Where(message => message.SessionId == child.Row.Id && !message.Human))
                {
                    AddTokens(scan, child, message, Branch(child, message.Timestamp), subagent: true);
                }
            }
        }
    }

    private static void AddTokens(
        JournalScan scan, MatchedSession session, OpenCodeMessage message, string? branch, bool subagent)
    {
        if (message.Tokens.Total == 0 || string.IsNullOrWhiteSpace(message.Model))
        {
            return;
        }

        scan.Tokens.Add(new TokenRecord(
            session.Root.Row.Id,
            message.Timestamp,
            branch,
            subagent,
            message.Model,
            message.Tokens,
            message.Id));
    }

    private string? Branch(MatchedSession session, DateTimeOffset at) =>
        branches.BranchAt(session.Row.Directory, at);

    private static List<SessionRow> ReadSessions(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            select s.id, s.parent_id, s.directory, p.worktree
            from session_v2 s
            join project p on p.id = s.project_id
            order by s.time_created
            """;
        using var reader = command.ExecuteReader();
        var sessions = new List<SessionRow>();
        while (reader.Read())
        {
            sessions.Add(new SessionRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3)));
        }

        return sessions;
    }

    private static List<OpenCodeMessage> ReadMessages(
        SqliteConnection connection, IEnumerable<string> sessionIds, CancellationToken cancellationToken)
    {
        var messages = new List<OpenCodeMessage>();
        foreach (var chunk in sessionIds.Chunk(ParameterChunk))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                select session_id, id,
                       coalesce(json_extract(data, '$.time.created'), time_created) as created,
                       json_extract(data, '$.time.completed') as completed,
                       json_extract(data, '$.model.id') as model,
                       json_extract(data, '$.tokens.input') as input,
                       json_extract(data, '$.tokens.output') as output,
                       json_extract(data, '$.tokens.cache.read') as cache_read,
                       json_extract(data, '$.tokens.cache.write') as cache_write,
                       case when type = 'user' and (
                           length(coalesce(json_extract(data, '$.text'), '')) > 0
                           or coalesce(json_array_length(json_extract(data, '$.files')), 0) > 0
                       ) then 1 else 0 end as human
                from session_message
                where session_id in ({Placeholders(chunk.Length)})
                  and type in ('user', 'assistant')
                order by session_id, time_created, seq
                """;
            for (var i = 0; i < chunk.Length; i++)
            {
                command.Parameters.AddWithValue($"$id{i}", chunk[i]);
            }

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var created = reader.IsDBNull(2) ? 0 : reader.GetInt64(2);
                var completed = reader.IsDBNull(3) ? (long?)null : reader.GetInt64(3);
                var timestamp = completed is not null && completed >= created ? completed.Value : created;
                messages.Add(new OpenCodeMessage(
                    reader.GetString(0),
                    reader.GetString(1),
                    DateTimeOffset.FromUnixTimeMilliseconds(timestamp),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    new TokenTotals(
                        reader.IsDBNull(5) ? 0 : reader.GetInt64(5),
                        reader.IsDBNull(6) ? 0 : reader.GetInt64(6),
                        reader.IsDBNull(8) ? 0 : reader.GetInt64(8),
                        reader.IsDBNull(7) ? 0 : reader.GetInt64(7)),
                    reader.GetInt64(9) == 1));
            }
        }

        return messages;
    }

    private static Dictionary<string, (int Calls, IReadOnlyList<string> Names)> ReadTools(
        SqliteConnection connection, IEnumerable<string> messageIds, CancellationToken cancellationToken)
    {
        var tools = new Dictionary<string, (int Calls, List<string> Names)>(StringComparer.Ordinal);
        foreach (var chunk in messageIds.Distinct(StringComparer.Ordinal).Chunk(ParameterChunk))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                select message_id, json_extract(data, '$.name')
                from session_part
                where type = 'tool'
                  and message_id in ({Placeholders(chunk.Length)})
                """;
            for (var i = 0; i < chunk.Length; i++)
            {
                command.Parameters.AddWithValue($"$id{i}", chunk[i]);
            }

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var messageId = reader.GetString(0);
                if (!tools.TryGetValue(messageId, out var entry))
                {
                    entry = (0, []);
                }

                if (!reader.IsDBNull(1))
                {
                    var name = reader.GetString(1);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        entry.Names.Add(name);
                    }
                }

                tools[messageId] = (entry.Calls + 1, entry.Names);
            }
        }

        return tools.ToDictionary(
            pair => pair.Key,
            pair => (pair.Value.Calls, (IReadOnlyList<string>)pair.Value.Names),
            StringComparer.Ordinal);
    }

    private static string Placeholders(int count) =>
        string.Join(", ", Enumerable.Range(0, count).Select(index => $"$id{index}"));

    private sealed class MatchedSession(SessionRow row, RepositoryConfig repository)
    {
        public SessionRow Row { get; } = row;

        public RepositoryConfig Repository { get; } = repository;

        public MatchedSession Root { get; set; } = null!;
    }

    private sealed record SessionRow(string Id, string? ParentId, string Directory, string Worktree);

    private sealed record OpenCodeMessage(
        string SessionId,
        string Id,
        DateTimeOffset Timestamp,
        string? Model,
        TokenTotals Tokens,
        bool Human);
}

/// <summary>Ветка git на момент времени по reflog. Позволяет отнести старые сессии к правильной стадии.</summary>
public sealed class GitBranchResolver : IGitBranchResolver
{
    private readonly Dictionary<string, BranchTimeline?> cache = new(StringComparer.OrdinalIgnoreCase);

    public string? BranchAt(string directory, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        var key = RepositoryMatcher.Normalize(directory);
        if (!cache.TryGetValue(key, out var timeline))
        {
            timeline = Load(directory);
            cache[key] = timeline;
        }

        return timeline?.At(at);
    }

    private static BranchTimeline? Load(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var reflog = RunGit(directory, "reflog", "--date=unix", "--format=%gd%x09%gs", "-n", "500");
        var current = Clean(RunGit(directory, "rev-parse", "--abbrev-ref", "HEAD"));
        if (reflog is null && current is null)
        {
            return null;
        }

        var checkouts = new List<(long At, string? From, string? To)>();
        foreach (var line in (reflog ?? "").Split('\n'))
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0)
            {
                continue;
            }

            var timestamp = ParseReflogTime(line[..tab]);
            var message = line[(tab + 1)..].Trim();
            if (timestamp is null || !message.StartsWith("checkout: moving from ", StringComparison.Ordinal))
            {
                continue;
            }

            var rest = message["checkout: moving from ".Length..];
            var separator = rest.LastIndexOf(" to ", StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            checkouts.Add((
                timestamp.Value,
                Clean(rest[..separator]),
                Clean(rest[(separator + " to ".Length)..])));
        }

        checkouts.Sort((left, right) => left.At.CompareTo(right.At));
        return new BranchTimeline(checkouts, current);
    }

    private static long? ParseReflogTime(string value)
    {
        var open = value.IndexOf("@{", StringComparison.Ordinal);
        var close = value.IndexOf('}', open + 2);
        return open >= 0 && close > open
            && long.TryParse(value[(open + 2)..close], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                ? seconds
                : null;
    }

    private static string? Clean(string? value)
    {
        var branch = value?.Trim();
        if (string.IsNullOrWhiteSpace(branch) || branch == "HEAD")
        {
            return null;
        }

        return branch.Length is 40 or 64 && branch.All(Uri.IsHexDigit) ? null : branch;
    }

    private static string? RunGit(string directory, params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "git",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            startInfo.ArgumentList.Insert(0, directory);
            startInfo.ArgumentList.Insert(0, "-C");
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            _ = error.GetAwaiter().GetResult();
            return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private sealed class BranchTimeline(
        List<(long At, string? From, string? To)> checkouts, string? current)
    {
        public string? At(DateTimeOffset time)
        {
            if (checkouts.Count == 0)
            {
                return current;
            }

            var seconds = time.ToUnixTimeSeconds();
            if (seconds < checkouts[0].At)
            {
                return checkouts[0].From;
            }

            var branch = current;
            foreach (var checkout in checkouts)
            {
                if (checkout.At > seconds)
                {
                    break;
                }

                branch = checkout.To;
            }

            return branch;
        }
    }
}
