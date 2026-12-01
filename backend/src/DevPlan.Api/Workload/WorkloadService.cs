using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using DevPlan.Domain.Workload;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Workload;

/// <summary>
/// Команды занятости: ручные отметки и отсутствия. Свои данные меняет сам сотрудник, чужие —
/// тимлид и выше. Ручную отметку нельзя поставить на будущее; свою отметку можно править
/// <see cref="ManualTimeEntry.EditWindowDays"/> дней, чужие — без ограничения срока.
/// </summary>
public sealed class WorkloadService(DevPlanDbContext db, TimeProvider clock)
{
    public async Task<ManualTimeEntryItem> CreateManualTimeAsync(
        CreateManualTimeRequest request,
        Guid actorId,
        bool actorCanManage,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var targetUserId = request.UserId ?? actorId;
        var target = await LoadTargetUserAsync(targetUserId, actorId, actorCanManage, cancellationToken);
        var today = WorkloadTime.Today(clock.GetUtcNow(), WorkloadTime.Resolve(target.TimeZone));

        if (!Enum.IsDefined(request.Category))
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Неизвестная категория ручной отметки.");
        }

        ValidateWorkDate(request.WorkDate, today, actorId, targetUserId, actorCanManage, isCreate: true);

        var key = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (key is { Length: > ManualTimeEntry.IdempotencyKeyMaxLength })
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Ключ идемпотентности слишком длинный.");
        }

        if (key is not null)
        {
            var existing = await db.ManualTimeEntries.AsNoTracking()
                .SingleOrDefaultAsync(
                    entry => entry.UserId == targetUserId && entry.IdempotencyKey == key,
                    cancellationToken);
            if (existing is not null)
            {
                return await LoadManualItemAsync(existing.Id, actorId, actorCanManage, cancellationToken)
                       ?? throw new WorkloadOperationException(
                           StatusCodes.Status404NotFound, "Ручная отметка не найдена.");
            }
        }

        var project = await LoadProjectAsync(request.ProjectId, cancellationToken);
        var stage = await LoadStageAsync(request.StageId, project.Id, cancellationToken);
        await EnsureDailyLimitAsync(
            targetUserId, request.WorkDate, request.Minutes, excludeId: null, cancellationToken);

        var now = clock.GetUtcNow();
        var entry = new ManualTimeEntry
        {
            Id = Guid.CreateVersion7(now),
            UserId = targetUserId,
            ProjectId = project.Id,
            StageId = stage?.Id,
            WorkDate = request.WorkDate,
            Minutes = request.Minutes,
            Category = request.Category,
            Note = Clean(request.Note),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now,
            IdempotencyKey = key,
        };

        db.ManualTimeEntries.Add(entry);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Параллельный запрос с тем же ключом уже создал отметку — возвращаем её.
            var existing = key is null
                ? null
                : await db.ManualTimeEntries.AsNoTracking()
                    .SingleOrDefaultAsync(
                        item => item.UserId == targetUserId && item.IdempotencyKey == key,
                        cancellationToken);
            if (existing is null)
            {
                throw;
            }

            return await LoadManualItemAsync(existing.Id, actorId, actorCanManage, cancellationToken)
                   ?? throw new WorkloadOperationException(
                       StatusCodes.Status404NotFound, "Ручная отметка не найдена.");
        }

        return await LoadManualItemAsync(entry.Id, actorId, actorCanManage, cancellationToken)
               ?? throw new WorkloadOperationException(
                   StatusCodes.Status404NotFound, "Ручная отметка не найдена.");
    }

    public async Task<ManualTimeEntryItem> UpdateManualTimeAsync(
        Guid entryId,
        UpdateManualTimeRequest request,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var entry = await db.ManualTimeEntries
            .SingleOrDefaultAsync(item => item.Id == entryId, cancellationToken);
        if (entry is null)
        {
            throw new WorkloadOperationException(StatusCodes.Status404NotFound, "Ручная отметка не найдена.");
        }

        var target = await LoadTargetUserAsync(entry.UserId, actorId, actorCanManage, cancellationToken);
        var today = WorkloadTime.Today(clock.GetUtcNow(), WorkloadTime.Resolve(target.TimeZone));
        if (!WorkloadMath.CanEditManualEntry(
                entry.WorkDate, today, actorId, entry.UserId, actorCanManage))
        {
            throw new WorkloadOperationException(
                StatusCodes.Status403Forbidden,
                $"Свою отметку можно изменить в течение {ManualTimeEntry.EditWindowDays} дней.");
        }

        if (request.Category is { } category && !Enum.IsDefined(category))
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Неизвестная категория ручной отметки.");
        }

        var workDate = request.WorkDate ?? entry.WorkDate;
        ValidateWorkDate(workDate, today, actorId, entry.UserId, actorCanManage, isCreate: false);

        var projectId = request.ProjectId ?? entry.ProjectId;
        var project = await LoadProjectAsync(projectId, cancellationToken);
        Guid? stageId = request.ClearStage ? null : request.StageId ?? entry.StageId;
        var stage = await LoadStageAsync(stageId, project.Id, cancellationToken);

        var minutes = request.Minutes ?? entry.Minutes;
        await EnsureDailyLimitAsync(
            entry.UserId, workDate, minutes, excludeId: entry.Id, cancellationToken);

        entry.WorkDate = workDate;
        entry.ProjectId = project.Id;
        entry.StageId = stage?.Id;
        entry.Minutes = minutes;
        entry.Category = request.Category ?? entry.Category;
        if (request.ClearNote)
        {
            entry.Note = null;
        }
        else if (request.Note is not null)
        {
            entry.Note = Clean(request.Note);
        }

        entry.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return await LoadManualItemAsync(entry.Id, actorId, actorCanManage, cancellationToken)
               ?? throw new WorkloadOperationException(
                   StatusCodes.Status404NotFound, "Ручная отметка не найдена.");
    }

    public async Task DeleteManualTimeAsync(
        Guid entryId,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var entry = await db.ManualTimeEntries
            .SingleOrDefaultAsync(item => item.Id == entryId, cancellationToken);
        if (entry is null)
        {
            throw new WorkloadOperationException(StatusCodes.Status404NotFound, "Ручная отметка не найдена.");
        }

        var target = await LoadTargetUserAsync(entry.UserId, actorId, actorCanManage, cancellationToken);
        var today = WorkloadTime.Today(clock.GetUtcNow(), WorkloadTime.Resolve(target.TimeZone));
        if (!WorkloadMath.CanEditManualEntry(
                entry.WorkDate, today, actorId, entry.UserId, actorCanManage))
        {
            throw new WorkloadOperationException(
                StatusCodes.Status403Forbidden,
                $"Свою отметку можно удалить в течение {ManualTimeEntry.EditWindowDays} дней.");
        }

        db.ManualTimeEntries.Remove(entry);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AbsenceItem> CreateAbsenceAsync(
        CreateAbsenceRequest request,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var targetUserId = request.UserId ?? actorId;
        var target = await LoadTargetUserAsync(targetUserId, actorId, actorCanManage, cancellationToken);
        if (!Enum.IsDefined(request.Type))
        {
            throw new WorkloadOperationException(StatusCodes.Status400BadRequest, "Неизвестный тип отсутствия.");
        }

        ValidatePeriod(request.FromDate, request.ToDate);
        await EnsureNoOverlapAsync(
            targetUserId, request.FromDate, request.ToDate, excludeId: null, cancellationToken);

        var now = clock.GetUtcNow();
        var absence = new Absence
        {
            Id = Guid.CreateVersion7(now),
            UserId = targetUserId,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            Type = request.Type,
            MinutesPerDay = request.MinutesPerDay,
            Note = Clean(request.Note),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Absences.Add(absence);
        await db.SaveChangesAsync(cancellationToken);
        return ToAbsenceItem(absence, target, actorId, actorCanManage);
    }

    public async Task<AbsenceItem> UpdateAbsenceAsync(
        Guid absenceId,
        UpdateAbsenceRequest request,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var absence = await db.Absences
            .SingleOrDefaultAsync(item => item.Id == absenceId, cancellationToken);
        if (absence is null)
        {
            throw new WorkloadOperationException(StatusCodes.Status404NotFound, "Отсутствие не найдено.");
        }

        var target = await LoadTargetUserAsync(absence.UserId, actorId, actorCanManage, cancellationToken);
        if (!actorCanManage && actorId != absence.UserId)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status403Forbidden, "Менять чужое отсутствие может тимлид.");
        }

        if (request.Type is { } type && !Enum.IsDefined(type))
        {
            throw new WorkloadOperationException(StatusCodes.Status400BadRequest, "Неизвестный тип отсутствия.");
        }

        var fromDate = request.FromDate ?? absence.FromDate;
        var toDate = request.ToDate ?? absence.ToDate;
        ValidatePeriod(fromDate, toDate);
        await EnsureNoOverlapAsync(absence.UserId, fromDate, toDate, absence.Id, cancellationToken);

        absence.FromDate = fromDate;
        absence.ToDate = toDate;
        absence.Type = request.Type ?? absence.Type;
        if (request.ClearMinutes)
        {
            absence.MinutesPerDay = null;
        }
        else if (request.MinutesPerDay is { } minutes)
        {
            absence.MinutesPerDay = minutes;
        }

        if (request.ClearNote)
        {
            absence.Note = null;
        }
        else if (request.Note is not null)
        {
            absence.Note = Clean(request.Note);
        }

        absence.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return ToAbsenceItem(absence, target, actorId, actorCanManage);
    }

    public async Task DeleteAbsenceAsync(
        Guid absenceId,
        Guid actorId,
        bool actorCanManage,
        CancellationToken cancellationToken)
    {
        var absence = await db.Absences
            .SingleOrDefaultAsync(item => item.Id == absenceId, cancellationToken);
        if (absence is null)
        {
            throw new WorkloadOperationException(StatusCodes.Status404NotFound, "Отсутствие не найдено.");
        }

        if (!actorCanManage && actorId != absence.UserId)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status403Forbidden, "Удалять чужое отсутствие может тимлид.");
        }

        db.Absences.Remove(absence);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<AppUser> LoadTargetUserAsync(
        Guid userId, Guid actorId, bool actorCanManage, CancellationToken cancellationToken)
    {
        if (userId != actorId && !actorCanManage)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status403Forbidden, "Отмечать время другому сотруднику может тимлид.");
        }

        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null || user.IsBlocked)
        {
            throw new WorkloadOperationException(StatusCodes.Status404NotFound, "Сотрудник не найден.");
        }

        return user;
    }

    private async Task<Project> LoadProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == projectId, cancellationToken);
        if (project is null)
        {
            throw new WorkloadOperationException(StatusCodes.Status400BadRequest, "Проект не найден.");
        }

        if (project.ArchivedAt is not null)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Проект в архиве: ручные отметки не добавляются.");
        }

        return project;
    }

    private async Task<Stage?> LoadStageAsync(
        Guid? stageId, Guid projectId, CancellationToken cancellationToken)
    {
        if (stageId is not { } id)
        {
            return null;
        }

        var stage = await db.Stages.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (stage is null)
        {
            throw new WorkloadOperationException(StatusCodes.Status400BadRequest, "Стадия не найдена.");
        }

        if (stage.ProjectId != projectId)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Стадия относится к другому проекту.");
        }

        return stage;
    }

    private async Task EnsureDailyLimitAsync(
        Guid userId,
        DateOnly workDate,
        int minutes,
        Guid? excludeId,
        CancellationToken cancellationToken)
    {
        var already = await db.ManualTimeEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId
                            && entry.WorkDate == workDate
                            && (excludeId == null || entry.Id != excludeId))
            .SumAsync(entry => (int?)entry.Minutes, cancellationToken) ?? 0;
        if (already + minutes > ManualTimeEntry.MaxMinutesPerDay)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest,
                $"Сумма ручных отметок за день не может превышать {ManualTimeEntry.MaxMinutesPerDay} минут.");
        }
    }

    private async Task EnsureNoOverlapAsync(
        Guid userId, DateOnly fromDate, DateOnly toDate, Guid? excludeId, CancellationToken cancellationToken)
    {
        var overlaps = await db.Absences.AsNoTracking()
            .AnyAsync(
                absence => absence.UserId == userId
                           && (excludeId == null || absence.Id != excludeId)
                           && absence.FromDate <= toDate
                           && absence.ToDate >= fromDate,
                cancellationToken);
        if (overlaps)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status409Conflict, "Отсутствия сотрудника за этот период уже есть.");
        }
    }

    private async Task<ManualTimeEntryItem?> LoadManualItemAsync(
        Guid entryId, Guid actorId, bool actorCanManage, CancellationToken cancellationToken)
    {
        var entry = await db.ManualTimeEntries.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == entryId, cancellationToken);
        if (entry is null)
        {
            return null;
        }

        var user = await db.Users.AsNoTracking()
            .SingleAsync(item => item.Id == entry.UserId, cancellationToken);
        var project = await db.Projects.AsNoTracking()
            .SingleAsync(item => item.Id == entry.ProjectId, cancellationToken);
        Stage? stage = entry.StageId is { } stageId
            ? await db.Stages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == stageId, cancellationToken)
            : null;
        var today = WorkloadTime.Today(clock.GetUtcNow(), WorkloadTime.Resolve(user.TimeZone));

        return new ManualTimeEntryItem(
            entry.Id,
            entry.UserId,
            user.UserName ?? "",
            user.DisplayName,
            entry.ProjectId,
            project.Key,
            project.Name,
            entry.StageId,
            stage?.Key,
            stage?.Title,
            entry.WorkDate,
            entry.Minutes,
            entry.Category,
            entry.Note,
            WorkloadMath.CanEditManualEntry(
                entry.WorkDate, today, actorId, entry.UserId, actorCanManage),
            entry.CreatedAt,
            entry.UpdatedAt);
    }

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

    private static void ValidateWorkDate(
        DateOnly workDate,
        DateOnly targetToday,
        Guid actorId,
        Guid targetUserId,
        bool actorCanManage,
        bool isCreate)
    {
        if (workDate > targetToday)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Нельзя отметить время будущей датой.");
        }

        if (!actorCanManage
            && actorId == targetUserId
            && workDate < targetToday.AddDays(-ManualTimeEntry.EditWindowDays))
        {
            throw new WorkloadOperationException(
                StatusCodes.Status403Forbidden,
                isCreate
                    ? $"Своё время можно отметить за последние {ManualTimeEntry.EditWindowDays} дней."
                    : $"Свою отметку можно изменить в течение {ManualTimeEntry.EditWindowDays} дней.");
        }
    }

    private static void ValidatePeriod(DateOnly fromDate, DateOnly toDate)
    {
        if (toDate < fromDate)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, "Дата окончания раньше даты начала.");
        }

        if (toDate.DayNumber - fromDate.DayNumber >= Absence.MaxDays)
        {
            throw new WorkloadOperationException(
                StatusCodes.Status400BadRequest, $"Период отсутствия не может быть длиннее {Absence.MaxDays} дней.");
        }
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException
        { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };
}

/// <summary>Ошибка команды занятости с HTTP-статусом для единого формата ProblemDetails.</summary>
public sealed class WorkloadOperationException(int statusCode, string title) : Exception(title)
{
    public int StatusCode { get; } = statusCode;

    public string Title { get; } = title;
}
