using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DevPlan.Agent;

public sealed record JournalRecord(
    string SessionId,
    DateTimeOffset Timestamp,
    string? Branch,
    bool IsHumanPrompt,
    bool IsSubagent,
    string? Uuid,
    int ToolCalls,
    IReadOnlyList<string> ToolNames,
    string? Model,
    RepositoryConfig Repository);

public sealed record TokenRecord(
    string SessionId,
    DateTimeOffset Timestamp,
    string? Branch,
    bool IsSubagent,
    string Model,
    TokenTotals Tokens,
    string Key);

public sealed class JournalScan
{
    public List<JournalRecord> Records { get; } = [];

    public List<TokenRecord> Tokens { get; } = [];

    public int FilesRead { get; set; }

    public int BadLines { get; set; }
}

/// <summary>
/// Читает журналы Claude Code (<c>*.jsonl</c>), оставляет только записи настроенных репозиториев и извлекает
/// метаданные: время, ветку, модель, токены, инструменты. Текст промптов и результатов инструментов не сохраняется.
/// </summary>
public sealed class ClaudeJournalReader(AgentConfig config)
{
    private static readonly string[] LocalCommandPrefixes =
    [
        "<local-command-stdout",
        "<local-command-caveat",
        "<local-command-stderr",
    ];

    public JournalScan Scan(CancellationToken cancellationToken = default)
    {
        var root = config.ClaudeProjectsDir;
        if (!Directory.Exists(root))
        {
            throw new AgentException($"Нет папки журналов Claude Code: {root}");
        }

        var scan = new JournalScan();
        var tokenMap = new Dictionary<string, TokenRecord>(StringComparer.Ordinal);
        var seenEvents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isSubFile = file.Contains($"{Path.DirectorySeparatorChar}subagents{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
            scan.FilesRead++;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (reader.ReadLine() is { } line)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (line.Length == 0 || !line.Contains("\"timestamp\"", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    ReadLine(line, isSubFile, scan, tokenMap, seenEvents);
                }
            }
            catch (IOException)
            {
                scan.BadLines++;
            }
            catch (UnauthorizedAccessException)
            {
                scan.BadLines++;
            }
        }

        scan.Tokens.AddRange(tokenMap.Values);
        return scan;
    }

    private void ReadLine(
        string line,
        bool isSubFile,
        JournalScan scan,
        Dictionary<string, TokenRecord> tokenMap,
        HashSet<string> seenEvents)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            scan.BadLines++;
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            var type = GetString(root, "type");
            if (type is not ("user" or "assistant" or "system"))
            {
                return;
            }

            if (!TryGetTimestamp(root, out var timestamp))
            {
                scan.BadLines++;
                return;
            }

            var repository = MatchRepository(GetString(root, "cwd"));
            if (repository is null)
            {
                return;
            }

            var sessionId = GetString(root, "sessionId");
            if (string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            var branch = GetString(root, "gitBranch");
            var isSidechain = GetBool(root, "isSidechain") == true;
            var isSubagent = isSubFile || isSidechain;
            var uuid = GetString(root, "uuid");
            var model = type == "assistant" ? GetNestedString(root, "message", "model") : null;
            var usage = type == "assistant" ? ParseUsage(root, model) : null;

            if (usage is not null)
            {
                var messageId = GetNestedString(root, "message", "id");
                var requestId = GetString(root, "requestId");
                var key = !string.IsNullOrWhiteSpace(messageId)
                    ? $"{messageId}|{requestId}"
                    : uuid ?? "";
                if (!string.IsNullOrWhiteSpace(key))
                {
                    var record = new TokenRecord(
                        sessionId, timestamp, branch, isSubagent, model ?? "", usage, key);
                    if (!tokenMap.TryGetValue(key, out var current) || current.Tokens.Output < record.Tokens.Output)
                    {
                        tokenMap[key] = record;
                    }
                }
            }

            if (isSubagent)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(uuid) && !seenEvents.Add(uuid))
            {
                return;
            }

            var (toolCalls, toolNames) = type == "assistant" ? ParseTools(root) : (0, []);
            var prompt = type == "user" && IsHumanPrompt(root);
            scan.Records.Add(new JournalRecord(
                sessionId, timestamp, string.IsNullOrWhiteSpace(branch) ? null : branch,
                prompt, false, uuid, toolCalls, toolNames, model, repository));
        }
    }

    private RepositoryConfig? MatchRepository(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd))
        {
            return null;
        }

        var normalized = Normalize(cwd);
        return config.Repositories
            .Where(r =>
            {
                var repo = Normalize(r.Path);
                return normalized.Equals(repo, StringComparison.Ordinal)
                    || normalized.StartsWith(repo + "\\", StringComparison.Ordinal);
            })
            .OrderByDescending(r => r.Path.Length)
            .FirstOrDefault();
    }

    private static bool IsHumanPrompt(JsonElement root)
    {
        if (GetBool(root, "isMeta") == true || GetBool(root, "isCompactSummary") == true
            || GetBool(root, "isSidechain") == true)
        {
            return false;
        }

        if (!root.TryGetProperty("message", out var message)
            || !message.TryGetProperty("content", out var content))
        {
            return false;
        }

        if (content.ValueKind == JsonValueKind.String)
        {
            var text = content.GetString() ?? "";
            return !LocalCommandPrefixes.Any(prefix => text.TrimStart().StartsWith(prefix, StringComparison.Ordinal));
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var hasText = false;
        foreach (var part in content.EnumerateArray())
        {
            var partType = part.TryGetProperty("type", out var type) ? type.GetString() : null;
            if (partType == "tool_result")
            {
                return false;
            }

            if (partType is "text" or "image")
            {
                hasText = true;
            }
        }

        return hasText;
    }

    private static (int ToolCalls, IReadOnlyList<string> ToolNames) ParseTools(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message)
            || !message.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Array)
        {
            return (0, []);
        }

        var names = new List<string>();
        foreach (var part in content.EnumerateArray())
        {
            var partType = part.TryGetProperty("type", out var type) ? type.GetString() : null;
            if (partType != "tool_use")
            {
                continue;
            }

            var name = part.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                names.Add(name);
            }
        }

        return (names.Count, names.Distinct(StringComparer.Ordinal).ToList());
    }

    private static TokenTotals? ParseUsage(JsonElement root, string? model)
    {
        if (string.IsNullOrWhiteSpace(model) || model == "<synthetic>"
            || !root.TryGetProperty("message", out var message)
            || !message.TryGetProperty("usage", out var usage)
            || usage.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new TokenTotals(
            GetLong(usage, "input_tokens"),
            GetLong(usage, "output_tokens"),
            GetLong(usage, "cache_creation_input_tokens"),
            GetLong(usage, "cache_read_input_tokens"));
    }

    private static bool TryGetTimestamp(JsonElement root, out DateTimeOffset timestamp)
    {
        timestamp = default;
        var text = GetString(root, "timestamp");
        return !string.IsNullOrWhiteSpace(text)
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out timestamp);
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? GetNestedString(JsonElement element, string parent, string name) =>
        element.TryGetProperty(parent, out var nested) ? GetString(nested, name) : null;

    private static bool? GetBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private static long GetLong(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;

    private static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(path.Replace('/', '\\')).ToLowerInvariant();
}
