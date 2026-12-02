using System.Globalization;
using DevPlan.Api.Metrics;
using DevPlan.Api.Workload;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Reports;

/// <summary>
/// Отчёты по проекту и сотруднику. Считаются из тех же ходов, ручных отметок и коммитов,
/// что план / факт и занятость, поэтому цифры на экранах совпадают.
/// </summary>
public sealed class ReportQueries(
    DevPlanDbContext db,
    PlanFactQueries planFactQueries,
    TimeProvider clock)
{
    private const int MaxEmployeeDays = 366;

    public async Task<ProjectReportResponse?> ProjectAsync(
        Guid projectId, bool includeClosed, CancellationToken cancellationToken)
    {
        var project = await (from item in db.Projects.AsNoTracking()
                             join owner in db.Users.AsNoTracking() on item.OwnerId equals owner.Id into owners
                             from owner in owners.DefaultIfEmpty()
                             where item.Id == projectId
                             select new ProjectReportProject(
                                 item.Id,
                                 item.Key,
                                 item.Name,
                                 item.Status,
                                 item.OwnerId,
                                 owner == null ? null : owner.DisplayName,
                                 item.StartDate,
                                 item.DueDate,
                                 item.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);
        if (project is null)
        {
            return null;
        }

        var planFact = await planFactQueries.ComputeAsync(
            projectId, stageId: null, includeClosed, includeArchived: false, cancellationToken);
        var rows = planFact.Rows;
        var turnByUser = await (from turn in db.WorkTurns.AsNoTracking()
                                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                                where turn.ProjectId == projectId
                                group turn by session.UserId into groupByUser
                                select new
                                {
                                    UserId = groupByUser.Key,
                                    Sessions = groupByUser.Select(turn => turn.SessionId).Distinct().Count(),
                                    Turns = groupByUser.Count(),
                                    ActiveSeconds = groupByUser.Sum(turn => turn.ActiveSeconds),
                                    TokensInput = groupByUser.Sum(turn => turn.TokensInput),
                                    TokensOutput = groupByUser.Sum(turn => turn.TokensOutput),
                                    TokensCacheCreation = groupByUser.Sum(turn => turn.TokensCacheCreation),
                                    TokensCacheRead = groupByUser.Sum(turn => turn.TokensCacheRead),
                                    LastActivityAt = groupByUser.Max(turn => turn.EndedAt),
                                })
            .ToDictionaryAsync(
                item => item.UserId,
                item => new UserTurnAggregate(
                    item.Sessions,
                    item.Turns,
                    item.ActiveSeconds,
                    item.TokensInput,
                    item.TokensOutput,
                    item.TokensCacheCreation,
                    item.TokensCacheRead,
                    item.LastActivityAt),
                cancellationToken);

        var manualByUser = await db.ManualTimeEntries.AsNoTracking()
            .Where(entry => entry.ProjectId == projectId)
            .GroupBy(entry => entry.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Minutes = group.Sum(entry => entry.Minutes),
                LastWorkDate = group.Max(entry => entry.WorkDate),
            })
            .ToDictionaryAsync(
                item => item.UserId,
                item => new UserManualAggregate(item.Minutes, item.LastWorkDate),
                cancellationToken);

        var commitByUser = await db.Commits.AsNoTracking()
            .Where(commit => commit.ProjectId == projectId)
            .GroupBy(commit => commit.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Count = group.Count(),
                LastCommittedAt = group.Max(commit => commit.CommittedAt),
            })
            .ToDictionaryAsync(
                item => item.UserId,
                item => new UserCommitAggregate(item.Count, item.LastCommittedAt),
                cancellationToken);

        var members = await (from member in db.ProjectMembers.AsNoTracking()
                             join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                             where member.ProjectId == projectId
                             select new
                             {
                                 user.Id,
                                 user.DisplayName,
                                 user.UserName,
                                 member.Role,
                             })
            .ToListAsync(cancellationToken);
        var memberIds = members.Select(member => member.Id).ToHashSet();
        if (project.OwnerId is { } ownerId && !memberIds.Contains(ownerId))
        {
            var owner = await db.Users.AsNoTracking()
                .Where(user => user.Id == ownerId)
                .Select(user => new { user.Id, user.DisplayName, user.UserName })
                .SingleOrDefaultAsync(cancellationToken);
            if (owner is not null)
            {
                members.Add(new { owner.Id, owner.DisplayName, owner.UserName, Role = "Owner" });
                memberIds.Add(owner.Id);
            }
        }

        var activityUserIds = turnByUser.Keys
            .Union(manualByUser.Keys)
            .Union(commitByUser.Keys)
            .Except(memberIds)
            .ToArray();
        var activityNames = await db.Users.AsNoTracking()
            .Where(user => activityUserIds.Contains(user.Id))
            .Select(user => new { user.Id, user.DisplayName, user.UserName })
            .ToListAsync(cancellationToken);

        var participants = new List<ProjectParticipantRow>();
        foreach (var member in members)
        {
            participants.Add(ToParticipant(
                member.Id,
                string.IsNullOrWhiteSpace(member.DisplayName) ? member.UserName ?? "" : member.DisplayName,
                member.Role,
                turnByUser.GetValueOrDefault(member.Id),
                manualByUser.GetValueOrDefault(member.Id),
                commitByUser.GetValueOrDefault(member.Id)));
        }

        foreach (var name in activityNames)
        {
            participants.Add(ToParticipant(
                name.Id,
                string.IsNullOrWhiteSpace(name.DisplayName) ? name.UserName ?? "" : name.DisplayName,
                null,
                turnByUser.GetValueOrDefault(name.Id),
                manualByUser.GetValueOrDefault(name.Id),
                commitByUser.GetValueOrDefault(name.Id)));
        }

        participants = participants
            .OrderByDescending(item => item.Tokens)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCulture)
            .ToList();

        var plannedTokens = rows.Sum(row => row.Plan.PlannedTokens ?? 0);
        var actualTokens = rows.Sum(row => row.Actual.TokensInPlanBasis);
        var summary = new ProjectReportSummary(
            rows.Count,
            rows.Count(row => MetricsMath.IsClosed(row.StageStatus)),
            participants.Count,
            plannedTokens,
            actualTokens,
            MetricsMath.Percent(actualTokens, plannedTokens),
            decimal.Round(rows.Sum(row => row.Plan.PlannedActiveHours ?? 0), 2, MidpointRounding.AwayFromZero),
            decimal.Round(rows.Sum(row => row.Actual.ActiveHours), 2, MidpointRounding.AwayFromZero),
            decimal.Round(rows.Sum(row => row.Plan.PlannedPeopleHours ?? 0), 2, MidpointRounding.AwayFromZero),
            decimal.Round(rows.Sum(row => row.Actual.PeopleHours), 2, MidpointRounding.AwayFromZero),
            rows.Sum(row => row.Actual.Commits));

        var redmine = rows
            .Select(row => new RedmineLine(
                row.StageKey,
                $"{row.ProjectKey} · {row.StageKey} {row.StageTitle}",
                BuildProjectRedmineLine(row)))
            .ToList();

        return new ProjectReportResponse(
            clock.GetUtcNow(),
            project,
            summary,
            rows,
            participants,
            redmine);
    }

    public async Task<EmployeeReportResponse?> EmployeeAsync(
        Guid userId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (from > to || to.DayNumber - from.DayNumber >= MaxEmployeeDays)
        {
            return null;
        }

        var user = await db.Users.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new
            {
                item.Id,
                UserName = item.UserName ?? "",
                item.DisplayName,
                item.TimeZone,
                item.CapacityMinutesPerDay,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return null;
        }

        var role = await (from userRole in db.UserRoles.AsNoTracking()
                          join item in db.Roles.AsNoTracking() on userRole.RoleId equals item.Id
                          where userRole.UserId == userId
                          orderby item.Name
                          select item.Name)
            .FirstOrDefaultAsync(cancellationToken);
        var timeZone = WorkloadTime.Resolve(user.TimeZone);
        var fromUtc = WorkloadTime.StartOfDayUtc(from, timeZone);
        var toUtc = WorkloadTime.StartOfDayUtc(to.AddDays(1), timeZone);

        var turns = await (from turn in db.WorkTurns.AsNoTracking()
                           join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                           where session.UserId == userId
                                 && turn.StartedAt >= fromUtc
                                 && turn.StartedAt < toUtc
                           select new TurnFact(
                               turn.SessionId,
                               turn.ProjectId,
                               turn.StageId,
                               turn.StartedAt,
                               turn.ActiveSeconds,
                               turn.TokensInput,
                               turn.TokensOutput,
                               turn.TokensCacheCreation,
                               turn.TokensCacheRead))
            .ToListAsync(cancellationToken);

        var manuals = await db.ManualTimeEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId
                            && entry.WorkDate >= from
                            && entry.WorkDate <= to)
            .Select(entry => new ManualFact(
                entry.ProjectId, entry.StageId, entry.WorkDate, entry.Minutes))
            .ToListAsync(cancellationToken);

        var commits = await db.Commits.AsNoTracking()
            .Where(commit => commit.UserId == userId
                             && commit.CommittedAt >= fromUtc
                             && commit.CommittedAt < toUtc)
            .Select(commit => new CommitFact(
                commit.ProjectId, commit.StageId, commit.CommittedAt))
            .ToListAsync(cancellationToken);

        var turnsByDate = turns
            .GroupBy(turn => WorkloadTime.LocalDate(turn.StartedAt, timeZone))
            .ToDictionary(group => group.Key, group => group.ToList());
        var manualsByDate = manuals
            .GroupBy(entry => entry.WorkDate)
            .ToDictionary(group => group.Key, group => group.ToList());
        var commitsByDate = commits
            .GroupBy(commit => WorkloadTime.LocalDate(commit.CommittedAt, timeZone))
            .ToDictionary(group => group.Key, group => group.ToList());

        var days = new List<EmployeeReportDay>();
        foreach (var date in WorkloadTime.Dates(from, to))
        {
            var dayTurns = turnsByDate.GetValueOrDefault(date) ?? [];
            var dayManuals = manualsByDate.GetValueOrDefault(date) ?? [];
            var dayCommits = commitsByDate.GetValueOrDefault(date) ?? [];
            var tokens = dayTurns.Sum(turn => turn.TokensTotal);
            var activeSeconds = dayTurns.Sum(turn => turn.ActiveSeconds);
            var manualMinutes = dayManuals.Sum(entry => entry.Minutes);
            days.Add(new EmployeeReportDay(
                date,
                tokens,
                RoundHours(activeSeconds),
                manualMinutes,
                RoundHours(manualMinutes / 60m),
                dayTurns.Select(turn => turn.SessionId).Distinct().Count(),
                dayTurns.Count,
                dayCommits.Count));
        }

        var totalTokens = turns.Sum(turn => turn.TokensTotal);
        var totalActiveSeconds = turns.Sum(turn => turn.ActiveSeconds);
        var totalManualMinutes = manuals.Sum(entry => entry.Minutes);
        var totals = new EmployeeReportTotals(
            totalTokens,
            turns.Sum(turn => turn.TokensInput),
            turns.Sum(turn => turn.TokensOutput),
            turns.Sum(turn => turn.TokensCacheCreation),
            turns.Sum(turn => turn.TokensCacheRead),
            RoundHours(totalActiveSeconds),
            totalManualMinutes,
            RoundHours(totalManualMinutes / 60m),
            turns.Select(turn => turn.SessionId).Distinct().Count(),
            turns.Count,
            commits.Count,
            days.Count(day => day.TokensTotal > 0 || day.ActiveHours > 0
                              || day.ManualMinutes > 0 || day.Commits > 0));

        var projectIds = turns.Select(turn => turn.ProjectId)
            .Concat(manuals.Select(entry => (Guid?)entry.ProjectId))
            .Concat(commits.Select(commit => commit.ProjectId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var stageIds = turns.Select(turn => turn.StageId)
            .Concat(manuals.Select(entry => entry.StageId))
            .Concat(commits.Select(commit => commit.StageId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var projects = await db.Projects.AsNoTracking()
            .Where(project => projectIds.Contains(project.Id))
            .Select(project => new { project.Id, project.Key, project.Name })
            .ToDictionaryAsync(project => project.Id, cancellationToken);
        var stages = await db.Stages.AsNoTracking()
            .Where(stage => stageIds.Contains(stage.Id))
            .Select(stage => new { stage.Id, stage.Key, stage.Title })
            .ToDictionaryAsync(stage => stage.Id, cancellationToken);

        var stageRows = new Dictionary<(Guid? ProjectId, Guid? StageId), StageAccumulator>();
        foreach (var turn in turns)
        {
            var key = (turn.ProjectId, turn.StageId);
            var accumulator = GetAccumulator(stageRows, key);
            accumulator.Tokens += turn.TokensTotal;
            accumulator.ActiveSeconds += turn.ActiveSeconds;
            accumulator.Turns += 1;
            accumulator.Sessions.Add(turn.SessionId);
        }

        foreach (var entry in manuals)
        {
            var key = ((Guid?)entry.ProjectId, entry.StageId);
            var accumulator = GetAccumulator(stageRows, key);
            accumulator.ManualMinutes += entry.Minutes;
        }

        foreach (var commit in commits)
        {
            var key = (commit.ProjectId, commit.StageId);
            var accumulator = GetAccumulator(stageRows, key);
            accumulator.Commits += 1;
        }

        var stageItems = stageRows
            .Select(pair =>
            {
                projects.TryGetValue(pair.Key.ProjectId ?? Guid.Empty, out var project);
                stages.TryGetValue(pair.Key.StageId ?? Guid.Empty, out var stage);
                return new EmployeeReportStage(
                    pair.Key.ProjectId,
                    project?.Key,
                    project?.Name,
                    pair.Key.StageId,
                    stage?.Key,
                    stage?.Title,
                    pair.Value.Tokens,
                    RoundHours(pair.Value.ActiveSeconds),
                    pair.Value.ManualMinutes,
                    RoundHours(pair.Value.ManualMinutes / 60m),
                    pair.Value.Sessions.Count,
                    pair.Value.Turns,
                    pair.Value.Commits);
            })
            .OrderBy(item => item.ProjectName, StringComparer.CurrentCulture)
            .ThenBy(item => item.StageKey, StringComparer.CurrentCulture)
            .ToList();

        var (periodFrom, periodTo) = (FormatDate(from), FormatDate(to));
        var redmine = new RedmineLine(
            user.UserName,
            $"{user.DisplayName} ({user.UserName})",
            $"Сотрудник: {user.DisplayName} ({user.UserName}) · {periodFrom}–{periodTo}: " +
            $"{FormatTokens(totalTokens)} ток., {FormatHours(RoundHours(totalActiveSeconds))} ИИ, " +
            $"{FormatHours(RoundHours(totalManualMinutes / 60m))} люди, " +
            $"{totals.Sessions} сессий, {totals.Turns} ходов, {totals.Commits} коммитов.");

        return new EmployeeReportResponse(
            clock.GetUtcNow(),
            new EmployeeReportUser(
                user.Id,
                user.UserName,
                string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName,
                role,
                user.TimeZone,
                user.CapacityMinutesPerDay),
            from,
            to,
            totals,
            days,
            stageItems,
            redmine);
    }

    public async Task<AdoptionReportResponse> AdoptionAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {        var timeZone = await OrganizationTimeZoneAsync(cancellationToken);
        var fromUtc = WorkloadTime.StartOfDayUtc(from, timeZone);
        var toUtc = WorkloadTime.StartOfDayUtc(to.AddDays(1), timeZone);
        var turns = await db.WorkTurns.AsNoTracking()
            .Where(turn => turn.StartedAt >= fromUtc && turn.StartedAt < toUtc)
            .Select(turn => new
            {
                turn.SessionId,
                turn.ProjectId,
                turn.StageId,
                turn.ActiveSeconds,
                turn.TokensInput,
                turn.TokensOutput,
                turn.TokensCacheCreation,
                turn.TokensCacheRead,
            })
            .ToListAsync(cancellationToken);
        var stageActivity = turns
            .Where(turn => turn.StageId is not null)
            .GroupBy(turn => turn.StageId!.Value)
            .ToDictionary(
                group => group.Key,
                group => new
                {
                    Tokens = group.Sum(turn => turn.TokensInput + turn.TokensOutput
                        + turn.TokensCacheCreation + turn.TokensCacheRead),
                    ActiveSeconds = group.Sum(turn => turn.ActiveSeconds),
                    Sessions = group.Select(turn => turn.SessionId).Distinct().Count(),
                });
        var stages = await db.Stages.AsNoTracking()
            .Where(stage => stage.ArchivedAt == null)
            .Select(stage => new { stage.Id, stage.ProjectId })
            .ToListAsync(cancellationToken);
        var projects = await db.Projects.AsNoTracking()
            .Select(project => new { project.Id, project.Key, project.Name })
            .ToDictionaryAsync(project => project.Id, cancellationToken);
        var projectRows = stages
            .GroupBy(stage => stage.ProjectId)
            .Select(group =>
            {
                projects.TryGetValue(group.Key, out var project);
                var stageIds = group.Select(stage => stage.Id).ToHashSet();
                var active = stageActivity.Where(pair => stageIds.Contains(pair.Key)).ToList();
                return new AdoptionProjectRow(
                    group.Key,
                    project?.Key ?? "",
                    project?.Name ?? "",
                    group.Count(),
                    active.Count,
                    active.Sum(pair => pair.Value.Tokens),
                    RoundHours(active.Sum(pair => pair.Value.ActiveSeconds)),
                    active.Sum(pair => pair.Value.Sessions));
            })
            .OrderBy(item => item.ProjectName, StringComparer.CurrentCulture)
            .ToList();
        var totalTokens = turns.Sum(turn => turn.TokensInput + turn.TokensOutput
            + turn.TokensCacheCreation + turn.TokensCacheRead);
        return new AdoptionReportResponse(
            clock.GetUtcNow(),
            from,
            to,
            stages.Count,
            stageActivity.Count,
            MetricsMath.Percent(stageActivity.Count, stages.Count),
            totalTokens,
            stageActivity.Count == 0 ? null : totalTokens / stageActivity.Count,
            RoundHours(turns.Sum(turn => turn.ActiveSeconds)),
            turns.Select(turn => turn.SessionId).Distinct().Count(),
            projectRows);
    }

    public async Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        WorkloadTime.Today(clock.GetUtcNow(), await OrganizationTimeZoneAsync(cancellationToken));

    private async Task<TimeZoneInfo> OrganizationTimeZoneAsync(CancellationToken cancellationToken)
    {
        var zone = await db.Organizations.AsNoTracking()
            .Where(item => item.Id == DevPlan.Domain.Organizations.Organization.DefaultId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
        return WorkloadTime.Resolve(zone);
    }

    private static StageAccumulator GetAccumulator(
        Dictionary<(Guid? ProjectId, Guid? StageId), StageAccumulator> rows,
        (Guid? ProjectId, Guid? StageId) key)
    {
        if (!rows.TryGetValue(key, out var accumulator))
        {
            accumulator = new StageAccumulator();
            rows[key] = accumulator;
        }

        return accumulator;
    }

    private static ProjectParticipantRow ToParticipant(
        Guid userId,
        string displayName,
        string? role,
        UserTurnAggregate? turns,
        UserManualAggregate? manuals,
        UserCommitAggregate? commits)
    {
        var tokens = turns?.TokensTotal ?? 0;
        var activeSeconds = turns?.ActiveSeconds ?? 0;
        var minutes = manuals?.Minutes ?? 0;
        var lastTurn = turns?.LastActivityAt;
        var lastCommit = commits?.LastCommittedAt;
        var lastActivity = new[] { lastTurn, lastCommit }
            .Where(value => value is not null)
            .Max();
        return new ProjectParticipantRow(
            userId,
            displayName,
            role,
            tokens,
            RoundHours(activeSeconds),
            minutes,
            RoundHours(minutes / 60m),
            turns?.Sessions ?? 0,
            turns?.Turns ?? 0,
            commits?.Count ?? 0,
            lastActivity ?? (manuals is { } manual
                ? new DateTimeOffset(manual.LastWorkDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
                : null));
    }

    private static string BuildProjectRedmineLine(PlanFactRow row)
    {
        var plan = row.Plan;
        var actual = row.Actual;
        var planText = plan.HasPlan
            ? $"план {FormatTokens(plan.PlannedTokens ?? 0)} ток., " +
              $"{FormatHours(plan.PlannedActiveHours ?? 0)} ИИ, " +
              $"{FormatHours(plan.PlannedPeopleHours ?? 0)} люди"
            : "план не задан";
        var eta = row.Forecast.BeyondHorizon
            ? "более года"
            : row.Forecast.EtaDate is { } date
                ? FormatDate(date)
                : "нет данных";
        return $"{row.ProjectKey} · стадия {row.StageKey} «{row.StageTitle}»: {planText}; " +
               $"факт {FormatTokens(actual.TokensInPlanBasis)} ток. " +
               $"({FormatPercent(row.Variance.TokensPercent)}), " +
               $"{FormatHours(actual.ActiveHours)} ИИ, {FormatHours(actual.PeopleHours)} люди; " +
               $"отклонение {DeviationLabel(row.Variance.Deviation)}; " +
               $"ETA {eta}; health {HealthLabel(row.Forecast.Health)}.";
    }

    private static decimal RoundHours(double seconds) =>
        decimal.Round((decimal)seconds / 3600m, 2, MidpointRounding.AwayFromZero);

    private static decimal RoundHours(decimal hours) =>
        decimal.Round(hours, 2, MidpointRounding.AwayFromZero);

    private static string FormatDate(DateOnly date) => date.ToString("dd.MM.yyyy", RussianCulture);

    private static string FormatTokens(long value) => value.ToString("#,0", RussianCulture);

    private static string FormatHours(decimal value) => value.ToString("0.##", RussianCulture);

    private static string FormatPercent(decimal? value) =>
        value is null ? "нет плана" : $"{value.Value.ToString("0.##", RussianCulture)} %";

    private static string DeviationLabel(PlanFactDeviation deviation) =>
        deviation switch
        {
            PlanFactDeviation.OnTrack => "в норме",
            PlanFactDeviation.Warning => "предупреждение",
            PlanFactDeviation.Critical => "критично",
            _ => "плана нет",
        };

    private static string HealthLabel(DevPlan.Domain.Metrics.StageHealth health) =>
        health switch
        {
            DevPlan.Domain.Metrics.StageHealth.OnTrack => "в графике",
            DevPlan.Domain.Metrics.StageHealth.AtRisk => "риск",
            DevPlan.Domain.Metrics.StageHealth.Overdue => "просрочено",
            DevPlan.Domain.Metrics.StageHealth.Done => "закрыта",
            DevPlan.Domain.Metrics.StageHealth.NoDue => "нет срока",
            _ => "нет данных",
        };

    private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

    private sealed record TurnFact(
        Guid SessionId,
        Guid? ProjectId,
        Guid? StageId,
        DateTimeOffset StartedAt,
        double ActiveSeconds,
        long TokensInput,
        long TokensOutput,
        long TokensCacheCreation,
        long TokensCacheRead)
    {
        public long TokensTotal =>
            TokensInput + TokensOutput + TokensCacheCreation + TokensCacheRead;
    }

    private sealed record ManualFact(Guid ProjectId, Guid? StageId, DateOnly WorkDate, int Minutes);

    private sealed record CommitFact(Guid? ProjectId, Guid? StageId, DateTimeOffset CommittedAt);

    private sealed record UserTurnAggregate(
        int Sessions,
        int Turns,
        double ActiveSeconds,
        long TokensInput,
        long TokensOutput,
        long TokensCacheCreation,
        long TokensCacheRead,
        DateTimeOffset LastActivityAt)
    {
        public long TokensTotal =>
            TokensInput + TokensOutput + TokensCacheCreation + TokensCacheRead;
    }

    private sealed record UserManualAggregate(int Minutes, DateOnly LastWorkDate);

    private sealed record UserCommitAggregate(int Count, DateTimeOffset LastCommittedAt);

    private sealed class StageAccumulator
    {
        public long Tokens { get; set; }

        public double ActiveSeconds { get; set; }

        public int ManualMinutes { get; set; }

        public int Turns { get; set; }

        public int Commits { get; set; }

        public HashSet<Guid> Sessions { get; } = [];
    }
}
