using DevPlan.Api.Metrics;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>
/// Выборки проектов, стадий, фактов и unmapped. Факты считаются по ходам и коммитам, уже привязанным
/// к проекту/стадии; если привязки нет, карточка показывает «нет данных», а не нули плана.
/// </summary>
public sealed class ProjectQueries(
    DevPlanDbContext db, StagePlanQueries planQueries, PlanFactQueries planFactQueries)
{
    public async Task<IReadOnlyList<ProjectListItem>> ListProjectsAsync(
        ProjectStatus? status,
        Guid? ownerId,
        string? search,
        bool includeArchived,
        CancellationToken cancellationToken)
    {
        var query = db.Projects.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(p => p.Status == status);
        }
        else if (!includeArchived)
        {
            query = query.Where(p => p.Status == ProjectStatus.Active);
        }

        if (ownerId is not null)
        {
            query = query.Where(p => p.OwnerId == ownerId);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.Key, term) || EF.Functions.ILike(p.Name, term));
        }

        var projects = await query
            .OrderBy(p => p.Status)
            .ThenBy(p => p.Key)
            .ToListAsync(cancellationToken);
        var owners = await LoadUserNamesAsync(projects.Select(p => p.OwnerId), cancellationToken);
        var unmapped = await LoadUnmappedGroupsAsync(null, cancellationToken);
        var unmappedCounts = unmapped
            .Where(item => item.ProjectId is not null)
            .GroupBy(item => item.ProjectId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());

        var result = new List<ProjectListItem>(projects.Count);
        foreach (var project in projects)
        {
            var stages = await db.Stages.AsNoTracking()
                .Where(s => s.ProjectId == project.Id)
                .Select(s => new { s.Status, s.ArchivedAt })
                .ToListAsync(cancellationToken);
            var participants = await db.WorkSessions.AsNoTracking()
                .Where(s => s.ProjectId == project.Id)
                .Select(s => s.UserId)
                .Distinct()
                .CountAsync(cancellationToken);
            var lastSession = await db.WorkSessions.AsNoTracking()
                .Where(s => s.ProjectId == project.Id)
                .MaxAsync(s => (DateTimeOffset?)s.EndedAt, cancellationToken);
            var lastCommit = await db.Commits.AsNoTracking()
                .Where(c => c.ProjectId == project.Id)
                .MaxAsync(c => (DateTimeOffset?)c.CommittedAt, cancellationToken);

            result.Add(new ProjectListItem(
                project.Id,
                project.Key,
                project.Name,
                project.Status,
                project.OwnerId,
                project.OwnerId is { } ownerIdValue ? owners.GetValueOrDefault(ownerIdValue) : null,
                stages.Count(s => IsActive(s.Status, s.ArchivedAt)),
                stages.Count(s => s.ArchivedAt is null),
                participants,
                unmappedCounts.GetValueOrDefault(project.Id),
                Latest(lastSession, lastCommit),
                project.CreatedAt));
        }

        return result;
    }

    public async Task<ProjectDetail?> ProjectDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking()
            .Include(p => p.Repositories)
            .Include(p => p.Members)
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (project is null)
        {
            return null;
        }

        var owners = await LoadUserNamesAsync([project.OwnerId], cancellationToken);
        var memberIds = project.Members.Select(m => m.UserId).ToArray();
        var memberUsers = await db.Users.AsNoTracking()
            .Where(u => memberIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, cancellationToken);
        var stages = await ListStagesAsync(project.Id, includeArchived: true, cancellationToken);
        var planProgress = await planQueries.ProjectProgressAsync(project.Id, cancellationToken);
        var participants = await LoadProjectParticipantsAsync(project.Id, cancellationToken);
        var recentCommits = await LoadCommitsAsync(
            db.Commits.AsNoTracking().Where(c => c.ProjectId == project.Id), cancellationToken);
        var allUnmapped = await LoadUnmappedGroupsAsync(null, cancellationToken);
        var unmappedCount = allUnmapped.Count(item => item.ProjectId == project.Id);

        var turnStats = await db.WorkTurns.AsNoTracking()
            .Where(t => t.ProjectId == project.Id)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Turns = g.Count(),
                ActiveSeconds = g.Sum(t => t.ActiveSeconds),
                Tokens = g.Sum(t => t.TokensInput + t.TokensOutput + t.TokensCacheCreation + t.TokensCacheRead),
                LastTurn = g.Max(t => (DateTimeOffset?)t.EndedAt),
            })
            .SingleOrDefaultAsync(cancellationToken);
        var models = await LoadModelsAsync(
            db.WorkTurns.AsNoTracking().Where(t => t.ProjectId == project.Id), cancellationToken);
        var sessions = await db.WorkSessions.AsNoTracking()
            .CountAsync(s => s.ProjectId == project.Id, cancellationToken);
        var commits = await db.Commits.AsNoTracking()
            .CountAsync(c => c.ProjectId == project.Id, cancellationToken);
        var lastCommit = await db.Commits.AsNoTracking()
            .Where(c => c.ProjectId == project.Id)
            .MaxAsync(c => (DateTimeOffset?)c.CommittedAt, cancellationToken);

        return new ProjectDetail(
            project.Id,
            project.Key,
            project.Name,
            project.Description,
            project.Status,
            project.OwnerId,
            project.OwnerId is { } ownerIdValue ? owners.GetValueOrDefault(ownerIdValue) : null,
            project.StartDate,
            project.DueDate,
            project.CreatedAt,
            project.UpdatedAt,
            project.ArchivedAt,
            project.ArchiveReason,
            new ProjectFacts(
                stages.Count(s => s.ArchivedAt is null && IsActive(s.Status, s.ArchivedAt)),
                stages.Count(s => s.ArchivedAt is null),
                participants.Count,
                sessions,
                turnStats?.Turns ?? 0,
                turnStats?.Tokens ?? 0,
                turnStats?.ActiveSeconds ?? 0,
                commits,
                unmappedCount,
                Latest(turnStats?.LastTurn, lastCommit)),
            models,
            project.Repositories
                .OrderBy(r => r.Url)
                .Select(r => new ProjectRepositoryItem(
                    r.Id, r.Provider, r.Url, r.DefaultBranch, r.StagePattern, r.FixPattern))
                .ToList(),
            project.Members
                .OrderBy(m => m.UserId)
                .Select(m =>
                {
                    memberUsers.TryGetValue(m.UserId, out var user);
                    return new ProjectMemberItem(
                        m.UserId, user?.UserName ?? "", user?.DisplayName ?? "", m.Role);
                })
                .ToList(),
            participants,
            stages,
            recentCommits.Take(15).ToList(),
            planProgress);
    }

    public async Task<IReadOnlyList<StageListItem>> ListStagesAsync(
        Guid? projectId,
        bool includeArchived,
        CancellationToken cancellationToken)
    {
        var query =
            from stage in db.Stages.AsNoTracking()
            join project in db.Projects.AsNoTracking() on stage.ProjectId equals project.Id
            select new { stage, project };
        if (projectId is not null)
        {
            query = query.Where(x => x.stage.ProjectId == projectId);
        }

        if (!includeArchived)
        {
            query = query.Where(x => x.stage.ArchivedAt == null);
        }

        var rows = await query
            .OrderBy(x => x.project.Key)
            .ThenBy(x => x.stage.Number)
            .ThenBy(x => x.stage.Key)
            .ToListAsync(cancellationToken);
        var stageIds = rows.Select(x => x.stage.Id).ToArray();
        var turnStats = await db.WorkTurns.AsNoTracking()
            .Where(t => t.StageId != null && stageIds.Contains(t.StageId.Value))
            .GroupBy(t => t.StageId!.Value)
            .Select(g => new
            {
                StageId = g.Key,
                Turns = g.Count(),
                ActiveSeconds = g.Sum(t => t.ActiveSeconds),
                Tokens = g.Sum(t => t.TokensInput + t.TokensOutput + t.TokensCacheCreation + t.TokensCacheRead),
                LastTurn = g.Max(t => (DateTimeOffset?)t.EndedAt),
            })
            .ToDictionaryAsync(x => x.StageId, cancellationToken);
        var commitStats = await db.Commits.AsNoTracking()
            .Where(c => c.StageId != null && stageIds.Contains(c.StageId.Value))
            .GroupBy(c => c.StageId!.Value)
            .Select(g => new { StageId = g.Key, Count = g.Count(), Last = g.Max(c => (DateTimeOffset?)c.CommittedAt) })
            .ToDictionaryAsync(x => x.StageId, cancellationToken);
        var owners = await LoadUserNamesAsync(rows.Select(x => x.stage.OwnerId), cancellationToken);
        var planSummaries = await planQueries.SummariesForStagesAsync(stageIds, cancellationToken);

        return rows.Select(x =>
        {
            turnStats.TryGetValue(x.stage.Id, out var turns);
            commitStats.TryGetValue(x.stage.Id, out var commit);
            planSummaries.TryGetValue(x.stage.Id, out var plans);
            return new StageListItem(
                x.stage.Id,
                x.stage.ProjectId,
                x.project.Key,
                x.project.Name,
                x.stage.Key,
                x.stage.Number,
                x.stage.Title,
                x.stage.Status,
                x.stage.Branch,
                x.stage.OwnerId,
                x.stage.OwnerId is { } ownerId ? owners.GetValueOrDefault(ownerId) : null,
                x.stage.PlannedStart,
                x.stage.PlannedEnd,
                x.stage.ActualStart,
                x.stage.ActualEnd,
                x.stage.ArchivedAt,
                x.stage.ArchiveReason,
                turns?.Turns ?? 0,
                turns?.ActiveSeconds ?? 0,
                turns?.Tokens ?? 0,
                commit?.Count ?? 0,
                Latest(turns?.LastTurn, commit?.Last),
                plans?.Active,
                plans?.Latest);
        }).ToList();
    }

    public async Task<StageDetail?> StageDetailAsync(
        Guid id,
        CancellationToken cancellationToken,
        Guid? userId = null,
        bool canManagePlans = false,
        bool canParticipate = true)
    {
        var row = await (
                from stage in db.Stages.AsNoTracking()
                join project in db.Projects.AsNoTracking() on stage.ProjectId equals project.Id
                where stage.Id == id
                select new { stage, project })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var owners = await LoadUserNamesAsync([row.stage.OwnerId], cancellationToken);
        var turnStats = await db.WorkTurns.AsNoTracking()
            .Where(t => t.StageId == id)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Turns = g.Count(),
                ActiveSeconds = g.Sum(t => t.ActiveSeconds),
                WaitSeconds = g.Sum(t => t.WaitSeconds + t.WaitBeforeSeconds),
                BreakSeconds = g.Sum(t => t.BreakSeconds + t.BreakBeforeSeconds),
                Input = g.Sum(t => t.TokensInput),
                Output = g.Sum(t => t.TokensOutput),
                CacheCreation = g.Sum(t => t.TokensCacheCreation),
                CacheRead = g.Sum(t => t.TokensCacheRead),
                LastTurn = g.Max(t => (DateTimeOffset?)t.EndedAt),
            })
            .SingleOrDefaultAsync(cancellationToken);
        var models = await LoadModelsAsync(
            db.WorkTurns.AsNoTracking().Where(t => t.StageId == id), cancellationToken);
        var sessions = await db.WorkTurns.AsNoTracking()
            .Where(t => t.StageId == id)
            .Select(t => t.SessionId)
            .Distinct()
            .CountAsync(cancellationToken);
        var participants = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                join user in db.Users.AsNoTracking() on session.UserId equals user.Id
                where turn.StageId == id
                select new { user.Id, user.UserName, user.DisplayName })
            .Distinct()
            .ToListAsync(cancellationToken);
        var commits = await LoadCommitsAsync(
            db.Commits.AsNoTracking().Where(c => c.StageId == id).OrderByDescending(c => c.CommittedAt),
            cancellationToken);
        var lastCommit = commits.Count > 0 ? commits.Max(c => c.CommittedAt) : (DateTimeOffset?)null;
        var histories = await db.StageStatusHistory.AsNoTracking()
            .Where(h => h.StageId == id)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync(cancellationToken);
        var changedBy = await LoadUserNamesAsync(histories.Select(h => h.ChangedBy), cancellationToken);
        var activePlan = await planQueries.ActiveForStageAsync(id, cancellationToken);
        var planSummaries = await planQueries.SummariesForStagesAsync([id], cancellationToken);
        var canUpdateSteps = await planQueries.CanUpdateStepsAsync(
            id, userId, canManagePlans, canParticipate, cancellationToken);
        var planFact = await planFactQueries.RowForStageAsync(id, cancellationToken);
        var forecastHistory = await planFactQueries.HistoryAsync(id, 10, cancellationToken);

        var tokensInput = turnStats?.Input ?? 0;
        var tokensOutput = turnStats?.Output ?? 0;
        var tokensCacheCreation = turnStats?.CacheCreation ?? 0;
        var tokensCacheRead = turnStats?.CacheRead ?? 0;

        return new StageDetail(
            row.stage.Id,
            row.stage.ProjectId,
            row.project.Key,
            row.project.Name,
            row.stage.Key,
            row.stage.Number,
            row.stage.Title,
            row.stage.Status,
            row.stage.Branch,
            row.stage.OwnerId,
            row.stage.OwnerId is { } ownerId ? owners.GetValueOrDefault(ownerId) : null,
            row.stage.PlannedStart,
            row.stage.PlannedEnd,
            row.stage.ActualStart,
            row.stage.ActualEnd,
            row.stage.CreatedAt,
            row.stage.UpdatedAt,
            row.stage.ArchivedAt,
            row.stage.ArchiveReason,
            new StageFacts(
                sessions,
                turnStats?.Turns ?? 0,
                turnStats?.ActiveSeconds ?? 0,
                turnStats?.WaitSeconds ?? 0,
                turnStats?.BreakSeconds ?? 0,
                tokensInput,
                tokensOutput,
                tokensCacheCreation,
                tokensCacheRead,
                tokensInput + tokensOutput + tokensCacheCreation + tokensCacheRead,
                commits.Count,
                Latest(turnStats?.LastTurn, lastCommit)),
            models,
            participants.Select(p => new StageParticipant(p.Id, p.UserName ?? "", p.DisplayName)).ToList(),
            commits,
            histories.Select(h => new StageHistoryItem(
                h.Id,
                h.FromStatus,
                h.ToStatus,
                h.ChangedBy,
                h.ChangedBy is { } actor ? changedBy.GetValueOrDefault(actor) : null,
                h.ChangedAt,
                h.Reason)).ToList(),
            activePlan,
            planSummaries.GetValueOrDefault(id)?.Latest,
            canUpdateSteps,
            planFact,
            forecastHistory);
    }

    public async Task<IReadOnlyList<UnmappedItem>> UnmappedAsync(CancellationToken cancellationToken)
    {
        var groups = await LoadUnmappedGroupsAsync(null, cancellationToken);
        var projectIds = groups.Where(g => g.ProjectId is not null).Select(g => g.ProjectId!.Value).Distinct().ToArray();
        var projects = await db.Projects.AsNoTracking()
            .Where(p => projectIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var userIds = groups.SelectMany(g => g.UserIds).Distinct().ToArray();
        var users = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        return groups
            .OrderByDescending(g => g.LastSeenAt)
            .Select(g =>
            {
                Project? project = null;
                if (g.ProjectId is { } projectId)
                {
                    projects.TryGetValue(projectId, out project);
                }

                return new UnmappedItem(
                    g.RepositoryUrl,
                    g.Branch,
                    g.ProjectId,
                    project?.Key,
                    project?.Name,
                    g.Turns,
                    g.Tokens,
                    g.ActiveSeconds,
                    g.UserIds
                        .Where(users.ContainsKey)
                        .Select(id => new ProjectParticipant(
                            id, users[id].UserName ?? "", users[id].DisplayName))
                        .OrderBy(p => p.DisplayName)
                        .ToList(),
                    g.FirstSeenAt,
                    g.LastSeenAt);
            })
            .ToList();
    }

    public async Task<(int Projects, int Stages, int Unmapped)> DashboardCountsAsync(CancellationToken cancellationToken)
    {
        var projects = await db.Projects.AsNoTracking()
            .CountAsync(p => p.Status == ProjectStatus.Active, cancellationToken);
        var stages = await db.Stages.AsNoTracking()
            .CountAsync(
                s => s.ArchivedAt == null
                     && s.Status != StageStatus.Closed
                     && s.Status != StageStatus.PartiallyClosed
                     && s.Status != StageStatus.Cancelled,
                cancellationToken);
        var unmapped = (await LoadUnmappedGroupsAsync(null, cancellationToken)).Count;
        return (projects, stages, unmapped);
    }

    private async Task<IReadOnlyList<UnmappedGroup>> LoadUnmappedGroupsAsync(
        Guid? projectId, CancellationToken cancellationToken)
    {
        var rows = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where turn.StageId == null && (projectId == null || turn.ProjectId == projectId)
                group turn by new
                {
                    session.RepositoryUrl,
                    session.RepositoryKey,
                    Branch = turn.Branch ?? "",
                    turn.ProjectId,
                }
                into g
                select new
                {
                    g.Key.RepositoryUrl,
                    g.Key.RepositoryKey,
                    g.Key.Branch,
                    g.Key.ProjectId,
                    Turns = g.Count(),
                    Tokens = g.Sum(t => t.TokensInput + t.TokensOutput + t.TokensCacheCreation + t.TokensCacheRead),
                    ActiveSeconds = g.Sum(t => t.ActiveSeconds),
                    FirstSeenAt = g.Min(t => t.StartedAt),
                    LastSeenAt = g.Max(t => t.EndedAt),
                })
            .ToListAsync(cancellationToken);
        var userRows = await (
                from turn in db.WorkTurns.AsNoTracking()
                join session in db.WorkSessions.AsNoTracking() on turn.SessionId equals session.Id
                where turn.StageId == null && (projectId == null || turn.ProjectId == projectId)
                select new
                {
                    session.RepositoryUrl,
                    session.RepositoryKey,
                    Branch = turn.Branch ?? "",
                    turn.ProjectId,
                    session.UserId,
                })
            .Distinct()
            .ToListAsync(cancellationToken);
        var ignored = await db.StageBranchMappings.AsNoTracking()
            .Where(m => m.StageId == null)
            .Select(m => new { m.RepositoryKey, m.Branch })
            .ToListAsync(cancellationToken);
        var ignoredSet = ignored.Select(m => (m.RepositoryKey, m.Branch)).ToHashSet();
        var usersByGroup = userRows
            .GroupBy(row => (row.RepositoryKey, row.Branch, row.ProjectId))
            .ToDictionary(group => group.Key, group => group.Select(row => row.UserId).Distinct().ToList());

        return rows
            .Where(row => !ignoredSet.Contains((row.RepositoryKey, row.Branch)))
            .Select(row =>
            {
                usersByGroup.TryGetValue((row.RepositoryKey, row.Branch, row.ProjectId), out var users);
                return new UnmappedGroup(
                    row.RepositoryUrl,
                    row.Branch,
                    row.ProjectId,
                    row.Turns,
                    row.Tokens,
                    row.ActiveSeconds,
                    users ?? [],
                    row.FirstSeenAt,
                    row.LastSeenAt);
            })
            .ToList();
    }

    private async Task<IReadOnlyList<CommitListItem>> LoadCommitsAsync(
        IQueryable<Commit> query, CancellationToken cancellationToken)
    {
        var rows = await query
            .Take(100)
            .Join(db.Users.AsNoTracking(), c => c.UserId, u => u.Id, (c, u) => new { c, u })
            .ToListAsync(cancellationToken);
        var stageIds = rows.Where(x => x.c.StageId is not null).Select(x => x.c.StageId!.Value).Distinct().ToArray();
        var stageKeys = await db.Stages.AsNoTracking()
            .Where(s => stageIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Key, cancellationToken);
        return rows.Select(x => new CommitListItem(
            x.c.Id,
            x.c.ProjectId,
            x.c.StageId,
            x.c.StageId is { } stageId ? stageKeys.GetValueOrDefault(stageId) : null,
            x.c.Sha,
            x.c.Sha.Length > 7 ? x.c.Sha[..7] : x.c.Sha,
            x.c.Branch,
            x.c.CommittedAt,
            x.c.AuthorEmail,
            x.c.Subject,
            x.c.FilesChanged,
            x.c.Insertions,
            x.c.Deletions,
            x.u.Id,
            x.u.UserName ?? "",
            x.u.DisplayName)).ToList();
    }

    private static async Task<IReadOnlyList<ModelTokenUsage>> LoadModelsAsync(
        IQueryable<WorkTurn> turns, CancellationToken cancellationToken)
    {
        var rows = await turns
            .GroupBy(t => t.Model)
            .Select(g => new
            {
                Model = g.Key,
                Sessions = g.Select(t => t.SessionId).Distinct().Count(),
                Turns = g.Count(),
                Input = g.Sum(t => t.TokensInput),
                Output = g.Sum(t => t.TokensOutput),
                CacheCreation = g.Sum(t => t.TokensCacheCreation),
                CacheRead = g.Sum(t => t.TokensCacheRead),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new ModelTokenUsage(
                row.Model,
                row.Sessions,
                row.Turns,
                row.Input,
                row.Output,
                row.CacheCreation,
                row.CacheRead,
                row.Input + row.Output + row.CacheCreation + row.CacheRead))
            .OrderByDescending(row => row.TokensTotal)
            .ThenBy(row => row.Model, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<IReadOnlyList<ProjectParticipant>> LoadProjectParticipantsAsync(
        Guid projectId, CancellationToken cancellationToken) =>
        await (
                from session in db.WorkSessions.AsNoTracking()
                join user in db.Users.AsNoTracking() on session.UserId equals user.Id
                where session.ProjectId == projectId
                select new { user.Id, user.UserName, user.DisplayName })
            .Distinct()
            .Select(x => new ProjectParticipant(x.Id, x.UserName ?? "", x.DisplayName))
            .ToListAsync(cancellationToken);

    private async Task<Dictionary<Guid, string>> LoadUserNamesAsync(
        IEnumerable<Guid?> ids, CancellationToken cancellationToken)
    {
        var values = ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToArray();
        return await db.Users.AsNoTracking()
            .Where(u => values.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName.Length > 0 ? u.DisplayName : u.UserName ?? "", cancellationToken);
    }

    private static bool IsActive(StageStatus status, DateTimeOffset? archivedAt) =>
        archivedAt is null
        && status != StageStatus.Closed
        && status != StageStatus.PartiallyClosed
        && status != StageStatus.Cancelled;

    private static DateTimeOffset? Latest(DateTimeOffset? left, DateTimeOffset? right) =>
        left is null ? right : right is null ? left : left > right ? left : right;

    private sealed record UnmappedGroup(
        string RepositoryUrl,
        string Branch,
        Guid? ProjectId,
        int Turns,
        long Tokens,
        double ActiveSeconds,
        IReadOnlyList<Guid> UserIds,
        DateTimeOffset FirstSeenAt,
        DateTimeOffset LastSeenAt);
}
