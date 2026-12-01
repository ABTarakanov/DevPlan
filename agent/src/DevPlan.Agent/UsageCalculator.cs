using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DevPlan.Agent;

public sealed class UsageReport
{
    public List<SessionUsage> Sessions { get; } = [];

    public Dictionary<string, BranchUsage> Branches { get; } = new(StringComparer.Ordinal);
}

public sealed class SessionUsage
{
    public string SessionId { get; init; } = "";

    public string ProjectKey { get; init; } = "";

    public string RepositoryUrl { get; init; } = "";

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset EndedAt { get; init; }

    public List<TurnUsage> Turns { get; } = [];

    public List<GapUsage> Gaps { get; } = [];

    public TokenTotals Tokens { get; set; } = TokenTotals.Zero;

    public TokenTotals SubagentTokens { get; set; } = TokenTotals.Zero;

    public List<SessionBranchToken> BranchTokens { get; } = [];

    public double ActiveSeconds { get; set; }

    public double WaitSeconds { get; set; }

    public double BreakSeconds { get; set; }

    public bool IsFinal { get; set; }

    public IReadOnlyList<ModelUsage> Models => ModelsList;

    public List<ModelUsage> ModelsList { get; } = [];
}

public sealed class TurnUsage
{
    public string TurnId { get; init; } = "";

    public string SessionId { get; init; } = "";

    public int Seq { get; set; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset EndedAt { get; set; }

    public string? Branch { get; set; }

    public string? StageKey { get; set; }

    public string Model { get; set; } = "";

    public double BeforeWaitSeconds { get; set; }

    public double BeforeBreakSeconds { get; set; }

    public double ActiveSeconds { get; set; }

    public double WaitSeconds { get; set; }

    public double BreakSeconds { get; set; }

    public int ToolCalls { get; set; }

    public HashSet<string> ToolNames { get; } = new(StringComparer.Ordinal);

    public TokenTotals Tokens { get; set; } = TokenTotals.Zero;
}

public sealed class BranchUsage
{
    public string Branch { get; init; } = "";

    public HashSet<string> Sessions { get; } = new(StringComparer.Ordinal);

    public List<TurnUsage> Turns { get; } = [];

    public List<GapUsage> Gaps { get; } = [];

    public TokenTotals Tokens { get; set; } = TokenTotals.Zero;

    public TokenTotals SubagentTokens { get; set; } = TokenTotals.Zero;

    public DateTimeOffset? First { get; set; }

    public DateTimeOffset? Last { get; set; }
}

public sealed record GapUsage(
    string SessionId, string Branch, DateTimeOffset Time, double WaitSeconds, double BreakSeconds);

public sealed record SessionBranchToken(
    string Branch, TokenTotals Tokens, TokenTotals SubagentTokens);

/// <summary>
/// Считает ходы, активное время, ожидание, перерывы и токены по правилам <c>claude-usage.ps1</c>.
/// Тексты промптов и содержимое инструментов не используются — только времена, ветки, модели и числа.
/// </summary>
public sealed class UsageCalculator
{
    private readonly int idleGapSeconds;
    private readonly int breakGapSeconds;
    private readonly TimeProvider clock;

    public UsageCalculator(int idleGapSeconds = 300, int breakGapSeconds = 1800, TimeProvider? clock = null)
    {
        this.idleGapSeconds = idleGapSeconds;
        this.breakGapSeconds = breakGapSeconds;
        this.clock = clock ?? TimeProvider.System;
    }

    public UsageReport Calculate(JournalScan scan)
    {
        var report = new UsageReport();
        var now = clock.GetUtcNow();
        var tokens = scan.Tokens
            .GroupBy(t => t.Key, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(t => t.Tokens.Output).First())
            .ToList();
        foreach (var group in scan.Records.GroupBy(r => r.SessionId))
        {
            var session = BuildSession(group.Key, [.. group
                .OrderBy(r => r.Timestamp)
                .ThenBy(r => r.IsHumanPrompt ? 1 : 0)], tokens, now);
            report.Sessions.Add(session);
        }

        foreach (var token in tokens.OrderBy(t => t.Timestamp))
        {
            var branch = report.Branches.TryGetValue(BranchKey(token.Branch), out var existing)
                ? existing
                : report.Branches[BranchKey(token.Branch)] = new BranchUsage { Branch = BranchKey(token.Branch) };
            branch.Tokens = branch.Tokens.Add(token.Tokens);
            if (token.IsSubagent)
            {
                branch.SubagentTokens = branch.SubagentTokens.Add(token.Tokens);
            }

            if (branch.First is null || token.Timestamp < branch.First)
            {
                branch.First = token.Timestamp;
            }

            if (branch.Last is null || token.Timestamp > branch.Last)
            {
                branch.Last = token.Timestamp;
            }
        }

        foreach (var session in report.Sessions)
        {
            foreach (var turn in session.Turns)
            {
                var branch = report.Branches.TryGetValue(BranchKey(turn.Branch), out var existing)
                    ? existing
                    : report.Branches[BranchKey(turn.Branch)] = new BranchUsage { Branch = BranchKey(turn.Branch) };
                branch.Turns.Add(turn);
                branch.Sessions.Add(session.SessionId);
                if (branch.First is null || turn.StartedAt < branch.First)
                {
                    branch.First = turn.StartedAt;
                }

                if (branch.Last is null || turn.EndedAt > branch.Last)
                {
                    branch.Last = turn.EndedAt;
                }
            }

            foreach (var gap in session.Gaps)
            {
                var branch = report.Branches.TryGetValue(gap.Branch, out var existing)
                    ? existing
                    : report.Branches[gap.Branch] = new BranchUsage { Branch = gap.Branch };
                branch.Gaps.Add(gap);
                if (branch.First is null || gap.Time < branch.First)
                {
                    branch.First = gap.Time;
                }

                if (branch.Last is null || gap.Time > branch.Last)
                {
                    branch.Last = gap.Time;
                }
            }
        }

        return report;
    }

    private SessionUsage BuildSession(
        string sessionId, List<JournalRecord> records, List<TokenRecord> allTokens, DateTimeOffset now)
    {
        var session = new SessionUsage
        {
            SessionId = sessionId,
            ProjectKey = records[0].Repository.ProjectKey,
            RepositoryUrl = records[0].Repository.RepositoryUrl,
            StartedAt = records[0].Timestamp,
            EndedAt = records[^1].Timestamp,
        };
        var tokens = allTokens
            .Where(t => t.SessionId == sessionId)
            .GroupBy(t => t.Key, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(t => t.Tokens.Output).First())
            .ToList();
        session.Tokens = SumTokens(tokens, subagent: null);
        session.SubagentTokens = SumTokens(tokens, subagent: true);
        session.BranchTokens.AddRange(tokens
            .GroupBy(t => BranchKey(t.Branch), StringComparer.Ordinal)
            .Select(group => new SessionBranchToken(
                group.Key,
                group.Aggregate(TokenTotals.Zero, (sum, token) => sum.Add(token.Tokens)),
                group.Where(token => token.IsSubagent)
                    .Aggregate(TokenTotals.Zero, (sum, token) => sum.Add(token.Tokens)))));
        session.IsFinal = now - session.EndedAt >= TimeSpan.FromSeconds(breakGapSeconds);

        TurnUsage? turn = null;
        DateTimeOffset? previousEnd = null;
        foreach (var record in records)
        {
            if (record.IsHumanPrompt)
            {
                if (turn is not null)
                {
                    CompleteTurn(session, turn, records, tokens);
                    previousEnd = turn.EndedAt;
                }

                var gap = previousEnd is null ? 0 : Math.Max(0, (record.Timestamp - previousEnd.Value).TotalSeconds);
                turn = new TurnUsage
                {
                    TurnId = TurnId(record, session.Turns.Count + 1),
                    SessionId = sessionId,
                    StartedAt = record.Timestamp,
                    EndedAt = record.Timestamp,
                    Branch = record.Branch,
                    BeforeWaitSeconds = gap <= breakGapSeconds ? gap : 0,
                    BeforeBreakSeconds = gap > breakGapSeconds ? gap : 0,
                };
                continue;
            }

            if (turn is null)
            {
                continue;
            }

            var delta = Math.Max(0, (record.Timestamp - turn.EndedAt).TotalSeconds);
            if (delta <= idleGapSeconds)
            {
                turn.ActiveSeconds += delta;
            }
            else if (delta <= breakGapSeconds)
            {
                turn.WaitSeconds += delta;
            }
            else
            {
                turn.BreakSeconds += delta;
            }

            turn.EndedAt = record.Timestamp;
            turn.Branch = record.Branch ?? turn.Branch;
            turn.ToolCalls += record.ToolCalls;
            foreach (var name in record.ToolNames)
            {
                turn.ToolNames.Add(name);
            }

            if (!string.IsNullOrWhiteSpace(record.Model))
            {
                turn.Model = record.Model;
            }
        }

        if (turn is not null)
        {
            CompleteTurn(session, turn, records, tokens);
        }

        AssignTokens(session, tokens);
        session.ActiveSeconds = session.Turns.Sum(t => t.ActiveSeconds);
        session.WaitSeconds = session.Turns.Sum(t => t.WaitSeconds) + session.Gaps.Sum(g => g.WaitSeconds);
        session.BreakSeconds = session.Turns.Sum(t => t.BreakSeconds) + session.Gaps.Sum(g => g.BreakSeconds);
        session.ModelsList.AddRange(BuildModels(session, tokens));
        for (var i = 0; i < session.Turns.Count; i++)
        {
            session.Turns[i].Seq = i + 1;
        }

        return session;
    }

    private void CompleteTurn(
        SessionUsage session,
        TurnUsage turn,
        List<JournalRecord> records,
        List<TokenRecord> tokens)
    {
        if (turn.Seq == 0)
        {
            turn.Seq = session.Turns.Count + 1;
        }

        turn.StageKey = StageKey(turn.Branch, records[0].Repository);
        if (string.IsNullOrWhiteSpace(turn.Model))
        {
            turn.Model = "unknown";
        }

        if (turn.BeforeWaitSeconds > 0 || turn.BeforeBreakSeconds > 0)
        {
            session.Gaps.Add(new GapUsage(
                session.SessionId,
                BranchKey(turn.Branch),
                turn.StartedAt,
                turn.BeforeWaitSeconds,
                turn.BeforeBreakSeconds));
        }

        session.Turns.Add(turn);
    }

    /// <summary>Каждый ответ модели относится к ближайшему ходу, чтобы сумма токенов ходов совпадала с сессией.</summary>
    private static void AssignTokens(SessionUsage session, List<TokenRecord> tokens)
    {
        if (session.Turns.Count == 0)
        {
            return;
        }

        foreach (var token in tokens)
        {
            var target = session.Turns.LastOrDefault(t => t.StartedAt <= token.Timestamp) ?? session.Turns[0];
            target.Tokens = target.Tokens.Add(token.Tokens);
        }
    }

    private static TokenTotals SumTokens(List<TokenRecord> tokens, bool? subagent) =>
        tokens.Where(t => subagent is null || t.IsSubagent == subagent)
            .Aggregate(TokenTotals.Zero, (sum, token) => sum.Add(token.Tokens));

    private static List<ModelUsage> BuildModels(SessionUsage session, List<TokenRecord> tokens)
    {
        var result = new List<ModelUsage>();
        foreach (var group in tokens.GroupBy(t => t.Model, StringComparer.Ordinal))
        {
            result.Add(new ModelUsage(
                group.Key,
                session.Turns.Count(t => t.Model == group.Key),
                group.Aggregate(TokenTotals.Zero, (sum, t) => sum.Add(t.Tokens))));
        }

        return result;
    }

    private static string TurnId(JournalRecord prompt, int seq) =>
        !string.IsNullOrWhiteSpace(prompt.Uuid)
            ? prompt.Uuid
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{prompt.SessionId}:{prompt.Timestamp:O}:{seq}")))
                .ToLowerInvariant()[..32];

    private static string BranchKey(string? branch) => string.IsNullOrWhiteSpace(branch) ? "(нет ветки)" : branch;

    private static string? StageKey(string? branch, RepositoryConfig repository)
    {
        if (string.IsNullOrWhiteSpace(branch))
        {
            return null;
        }

        var match = Regex.Match(branch, repository.StagePattern);
        if (match.Success && match.Groups["key"].Success)
        {
            return match.Groups["key"].Value;
        }

        match = Regex.Match(branch, repository.FixPattern);
        return match.Success && match.Groups["key"].Success ? match.Groups["key"].Value : null;
    }
}
