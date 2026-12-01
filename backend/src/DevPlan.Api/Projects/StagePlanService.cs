using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DevPlan.Api.Projects;

/// <summary>
/// Команды планов. Создание и утверждение выполняются под транзакционной блокировкой стадии;
/// активный план сначала архивируется, затем включается новый — частичный уникальный индекс не нарушается.
/// </summary>
public sealed class StagePlanService(
    DevPlanDbContext db,
    StagePlanQueries queries,
    TimeProvider clock)
{
    public async Task<StagePlanDetail> CreateAsync(
        Guid stageId,
        CreateStagePlanRequest request,
        Guid actorId,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await DatabaseLocks.LockAsync(db, $"stage-plan:{stageId}", cancellationToken);

            var stage = await db.Stages.SingleOrDefaultAsync(s => s.Id == stageId, cancellationToken);
            if (stage is null)
            {
                throw new ProjectOperationException(StatusCodes.Status404NotFound, "Стадия не найдена.");
            }

            if (stage.ArchivedAt is not null)
            {
                throw new ProjectOperationException(
                    StatusCodes.Status400BadRequest, "Стадия в архиве: сначала верните её из архива.");
            }

            var key = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
            if (key is not null)
            {
                var existing = await db.StagePlans.AsNoTracking()
                    .Where(p => p.StageId == stageId && p.CreatedBy == actorId && p.IdempotencyKey == key)
                    .Select(p => p.Id)
                    .SingleOrDefaultAsync(cancellationToken);
                if (existing != Guid.Empty)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return await queries.DetailAsync(existing, cancellationToken)
                           ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
                }
            }

            StagePlan? source = null;
            if (request.SourcePlanId is { } sourceId)
            {
                source = await db.StagePlans.AsNoTracking()
                    .Include(p => p.Steps)
                    .SingleOrDefaultAsync(p => p.Id == sourceId, cancellationToken);
                if (source is null)
                {
                    throw new ProjectOperationException(StatusCodes.Status400BadRequest, "Исходный план не найден.");
                }

                var sourceProjectId = await db.Stages.AsNoTracking()
                    .Where(s => s.Id == source.StageId)
                    .Select(s => s.ProjectId)
                    .SingleAsync(cancellationToken);
                if (sourceProjectId != stage.ProjectId)
                {
                    throw new ProjectOperationException(
                        StatusCodes.Status400BadRequest, "Копировать план можно только внутри одного проекта.");
                }
            }

            var inputSteps = source is null ? request.Steps ?? [] : [];
            var assigneeIds = (source is null
                    ? inputSteps.Select(step => step.AssigneeId)
                    : source.Steps.Select(step => step.AssigneeId))
                .Where(id => id is not null)
                .Select(id => id!.Value)
                .Distinct()
                .ToArray();
            if (assigneeIds.Length > 0)
            {
                var found = await db.Users.CountAsync(user => assigneeIds.Contains(user.Id), cancellationToken);
                if (found != assigneeIds.Length)
                {
                    throw new ProjectOperationException(
                        StatusCodes.Status400BadRequest, "Ответственный шага не найден.");
                }
            }

            var version = await db.StagePlans.AsNoTracking()
                .Where(p => p.StageId == stageId)
                .Select(p => (int?)p.Version)
                .MaxAsync(cancellationToken) ?? 0;
            var now = clock.GetUtcNow();
            var plan = new StagePlan
            {
                Id = Guid.CreateVersion7(now),
                StageId = stageId,
                Version = version + 1,
                Status = StagePlanStatus.Draft,
                DueDate = source?.DueDate ?? request.DueDate,
                PlannedTokens = source?.PlannedTokens ?? request.PlannedTokens,
                PlannedTokensBasis = source?.PlannedTokensBasis ?? request.PlannedTokensBasis,
                PlannedActiveHours = source?.PlannedActiveHours ?? request.PlannedActiveHours,
                PlannedPeopleHours = source?.PlannedPeopleHours ?? request.PlannedPeopleHours,
                PlannedCalendarDays = source?.PlannedCalendarDays ?? request.PlannedCalendarDays,
                Note = source?.Note ?? Clean(request.Note),
                SourcePlanId = source?.Id,
                CreatedBy = actorId,
                CreatedAt = now,
                IdempotencyKey = key,
            };

            if (source is not null)
            {
                var seq = 0;
                foreach (var step in source.Steps.OrderBy(item => item.Seq))
                {
                    plan.Steps.Add(NewStep(plan.Id, ++seq, step.Title, step.EstimateTokens, step.EstimateHours, step.AssigneeId, now));
                }
            }
            else
            {
                var seq = 0;
                foreach (var step in inputSteps)
                {
                    plan.Steps.Add(NewStep(
                        plan.Id,
                        ++seq,
                        step.Title.Trim(),
                        step.EstimateTokens,
                        step.EstimateHours,
                        step.AssigneeId,
                        now));
                }
            }

            db.StagePlans.Add(plan);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await queries.DetailAsync(plan.Id, cancellationToken)
                   ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new ProjectOperationException(
                StatusCodes.Status409Conflict, "Версия плана уже создана. Обновите страницу и повторите.");
        }
    }

    /// <summary>
    /// Полная замена черновика: поля и шаги. Версия и автор не меняются, история шагов
    /// начинается заново — утверждённые и архивные версии этот метод не трогает.
    /// </summary>
    public async Task<StagePlanDetail> UpdateDraftAsync(
        Guid planId,
        UpdateStagePlanRequest request,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var stageId = await db.StagePlans.AsNoTracking()
            .Where(p => p.Id == planId)
            .Select(p => p.StageId)
            .SingleOrDefaultAsync(cancellationToken);
        if (stageId == Guid.Empty)
        {
            throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
        }

        await DatabaseLocks.LockAsync(db, $"stage-plan:{stageId}", cancellationToken);
        var plan = await db.StagePlans
            .SingleOrDefaultAsync(p => p.Id == planId, cancellationToken);
        if (plan is null)
        {
            throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
        }

        if (plan.Status != StagePlanStatus.Draft)
        {
            throw new ProjectOperationException(
                StatusCodes.Status409Conflict, "Редактировать можно только черновик плана.");
        }

        var stage = await db.Stages.SingleAsync(s => s.Id == plan.StageId, cancellationToken);
        if (stage.ArchivedAt is not null)
        {
            throw new ProjectOperationException(
                StatusCodes.Status400BadRequest, "Стадия в архиве: сначала верните её из архива.");
        }

        var steps = request.Steps ?? [];
        var assigneeIds = steps
            .Select(step => step.AssigneeId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        if (assigneeIds.Length > 0)
        {
            var found = await db.Users.CountAsync(user => assigneeIds.Contains(user.Id), cancellationToken);
            if (found != assigneeIds.Length)
            {
                throw new ProjectOperationException(
                    StatusCodes.Status400BadRequest, "Ответственный шага не найден.");
            }
        }

        plan.DueDate = request.DueDate;
        plan.PlannedTokens = request.PlannedTokens;
        plan.PlannedTokensBasis = request.PlannedTokensBasis;
        plan.PlannedActiveHours = request.PlannedActiveHours;
        plan.PlannedPeopleHours = request.PlannedPeopleHours;
        plan.PlannedCalendarDays = request.PlannedCalendarDays;
        plan.Note = Clean(request.Note);

        // Старые шаги удаляем отдельной командой: вставка нового шага с тем же номером
        // не должна пересекаться с ещё не удалённой строкой уникального индекса (plan_id, seq).
        await db.StageSteps
            .Where(step => step.PlanId == plan.Id)
            .ExecuteDeleteAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var seq = 0;
        foreach (var step in steps)
        {
            db.StageSteps.Add(NewStep(
                plan.Id,
                ++seq,
                step.Title.Trim(),
                step.EstimateTokens,
                step.EstimateHours,
                step.AssigneeId,
                now));
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await queries.DetailAsync(plan.Id, cancellationToken)
               ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
    }

    public async Task<StagePlanDetail> ActivateAsync(
        Guid planId,
        ActivateStagePlanRequest request,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var stageId = await db.StagePlans.AsNoTracking()
                .Where(p => p.Id == planId)
                .Select(p => p.StageId)
                .SingleOrDefaultAsync(cancellationToken);
            if (stageId == Guid.Empty)
            {
                throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
            }

            await DatabaseLocks.LockAsync(db, $"stage-plan:{stageId}", cancellationToken);
            var plan = await db.StagePlans.SingleOrDefaultAsync(p => p.Id == planId, cancellationToken);
            if (plan is null)
            {
                throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
            }

            var stage = await db.Stages.SingleAsync(s => s.Id == plan.StageId, cancellationToken);
            if (stage.ArchivedAt is not null)
            {
                throw new ProjectOperationException(
                    StatusCodes.Status400BadRequest, "Стадия в архиве: сначала верните её из архива.");
            }

            if (plan.Status == StagePlanStatus.Active)
            {
                await transaction.CommitAsync(cancellationToken);
                return await queries.DetailAsync(planId, cancellationToken)
                       ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
            }

            if (plan.Status != StagePlanStatus.Draft)
            {
                throw new ProjectOperationException(
                    StatusCodes.Status409Conflict, "Утвердить можно только черновик плана.");
            }

            var current = await db.StagePlans.SingleOrDefaultAsync(
                p => p.StageId == plan.StageId && p.Status == StagePlanStatus.Active,
                cancellationToken);
            var reason = Clean(request.Reason);
            if (current is not null && reason is null)
            {
                throw new ProjectOperationException(
                    StatusCodes.Status400BadRequest, "При замене активного плана обязательно укажите причину.");
            }

            var now = clock.GetUtcNow();
            if (current is not null)
            {
                current.Status = StagePlanStatus.Archived;
                current.ArchivedAt = now;
                current.ArchivedBy = actorId;
                current.ArchiveReason = reason;
                // Сначала освобождаем частичный уникальный индекс, затем включаем новую версию.
                await db.SaveChangesAsync(cancellationToken);
            }

            plan.Status = StagePlanStatus.Active;
            plan.ApprovedBy = actorId;
            plan.ApprovedAt = now;
            plan.ChangeReason = reason;
            stage.CurrentPlanId = plan.Id;
            stage.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await queries.DetailAsync(planId, cancellationToken)
                   ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new ProjectOperationException(
                StatusCodes.Status409Conflict, "У стадии уже есть активный план. Обновите страницу.");
        }
    }

    public async Task<StagePlanDetail> UpdateStepAsync(
        Guid stepId,
        UpdateStageStepRequest request,
        Guid actorId,
        bool canManagePlans,
        bool canParticipate,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var step = await db.StageSteps.SingleOrDefaultAsync(s => s.Id == stepId, cancellationToken);
        if (step is null)
        {
            throw new ProjectOperationException(StatusCodes.Status404NotFound, "Шаг не найден.");
        }

        var plan = await db.StagePlans.SingleOrDefaultAsync(p => p.Id == step.PlanId, cancellationToken);
        if (plan is null)
        {
            throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
        }

        if (!await queries.CanUpdateStepsAsync(
                plan.StageId, actorId, canManagePlans, canParticipate, cancellationToken))
        {
            throw new ProjectOperationException(
                StatusCodes.Status403Forbidden, "Менять статус шага может участник стадии или тимлид.");
        }

        if (plan.Status != StagePlanStatus.Active)
        {
            throw new ProjectOperationException(
                StatusCodes.Status409Conflict, "Статус шага меняется только в активном плане.");
        }

        var stage = await db.Stages.SingleAsync(s => s.Id == plan.StageId, cancellationToken);
        if (stage.ArchivedAt is not null)
        {
            throw new ProjectOperationException(
                StatusCodes.Status400BadRequest, "Стадия в архиве: статусы шагов не меняются.");
        }

        if (step.Status == request.Status)
        {
            await transaction.CommitAsync(cancellationToken);
            return await queries.DetailAsync(step.PlanId, cancellationToken)
                   ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
        }

        step.Status = request.Status;
        if (request.Status == StageStepStatus.Done)
        {
            step.CompletedAt = clock.GetUtcNow();
            step.CompletedBy = actorId;
        }
        else
        {
            step.CompletedAt = null;
            step.CompletedBy = null;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await queries.DetailAsync(step.PlanId, cancellationToken)
               ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "План не найден.");
    }

    private static StageStep NewStep(
        Guid planId,
        int seq,
        string title,
        long? tokens,
        decimal? hours,
        Guid? assigneeId,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            PlanId = planId,
            Seq = seq,
            Title = title,
            EstimateTokens = tokens,
            EstimateHours = hours,
            AssigneeId = assigneeId,
            Status = StageStepStatus.Planned,
        };

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
