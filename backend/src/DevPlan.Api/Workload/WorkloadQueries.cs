using DevPlan.Api.Auth;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using DevPlan.Domain.Workload;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Workload;

/// <summary>
/// Выборки занятости: присутствие по heartbeat, дневные агрегаты по ходам и коммитам, ручные
/// отметки и отсутствия. Дневные агрегаты считаются на лету в часовом поясе сотрудника; отдельная
/// таблица <c>daily_metrics</c> появится вместе с retention и плановой агрегацией.
/// </summary>
public sealed class WorkloadQueries(DevPlanDbContext db, TimeProvider clock)
{
    public async Task<WorkloadTeamResponse> TeamAsync(
        DateOnly from,
        DateOnly to,
        Guid? projectId,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking()
            .Where(user => !user.IsBlocked)
            .OrderBy(user => user.DisplayName)
            .ThenBy(user => user.UserName)
            .ToListAsync(cancellationToken);

        if (projectId is { } selectedProjectId)
        {
            var participants = await LoadProjectParticipantsAsync(selectedProjectId, from, to, cancellationToken);
            users = users.Where(user => participants.Contains(user.Id)).ToList();
        }

        var aggregates = await LoadAggregatesAsync(
            users, from, to, projectId, actorId, actorCanManage, includeDetails: false, cancellationToken);
        return new WorkloadTeamResponse(
            from,
            to,
            clock.GetUtcNow(),
            projectId,
            aggregates.Select(ToMember).ToList());
    }

    public async Task<DeveloperWorkloadResponse?> DeveloperAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var aggregates = await LoadAggregatesAsync(
            [user], from, to, null, actorId, actorCanManage, includeDetails: true, cancellationToken);
        var aggregate = aggregates[0];
        var sessions = await LoadSessionsAsync(userId, cancellationToken);
        var stages = await LoadStagesAsync(userId, cancellationToken);

        return new DeveloperWorkloadResponse(
            aggregate.User.Id,
            aggregate.User.UserName ?? "",
            aggregate.User.DisplayName,
            aggregate.Role,
            aggregate.User.TimeZone,
            aggregate.User.CapacityMinutesPerDay,
            aggregate.Presence,
            aggregate.Current,
            aggregate.LastActivityAt,
            aggregate.AgentLastSeenAt,
            from,
            to,
            aggregate.Today,
            aggregate.Totals,
            aggregate.Days,
            aggregate.ManualEntries,
            aggregate.Absences,
            sessions,
            stages,
            actorCanManage || actorId == userId,
            actorCanManage || actorId == userId);
    }

    private async Task<IReadOnlyList<UserAggregate>> LoadAggregatesAsync(
        IReadOnlyList<AppUser> users,
        DateOnly from,
        DateOnly to,
        Guid? projectId,
        Guid actorId,
        bool actorCanManage,
        bool includeDetails,
        CancellationToken cancellationToken)
    {
        if (users.Count == 0)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var userIds = users.Select(user => user.Id).ToArray();
        var roles = await LoadRolesAsync(userIds, cancellationToken);
        var timeZones = users.ToDictionary(user => user.Id, user => WorkloadTime.Resolve(user.TimeZone));
        var todayByUser = users.ToDictionary(
            user => user.Id, user => WorkloadTime.Today(now, timeZones[user.Id]));
        var rangeDates = WorkloadTime.Dates(from, to).ToList();
        // Сегодня добавляем только к выборке данных: карточка и команда всегда показывают
        // сегодняшнюю загрузку, но таблица дней — ровно выбранный период.
        var fetchDates = new SortedSet<DateOnly>(rangeDates);
        foreach (var today in todayByUser.Values)
        {
            fetchDates.Add(today);
        }

        var globalFrom = fetchDates.Min;
        var globalTo = fetchDates.Max;
        var utcFrom = WorkloadTime.StartOfDayUtc(globalFrom.AddDays(-2), TimeZoneInfo.Utc);
        var utcTo = WorkloadTime.StartOfDayUtc(globalTo.AddDays(3), TimeZoneInfo.Utc);

        var turnRows = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where userIds.Contains(session.UserId)
                      && turn.StartedAt >= utcFrom
                      && turn.StartedAt < utcTo
                      && (projectId == null || turn.ProjectId == projectId)
                select new
                {
                    session.UserId,
                    SessionId = session.Id,
                    turn.ProjectId,
                    turn.StageId,
                    turn.StartedAt,
                    turn.EndedAt,
                    turn.ActiveSeconds,
                    TokensTotal =
                        turn.TokensInput + turn.TokensOutput + turn.TokensCacheCreation + turn.TokensCacheRead,
                })
            .ToListAsync(cancellationToken);

        var entryRows = await db.ManualTimeEntries.AsNoTracking()
            .Where(entry => userIds.Contains(entry.UserId)
                            && entry.WorkDate >= globalFrom
                            && entry.WorkDate <= globalTo
                            && (projectId == null || entry.ProjectId == projectId))
            .ToListAsync(cancellationToken);

        var absenceRows = await db.Absences.AsNoTracking()
            .Where(absence => userIds.Contains(absence.UserId)
                              && absence.FromDate <= globalTo
                              && absence.ToDate >= globalFrom)
            .ToListAsync(cancellationToken);

        var commitRows = await db.Commits.AsNoTracking()
            .Where(commit => userIds.Contains(commit.UserId)
                             && commit.CommittedAt >= utcFrom
                             && commit.CommittedAt < utcTo
                             && (projectId == null || commit.ProjectId == projectId))
            .Select(commit => new { commit.UserId, commit.CommittedAt })
            .ToListAsync(cancellationToken);

        var agents = await (
                from agent in db.Agents.AsNoTracking()
                where userIds.Contains(agent.UserId) && agent.Status == AgentStatus.Active
                group agent by agent.UserId
                into grouped
                select new { UserId = grouped.Key, LastSeenAt = grouped.Max(item => item.LastSeenAt) })
            .ToDictionaryAsync(item => item.UserId, item => item.LastSeenAt, cancellationToken);

        var liveSince = now.AddMinutes(-WorkloadMath.IdleWindowMinutes);
        var liveRows = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where userIds.Contains(session.UserId)
                      && turn.EndedAt >= liveSince
                      && (projectId == null || turn.ProjectId == projectId)
                select new { session.UserId, turn.ProjectId, turn.StageId, turn.EndedAt })
            .ToListAsync(cancellationToken);

        var lastActivities = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where userIds.Contains(session.UserId)
                      && (projectId == null || turn.ProjectId == projectId)
                group turn by session.UserId
                into grouped
                select new { UserId = grouped.Key, LastActivityAt = grouped.Max(item => item.EndedAt) })
            .ToDictionaryAsync(item => item.UserId, item => item.LastActivityAt, cancellationToken);

        var projectIds = turnRows.Select(item => item.ProjectId)
            .Concat(entryRows.Select(item => (Guid?)item.ProjectId))
            .Concat(liveRows.Select(item => item.ProjectId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var projects = await LoadProjectInfoAsync(projectIds, cancellationToken);
        var stageIds = turnRows.Select(item => item.StageId)
            .Concat(liveRows.Select(item => item.StageId))
            .Concat(entryRows.Select(item => item.StageId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var stages = await LoadStageInfoAsync(stageIds, cancellationToken);

        var actor = users.FirstOrDefault(user => user.Id == actorId);
        if (actor is null)
        {
            actor = await db.Users.AsNoTracking()
                .SingleOrDefaultAsync(user => user.Id == actorId, cancellationToken);
        }

        var actorToday = actor is null
            ? DateOnly.FromDateTime(now.UtcDateTime)
            : WorkloadTime.Today(now, WorkloadTime.Resolve(actor.TimeZone));

        var turnsByDate = turnRows
            .GroupBy(item => (item.UserId, WorkloadTime.LocalDate(item.StartedAt, timeZones[item.UserId])))
            .ToDictionary(group => group.Key, group => group.ToList());
        var entriesByDate = entryRows
            .GroupBy(item => (item.UserId, item.WorkDate))
            .ToDictionary(group => group.Key, group => group.ToList());
        var commitsByDate = commitRows
            .GroupBy(item => (item.UserId, WorkloadTime.LocalDate(item.CommittedAt, timeZones[item.UserId])))
            .ToDictionary(group => group.Key, group => group.Count());
        var absencesByUser = absenceRows
            .GroupBy(item => item.UserId)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.FromDate).ToList());
        var liveByUser = liveRows
            .GroupBy(item => item.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(item => item.EndedAt).First());

        var result = new List<UserAggregate>(users.Count);
        foreach (var user in users)
        {
            var timeZone = timeZones[user.Id];
            var dates = rangeDates;
            WorkloadDay BuildDay(DateOnly date)
            {
                var capacity = WorkloadMath.CapacityFor(date, user.CapacityMinutesPerDay);
                var absence = FindAbsence(absencesByUser.GetValueOrDefault(user.Id), date);
                var absenceMinutes = WorkloadMath.AbsenceMinutesFor(absence, capacity);
                var effectiveCapacity = Math.Max(capacity - absenceMinutes, 0);
                var dayTurns = turnsByDate.GetValueOrDefault((user.Id, date)) ?? [];
                var activeMinutes = WorkloadMath.Minutes(dayTurns.Sum(item => item.ActiveSeconds));
                var manualMinutes = entriesByDate.GetValueOrDefault((user.Id, date))?.Sum(item => item.Minutes) ?? 0;
                var busyMinutes = activeMinutes + manualMinutes;
                return new WorkloadDay(
                    date,
                    activeMinutes,
                    manualMinutes,
                    busyMinutes,
                    effectiveCapacity,
                    absenceMinutes,
                    WorkloadMath.AvailableMinutes(effectiveCapacity, busyMinutes),
                    WorkloadMath.LoadPercent(busyMinutes, effectiveCapacity),
                    WorkloadMath.AiSharePercent(activeMinutes, busyMinutes),
                    dayTurns.Sum(item => item.TokensTotal),
                    dayTurns.Select(item => item.SessionId).Distinct().Count(),
                    dayTurns.Count,
                    commitsByDate.GetValueOrDefault((user.Id, date)),
                    absence is not null,
                    absence?.Type);
            }

            var days = dates.Select(BuildDay).ToList();
            var today = BuildDay(todayByUser[user.Id]);
            var rangeDays = days;
            var rangeTurns = turnRows
                .Where(item => item.UserId == user.Id
                               && WorkloadTime.LocalDate(item.StartedAt, timeZone) >= from
                               && WorkloadTime.LocalDate(item.StartedAt, timeZone) <= to)
                .ToList();
            var totals = new WorkloadTotals(
                from,
                to,
                rangeDays.Sum(day => day.ActiveMinutes),
                rangeDays.Sum(day => day.ManualMinutes),
                rangeDays.Sum(day => day.BusyMinutes),
                rangeDays.Sum(day => day.CapacityMinutes),
                rangeDays.Sum(day => day.AbsenceMinutes),
                rangeDays.Sum(day => day.AvailableMinutes),
                WorkloadMath.LoadPercent(
                    rangeDays.Sum(day => day.BusyMinutes),
                    rangeDays.Sum(day => day.CapacityMinutes)),
                WorkloadMath.AiSharePercent(
                    rangeDays.Sum(day => day.ActiveMinutes),
                    rangeDays.Sum(day => day.BusyMinutes)),
                rangeTurns.Sum(item => item.TokensTotal),
                rangeTurns.Select(item => item.SessionId).Distinct().Count(),
                rangeTurns.Count,
                rangeDays.Sum(day => day.Commits),
                rangeDays.Count(day => day.IsAbsent));

            WorkloadActivity? current = null;
            if (liveByUser.TryGetValue(user.Id, out var live))
            {
                projects.TryGetValue(live.ProjectId ?? Guid.Empty, out var project);
                stages.TryGetValue(live.StageId ?? Guid.Empty, out var stage);
                current = new WorkloadActivity(
                    live.ProjectId,
                    project?.Key,
                    project?.Name,
                    live.StageId,
                    stage?.Key,
                    stage?.Title,
                    live.EndedAt);
            }

            var todayAbsence = FindAbsence(absencesByUser.GetValueOrDefault(user.Id), todayByUser[user.Id]);
            var presence = WorkloadMath.Presence(
                agents.GetValueOrDefault(user.Id), now, todayAbsence);

            var manualEntries = includeDetails
                ? entryRows
                    .Where(entry => entry.UserId == user.Id)
                    .OrderByDescending(entry => entry.WorkDate)
                    .ThenByDescending(entry => entry.CreatedAt)
                    .Select(entry => ToManualItem(
                        entry,
                        user,
                        projects.GetValueOrDefault(entry.ProjectId),
                        entry.StageId is { } stageId ? stages.GetValueOrDefault(stageId) : null,
                        actorId,
                        actorToday,
                        actorCanManage))
                    .ToList()
                : [];
            var absences = includeDetails
                ? absencesByUser
                    .GetValueOrDefault(user.Id)?
                    .Where(absence => absence.FromDate <= to && absence.ToDate >= from)
                    .Select(absence => ToAbsenceItem(absence, user, actorId, actorCanManage))
                    .ToList() ?? []
                : [];

            result.Add(new UserAggregate(
                user,
                roles.GetValueOrDefault(user.Id, UserRole.Viewer),
                presence,
                current,
                lastActivities.GetValueOrDefault(user.Id),
                agents.GetValueOrDefault(user.Id),
                today,
                totals,
                days,
                manualEntries,
                absences));
        }

        return result;
    }

    public async Task<IReadOnlyList<AbsenceItem>?> AbsencesAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var rows = await db.Absences.AsNoTracking()
            .Where(absence => absence.UserId == userId
                              && absence.FromDate <= to
                              && absence.ToDate >= from)
            .OrderBy(absence => absence.FromDate)
            .ToListAsync(cancellationToken);
        return rows
            .Select(absence => ToAbsenceItem(absence, user, actorId, actorCanManage))
            .ToList();
    }

    private async Task<HashSet<Guid>> LoadProjectParticipantsAsync(
        Guid projectId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var utcFrom = WorkloadTime.StartOfDayUtc(from.AddDays(-2), TimeZoneInfo.Utc);
        var utcTo = WorkloadTime.StartOfDayUtc(to.AddDays(3), TimeZoneInfo.Utc);
        var members = await db.ProjectMembers.AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .Select(member => member.UserId)
            .ToListAsync(cancellationToken);
        var turnUsers = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where turn.ProjectId == projectId
                      && turn.StartedAt >= utcFrom
                      && turn.StartedAt < utcTo
                select session.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var entryUsers = await db.ManualTimeEntries.AsNoTracking()
            .Where(entry => entry.ProjectId == projectId
                            && entry.WorkDate >= from
                            && entry.WorkDate <= to)
            .Select(entry => entry.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return members.Concat(turnUsers).Concat(entryUsers).ToHashSet();
    }

    private async Task<Dictionary<Guid, UserRole>> LoadRolesAsync(
        Guid[] userIds, CancellationToken cancellationToken)
    {
        var rows = await (
                from userRole in db.UserRoles.AsNoTracking()
                join role in db.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                where userIds.Contains(userRole.UserId)
                select new { userRole.UserId, role.Name })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.UserId)
            .ToDictionary(
                group => group.Key,
                group => UserRoles.FromRoleNames(group.Select(row => row.Name ?? "")));
    }

    private async Task<Dictionary<Guid, ProjectInfo>> LoadProjectInfoAsync(
        Guid[] projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Length == 0)
        {
            return [];
        }

        return await db.Projects.AsNoTracking()
            .Where(project => projectIds.Contains(project.Id))
            .Select(project => new ProjectInfo(project.Id, project.Key, project.Name))
            .ToDictionaryAsync(project => project.Id, cancellationToken);
    }

    private async Task<Dictionary<Guid, StageInfo>> LoadStageInfoAsync(
        Guid[] stageIds, CancellationToken cancellationToken)
    {
        if (stageIds.Length == 0)
        {
            return [];
        }

        return await (
                from stage in db.Stages.AsNoTracking()
                join project in db.Projects.AsNoTracking() on stage.ProjectId equals project.Id
                where stageIds.Contains(stage.Id)
                select new StageInfo(
                    stage.Id, stage.Key, stage.Title, project.Id, project.Key, project.Name))
            .ToDictionaryAsync(stage => stage.Id, cancellationToken);
    }

    private async Task<IReadOnlyList<WorkloadSessionItem>> LoadSessionsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var sessions = await db.WorkSessions.AsNoTracking()
            .Where(session => session.UserId == userId)
            .OrderByDescending(session => session.EndedAt)
            .Take(20)
            .ToListAsync(cancellationToken);
        if (sessions.Count == 0)
        {
            return [];
        }

        var sessionIds = sessions.Select(session => session.Id).ToArray();
        var stageRows = await db.WorkTurns.AsNoTracking()
            .Where(turn => sessionIds.Contains(turn.SessionId) && turn.StageId != null)
            .OrderBy(turn => turn.StartedAt)
            .Select(turn => new { turn.SessionId, turn.StageId })
            .ToListAsync(cancellationToken);
        var latestStages = stageRows
            .GroupBy(row => row.SessionId)
            .ToDictionary(group => group.Key, group => group.Last().StageId);
        var stageIds = latestStages.Values
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var stages = await LoadStageInfoAsync(stageIds, cancellationToken);
        var projectIds = sessions
            .Select(session => session.ProjectId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var projects = await LoadProjectInfoAsync(projectIds, cancellationToken);

        return sessions.Select(session =>
        {
            var project = session.ProjectId is { } id ? projects.GetValueOrDefault(id) : null;
            var stage = latestStages.TryGetValue(session.Id, out var stageId) && stageId is { } value
                ? stages.GetValueOrDefault(value)
                : null;
            return new WorkloadSessionItem(
                session.Id,
                session.ProjectId,
                project?.Key,
                project?.Name,
                stage?.Id,
                stage?.Key,
                stage?.Title,
                session.StartedAt,
                session.EndedAt,
                WorkloadMath.Minutes(session.ActiveSeconds),
                session.TokensInput + session.TokensOutput
                    + session.TokensCacheCreation + session.TokensCacheRead,
                session.IsFinal);
        }).ToList();
    }

    private async Task<IReadOnlyList<WorkloadStageItem>> LoadStagesAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where session.UserId == userId && turn.StageId != null
                group turn by new { turn.ProjectId, turn.StageId }
                into grouped
                select new
                {
                    grouped.Key.ProjectId,
                    StageId = grouped.Key.StageId!.Value,
                    FirstActivityAt = grouped.Min(item => item.StartedAt),
                    LastActivityAt = grouped.Max(item => item.EndedAt),
                    ActiveSeconds = grouped.Sum(item => item.ActiveSeconds),
                    TokensTotal = grouped.Sum(item =>
                        item.TokensInput + item.TokensOutput
                        + item.TokensCacheCreation + item.TokensCacheRead),
                    Turns = grouped.Count(),
                })
            .OrderByDescending(item => item.LastActivityAt)
            .Take(50)
            .ToListAsync(cancellationToken);
        var stageIds = rows.Select(row => row.StageId).Distinct().ToArray();
        var stages = await LoadStageInfoAsync(stageIds, cancellationToken);

        return rows
            .Where(row => stages.ContainsKey(row.StageId))
            .Select(row =>
            {
                var stage = stages[row.StageId];
                return new WorkloadStageItem(
                    stage.ProjectId,
                    stage.ProjectKey,
                    stage.ProjectName,
                    stage.Id,
                    stage.Key,
                    stage.Title,
                    row.FirstActivityAt,
                    row.LastActivityAt,
                    WorkloadMath.Minutes(row.ActiveSeconds),
                    row.TokensTotal,
                    row.Turns);
            })
            .ToList();
    }

    private static WorkloadMember ToMember(UserAggregate aggregate) =>
        new(
            aggregate.User.Id,
            aggregate.User.UserName ?? "",
            aggregate.User.DisplayName,
            aggregate.Role,
            aggregate.User.TimeZone,
            aggregate.User.CapacityMinutesPerDay,
            aggregate.Presence,
            aggregate.Current,
            aggregate.LastActivityAt,
            aggregate.AgentLastSeenAt,
            aggregate.Today,
            aggregate.Totals,
            aggregate.Days);

    private static ManualTimeEntryItem ToManualItem(
        ManualTimeEntry entry,
        AppUser user,
        ProjectInfo? project,
        StageInfo? stage,
        Guid actorId,
        DateOnly actorToday,
        bool actorCanManage) =>
        new(
            entry.Id,
            entry.UserId,
            user.UserName ?? "",
            user.DisplayName,
            entry.ProjectId,
            project?.Key ?? "",
            project?.Name ?? "",
            entry.StageId,
            stage?.Key,
            stage?.Title,
            entry.WorkDate,
            entry.Minutes,
            entry.Category,
            entry.Note,
            WorkloadMath.CanEditManualEntry(
                entry.WorkDate, actorToday, actorId, entry.UserId, actorCanManage),
            entry.CreatedAt,
            entry.UpdatedAt);

    private static AbsenceItem ToAbsenceItem(
        Absence absence, AppUser user, Guid actorId, bool actorCanManage) =>
        new(
            absence.Id,
            absence.UserId,
            user.UserName ?? "",
            user.DisplayName,
            absence.FromDate,
            absence.ToDate,
            absence.Type,
            absence.MinutesPerDay,
            absence.Note,
            actorCanManage || actorId == absence.UserId,
            absence.CreatedAt,
            absence.UpdatedAt);

    private static Absence? FindAbsence(IReadOnlyList<Absence>? absences, DateOnly date) =>
        absences?.FirstOrDefault(absence => absence.FromDate <= date && absence.ToDate >= date);

    private sealed record ProjectInfo(Guid Id, string Key, string Name);

    private sealed record StageInfo(
        Guid Id, string Key, string Title, Guid ProjectId, string ProjectKey, string ProjectName);

    private sealed record UserAggregate(
        AppUser User,
        UserRole Role,
        WorkloadPresence Presence,
        WorkloadActivity? Current,
        DateTimeOffset? LastActivityAt,
        DateTimeOffset? AgentLastSeenAt,
        WorkloadDay Today,
        WorkloadTotals Totals,
        IReadOnlyList<WorkloadDay> Days,
        IReadOnlyList<ManualTimeEntryItem> ManualEntries,
        IReadOnlyList<AbsenceItem> Absences);
}
