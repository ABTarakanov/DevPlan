using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>Чтение версий плана, шагов и прогресса. Процент отсутствует, если шагов нет.</summary>
public sealed class StagePlanQueries(DevPlanDbContext db)
{
    public async Task<IReadOnlyList<StagePlanDetail>> ListForStageAsync(
        Guid stageId, CancellationToken cancellationToken)
    {
        var plans = await db.StagePlans.AsNoTracking()
            .Include(p => p.Steps)
            .Where(p => p.StageId == stageId)
            .OrderByDescending(p => p.Version)
            .ToListAsync(cancellationToken);
        var baselineId = await BaselineIdAsync(stageId, cancellationToken);
        var users = await LoadUserNamesAsync(CollectUserIds(plans), cancellationToken);
        return plans.Select(plan => ToDetail(plan, baselineId, users)).ToList();
    }

    public async Task<StagePlanDetail?> ActiveForStageAsync(
        Guid stageId, CancellationToken cancellationToken)
    {
        var plan = await db.StagePlans.AsNoTracking()
            .Include(p => p.Steps)
            .SingleOrDefaultAsync(p => p.StageId == stageId && p.Status == StagePlanStatus.Active, cancellationToken);
        return plan is null ? null : await ToDetailAsync(plan, cancellationToken);
    }

    public async Task<StagePlanDetail?> DetailAsync(Guid planId, CancellationToken cancellationToken)
    {
        var plan = await db.StagePlans.AsNoTracking()
            .Include(p => p.Steps)
            .SingleOrDefaultAsync(p => p.Id == planId, cancellationToken);
        return plan is null ? null : await ToDetailAsync(plan, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, StagePlanSummaries>> SummariesForStagesAsync(
        IReadOnlyCollection<Guid> stageIds, CancellationToken cancellationToken)
    {
        if (stageIds.Count == 0)
        {
            return new Dictionary<Guid, StagePlanSummaries>();
        }

        var plans = await db.StagePlans.AsNoTracking()
            .Include(p => p.Steps)
            .Where(p => stageIds.Contains(p.StageId))
            .OrderBy(p => p.StageId)
            .ThenByDescending(p => p.Version)
            .ToListAsync(cancellationToken);
        var baselineIds = plans
            .Where(p => p.ApprovedAt is not null)
            .GroupBy(p => p.StageId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(p => p.ApprovedAt).ThenBy(p => p.Version).First().Id);

        return plans
            .GroupBy(p => p.StageId)
            .ToDictionary(
                group => group.Key,
                group => new StagePlanSummaries(
                    group.SingleOrDefault(p => p.Status == StagePlanStatus.Active) is { } active
                        ? ToSummary(active, baselineIds.GetValueOrDefault(active.StageId))
                        : null,
                    ToSummary(group.First(), baselineIds.GetValueOrDefault(group.Key))));
    }

    public async Task<PlanProgressSummary?> ProjectProgressAsync(
        Guid projectId, CancellationToken cancellationToken)
    {
        var stageIds = await db.Stages.AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
        var summaries = await SummariesForStagesAsync(stageIds, cancellationToken);
        var active = summaries.Values.Select(value => value.Active).Where(plan => plan is not null).ToList();
        var totalSteps = active.Sum(plan => plan!.TotalSteps);
        var completedSteps = active.Sum(plan => plan!.CompletedSteps);
        return new PlanProgressSummary(
            stageIds.Count,
            active.Count,
            totalSteps,
            completedSteps,
            Progress(totalSteps, completedSteps));
    }

    public async Task<bool> CanUpdateStepsAsync(
        Guid stageId,
        Guid? userId,
        bool canManagePlans,
        bool canParticipate,
        CancellationToken cancellationToken)
    {
        if (canManagePlans)
        {
            return true;
        }

        if (!canParticipate || userId is null)
        {
            return false;
        }

        var projectId = await db.Stages.AsNoTracking()
            .Where(s => s.Id == stageId)
            .Select(s => s.ProjectId)
            .SingleOrDefaultAsync(cancellationToken);
        if (projectId == Guid.Empty)
        {
            return false;
        }

        if (await db.ProjectMembers.AnyAsync(
                m => m.ProjectId == projectId && m.UserId == userId.Value, cancellationToken))
        {
            return true;
        }

        var activePlanId = await db.StagePlans.AsNoTracking()
            .Where(p => p.StageId == stageId && p.Status == StagePlanStatus.Active)
            .Select(p => p.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (activePlanId != Guid.Empty && await db.StageSteps.AnyAsync(
                step => step.PlanId == activePlanId && step.AssigneeId == userId.Value,
                cancellationToken))
        {
            return true;
        }

        return await db.WorkTurns.AnyAsync(
            turn => turn.StageId == stageId
                   && db.WorkSessions.Any(session => session.Id == turn.SessionId && session.UserId == userId.Value),
            cancellationToken);
    }

    private async Task<StagePlanDetail?> ToDetailAsync(StagePlan plan, CancellationToken cancellationToken)
    {
        var baselineId = await BaselineIdAsync(plan.StageId, cancellationToken);
        var users = await LoadUserNamesAsync(CollectUserIds([plan]), cancellationToken);
        return ToDetail(plan, baselineId, users);
    }

    private async Task<Guid?> BaselineIdAsync(Guid stageId, CancellationToken cancellationToken) =>
        await db.StagePlans.AsNoTracking()
            .Where(p => p.StageId == stageId && p.ApprovedAt != null)
            .OrderBy(p => p.ApprovedAt)
            .ThenBy(p => p.Version)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private static StagePlanDetail ToDetail(
        StagePlan plan,
        Guid? baselineId,
        IReadOnlyDictionary<Guid, string> users) =>
        new(
            plan.Id,
            plan.StageId,
            plan.Version,
            plan.Status,
            plan.DueDate,
            plan.PlannedTokens,
            plan.PlannedTokensBasis,
            plan.PlannedActiveHours,
            plan.PlannedPeopleHours,
            plan.PlannedCalendarDays,
            plan.Id == baselineId,
            plan.Steps.Count,
            plan.Steps.Count(step => step.Status == StageStepStatus.Done),
            Progress(plan.Steps.Count, plan.Steps.Count(step => step.Status == StageStepStatus.Done)),
            plan.Note,
            plan.ChangeReason,
            plan.SourcePlanId,
            plan.CreatedBy,
            plan.CreatedBy is { } createdBy ? users.GetValueOrDefault(createdBy) : null,
            plan.CreatedAt,
            plan.ApprovedBy,
            plan.ApprovedBy is { } approvedBy ? users.GetValueOrDefault(approvedBy) : null,
            plan.ApprovedAt,
            plan.ArchivedAt,
            plan.ArchiveReason,
            plan.Steps
                .OrderBy(step => step.Seq)
                .Select(step => new StageStepDetail(
                    step.Id,
                    step.PlanId,
                    step.Seq,
                    step.Title,
                    step.EstimateTokens,
                    step.EstimateHours,
                    step.AssigneeId,
                    step.AssigneeId is { } assigneeId ? users.GetValueOrDefault(assigneeId) : null,
                    step.Status,
                    step.CompletedAt,
                    step.CompletedBy,
                    step.CompletedBy is { } completedBy ? users.GetValueOrDefault(completedBy) : null))
                .ToList());

    private static StagePlanSummary ToSummary(StagePlan plan, Guid? baselineId)
    {
        var completed = plan.Steps.Count(step => step.Status == StageStepStatus.Done);
        return new StagePlanSummary(
            plan.Id,
            plan.Version,
            plan.Status,
            plan.DueDate,
            plan.PlannedTokens,
            plan.PlannedTokensBasis,
            plan.PlannedActiveHours,
            plan.PlannedPeopleHours,
            plan.PlannedCalendarDays,
            plan.Id == baselineId,
            plan.Steps.Count,
            completed,
            Progress(plan.Steps.Count, completed));
    }

    private static decimal? Progress(int total, int completed) =>
        total == 0 ? null : Math.Round((decimal)completed / total * 100, 2);

    private static IEnumerable<Guid?> CollectUserIds(IEnumerable<StagePlan> plans)
    {
        foreach (var plan in plans)
        {
            yield return plan.CreatedBy;
            yield return plan.ApprovedBy;
            foreach (var step in plan.Steps)
            {
                yield return step.AssigneeId;
                yield return step.CompletedBy;
            }
        }
    }

    private async Task<IReadOnlyDictionary<Guid, string>> LoadUserNamesAsync(
        IEnumerable<Guid?> ids, CancellationToken cancellationToken)
    {
        var values = ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToArray();
        return await db.Users.AsNoTracking()
            .Where(user => values.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.DisplayName.Length > 0 ? user.DisplayName : user.UserName ?? "",
                cancellationToken);
    }
}

public sealed record StagePlanSummaries(StagePlanSummary? Active, StagePlanSummary Latest);
