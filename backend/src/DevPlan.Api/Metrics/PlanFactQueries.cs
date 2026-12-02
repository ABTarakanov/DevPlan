using System.Globalization;
using DevPlan.Api.Workload;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Metrics;

/// <summary>Дневные токены стадии за последние 14 дней: нужны для ETA, уверенности и всплесков.</summary>
public sealed record StageTokenDay(DateOnly Date, long Tokens, double ActiveSeconds, int Turns);

/// <summary>Результат расчёта план / факта плюс дневные ряды для алертов.</summary>
public sealed record PlanFactComputation(
    DateTimeOffset GeneratedAt,
    DateOnly Today,
    string OrganizationTimeZone,
    ForecastThresholds Thresholds,
    IReadOnlyList<PlanFactRow> Rows,
    IReadOnlyDictionary<Guid, IReadOnlyList<StageTokenDay>> TokenDays);

/// <summary>
/// Движок план / факта: baseline-план стадии, факты из ходов, коммитов и ручных отметок,
/// ETA по шагам (приоритет) или токенам, уверенность и health. Расчёт идёт на лету: таблица
/// <c>daily_metrics</c> и плановая агрегация появятся в этапе 06.
/// </summary>
public sealed class PlanFactQueries(
    DevPlanDbContext db,
    ForecastSettingsService settings,
    PlanFactCache cache,
    TimeProvider clock)
{
    public Task<PlanFactComputation> ComputeAsync(
        Guid? projectId,
        Guid? stageId,
        bool includeClosed,
        bool includeArchived,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            $"{projectId?.ToString() ?? "-"}|{stageId?.ToString() ?? "-"}|{includeClosed}|{includeArchived}",
            () => ComputeCoreAsync(projectId, stageId, includeClosed, includeArchived, cancellationToken),
            cancellationToken);

    private async Task<PlanFactComputation> ComputeCoreAsync(
        Guid? projectId,
        Guid? stageId,
        bool includeClosed,
        bool includeArchived,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var thresholds = await settings.GetAsync(cancellationToken);
        var organizationTimeZone = await db.Organizations.AsNoTracking()
            .Where(item => item.Id == DevPlan.Domain.Organizations.Organization.DefaultId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
        var timeZone = WorkloadTime.Resolve(organizationTimeZone);
        var today = WorkloadTime.Today(now, timeZone);

        var stages = await (
                from stage in db.Stages.AsNoTracking()
                join project in db.Projects.AsNoTracking() on stage.ProjectId equals project.Id
                where (projectId == null || stage.ProjectId == projectId)
                      && (stageId == null || stage.Id == stageId)
                      && (includeArchived || stage.ArchivedAt == null)
                      && (includeClosed
                          || (stage.Status != StageStatus.Closed
                              && stage.Status != StageStatus.PartiallyClosed
                              && stage.Status != StageStatus.Cancelled))
                orderby project.Key, stage.Number, stage.Key
                select new StageSource(
                    stage.Id,
                    stage.ProjectId,
                    project.Key,
                    project.Name,
                    stage.Key,
                    stage.Number,
                    stage.Title,
                    stage.Status,
                    stage.OwnerId,
                    stage.PlannedStart,
                    stage.PlannedEnd,
                    stage.ActualStart,
                    stage.ActualEnd,
                    stage.CreatedAt))
            .ToListAsync(cancellationToken);

        if (stages.Count == 0)
        {
            return new PlanFactComputation(
                now, today, organizationTimeZone ?? "UTC", thresholds, [],
                new Dictionary<Guid, IReadOnlyList<StageTokenDay>>());
        }

        var stageIds = stages.Select(stage => stage.Id).ToArray();
        var owners = await LoadUserNamesAsync(
            stages.Select(stage => stage.OwnerId), cancellationToken);

        var plans = await db.StagePlans.AsNoTracking()
            .Include(plan => plan.Steps)
            .Where(plan => stageIds.Contains(plan.StageId) && plan.ApprovedAt != null)
            .OrderBy(plan => plan.StageId)
            .ThenBy(plan => plan.ApprovedAt)
            .ThenBy(plan => plan.Version)
            .ToListAsync(cancellationToken);
        // Базовый план — первая утверждённая версия (ТЗ 7.5), даже если позже появилась новая активная.
        var baselinePlans = plans
            .GroupBy(plan => plan.StageId)
            .ToDictionary(group => group.Key, group => group.First());

        var turnTotals = await db.WorkTurns.AsNoTracking()
            .Where(turn => turn.StageId != null && stageIds.Contains(turn.StageId.Value))
            .GroupBy(turn => turn.StageId!.Value)
            .Select(group => new
            {
                StageId = group.Key,
                Turns = group.Count(),
                Sessions = group.Select(turn => turn.SessionId).Distinct().Count(),
                ActiveSeconds = group.Sum(turn => turn.ActiveSeconds),
                TokensInput = group.Sum(turn => turn.TokensInput),
                TokensOutput = group.Sum(turn => turn.TokensOutput),
                TokensCacheCreation = group.Sum(turn => turn.TokensCacheCreation),
                TokensCacheRead = group.Sum(turn => turn.TokensCacheRead),
                FirstStartedAt = group.Min(turn => turn.StartedAt),
                LastEndedAt = group.Max(turn => turn.EndedAt),
            })
            .ToDictionaryAsync(
                item => item.StageId,
                item => new TurnTotals(
                    item.StageId,
                    item.Turns,
                    item.Sessions,
                    item.ActiveSeconds,
                    item.TokensInput,
                    item.TokensOutput,
                    item.TokensCacheCreation,
                    item.TokensCacheRead,
                    item.FirstStartedAt,
                    item.LastEndedAt),
                cancellationToken);

        var windowFrom = today.AddDays(-(MetricsMath.VelocityWindowDays - 1));
        var windowStartUtc = WorkloadTime.StartOfDayUtc(windowFrom, timeZone);
        var windowEndUtc = WorkloadTime.StartOfDayUtc(today.AddDays(1), timeZone);
        var recentTurns = await db.WorkTurns.AsNoTracking()
            .Where(turn => turn.StageId != null
                           && stageIds.Contains(turn.StageId.Value)
                           && turn.StartedAt >= windowStartUtc
                           && turn.StartedAt < windowEndUtc)
            .Select(turn => new
            {
                StageId = turn.StageId!.Value,
                turn.StartedAt,
                turn.ActiveSeconds,
                Tokens = turn.TokensInput + turn.TokensOutput
                    + turn.TokensCacheCreation + turn.TokensCacheRead,
            })
            .ToListAsync(cancellationToken);
        var recentByStage = recentTurns
            .GroupBy(turn => turn.StageId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<RecentTurn>)group
                    .Select(turn => new RecentTurn(
                        turn.StageId, turn.StartedAt, turn.ActiveSeconds, turn.Tokens))
                    .ToList());

        var manualTotals = await db.ManualTimeEntries.AsNoTracking()
            .Where(entry => entry.StageId != null && stageIds.Contains(entry.StageId.Value))
            .GroupBy(entry => entry.StageId!.Value)
            .Select(group => new
            {
                StageId = group.Key,
                Minutes = group.Sum(entry => entry.Minutes),
                FirstWorkDate = group.Min(entry => entry.WorkDate),
                LastWorkDate = group.Max(entry => entry.WorkDate),
            })
            .ToDictionaryAsync(
                item => item.StageId,
                item => new ManualTotals(
                    item.StageId, item.Minutes, item.FirstWorkDate, item.LastWorkDate),
                cancellationToken);

        var commitTotals = await db.Commits.AsNoTracking()
            .Where(commit => commit.StageId != null && stageIds.Contains(commit.StageId.Value))
            .GroupBy(commit => commit.StageId!.Value)
            .Select(group => new
            {
                StageId = group.Key,
                Count = group.Count(),
                FirstCommittedAt = group.Min(commit => commit.CommittedAt),
                LastCommittedAt = group.Max(commit => commit.CommittedAt),
            })
            .ToDictionaryAsync(
                item => item.StageId,
                item => new CommitTotals(
                    item.StageId, item.Count, item.FirstCommittedAt, item.LastCommittedAt),
                cancellationToken);

        var rows = new List<PlanFactRow>(stages.Count);
        var tokenDays = new Dictionary<Guid, IReadOnlyList<StageTokenDay>>();
        foreach (var stage in stages)
        {
            baselinePlans.TryGetValue(stage.Id, out var plan);
            turnTotals.TryGetValue(stage.Id, out var turns);
            manualTotals.TryGetValue(stage.Id, out var manual);
            commitTotals.TryGetValue(stage.Id, out var commits);
            recentByStage.TryGetValue(stage.Id, out var recent);

            var days = BuildTokenDays(windowFrom, today, timeZone, recent ?? []);
            tokenDays[stage.Id] = days;

            var completedSteps = plan?.Steps.Count(step => step.Status == StageStepStatus.Done) ?? 0;
            var totalSteps = plan?.Steps.Count ?? 0;
            var plannedTokens = plan?.PlannedTokens;
            var actualTokensTotal = turns?.TokensTotal ?? 0;
            var actualTokensInBasis = plan?.PlannedTokensBasis == PlannedTokensBasis.Io
                ? (turns?.TokensInput ?? 0) + (turns?.TokensOutput ?? 0)
                : actualTokensTotal;
            var activeSeconds = turns?.ActiveSeconds ?? 0;
            var activeHours = decimal.Round(
                (decimal)activeSeconds / 3600m, 2, MidpointRounding.AwayFromZero);
            var manualMinutes = manual?.Minutes ?? 0;
            var peopleHours = decimal.Round(
                manualMinutes / 60m, 2, MidpointRounding.AwayFromZero);

            var startDate = FirstActivityDate(stage, turns, manual, commits, timeZone);
            var endDate = stage.ActualEnd is { } actualEnd
                ? WorkloadTime.LocalDate(actualEnd, timeZone)
                : MetricsMath.IsClosed(stage.Status)
                    ? LastActivityDate(stage, turns, manual, commits, timeZone, today)
                    : today;
            int? actualCalendarDays = startDate is null
                ? null
                : Math.Max(endDate.DayNumber - startDate.Value.DayNumber + 1, 1);
            var lastActivityAt = LatestActivityAt(stage, turns, manual, commits, timeZone);

            var progress = plan is null
                ? null
                : MetricsMath.Progress(totalSteps, completedSteps, actualTokensInBasis, plannedTokens);
            var dueDate = plan?.DueDate ?? stage.PlannedEnd;
            var plannedCalendarDays = plan?.PlannedCalendarDays
                ?? (plan?.DueDate is { } planDue && stage.PlannedStart is { } plannedStart
                    ? Math.Max(planDue.DayNumber - plannedStart.DayNumber + 1, 1)
                    : null);
            var completedLast14 = plan?.Steps.Count(step =>
                step.Status == StageStepStatus.Done
                && step.CompletedAt is { } completedAt
                && WorkloadTime.LocalDate(completedAt, timeZone) >= windowFrom) ?? 0;

            var forecast = BuildForecast(
                stage, plan, days, completedLast14, completedSteps, totalSteps,
                plannedTokens, actualTokensInBasis, progress, dueDate, today, timeZone, thresholds);
            var variance = BuildVariance(
                plan, actualTokensInBasis, activeHours, peopleHours,
                actualCalendarDays, stage.ActualEnd, dueDate, timeZone, thresholds);

            var planSummary = new PlanFactPlan(
                plan is not null,
                plan?.Version,
                plan is not null,
                plan?.DueDate,
                plannedTokens,
                plan?.PlannedTokensBasis,
                plan?.PlannedActiveHours,
                plan?.PlannedPeopleHours,
                plannedCalendarDays,
                totalSteps,
                completedSteps,
                progress);

            var actual = new PlanFactActual(
                actualTokensTotal,
                actualTokensInBasis,
                turns?.TokensInput ?? 0,
                turns?.TokensOutput ?? 0,
                turns?.TokensCacheCreation ?? 0,
                turns?.TokensCacheRead ?? 0,
                activeSeconds,
                activeHours,
                manualMinutes,
                peopleHours,
                turns?.Sessions ?? 0,
                turns?.Turns ?? 0,
                commits?.Count ?? 0,
                startDate,
                lastActivityAt is null ? null : WorkloadTime.LocalDate(lastActivityAt.Value, timeZone),
                lastActivityAt,
                actualCalendarDays);

            rows.Add(new PlanFactRow(
                stage.Id,
                stage.ProjectId,
                stage.ProjectKey,
                stage.ProjectName,
                stage.Key,
                stage.Number,
                stage.Title,
                stage.Status,
                stage.OwnerId,
                stage.OwnerId is { } ownerId ? owners.GetValueOrDefault(ownerId) : null,
                stage.PlannedStart,
                stage.PlannedEnd,
                stage.ActualStart,
                stage.ActualEnd,
                stage.CreatedAt,
                planSummary,
                actual,
                variance,
                forecast));
        }

        return new PlanFactComputation(
            now, today, organizationTimeZone ?? "UTC", thresholds, rows, tokenDays);
    }

    public async Task<PlanFactRow?> RowForStageAsync(Guid stageId, CancellationToken cancellationToken)
    {
        var computation = await ComputeAsync(
            projectId: null,
            stageId: stageId,
            includeClosed: true,
            includeArchived: true,
            cancellationToken);
        return computation.Rows.Count == 0 ? null : computation.Rows[0];
    }

    public async Task<IReadOnlyList<ForecastSnapshotItem>> HistoryAsync(
        Guid stageId, int take, CancellationToken cancellationToken)
    {
        var snapshots = await db.ForecastSnapshots.AsNoTracking()
            .Where(snapshot => snapshot.StageId == stageId)
            .OrderByDescending(snapshot => snapshot.SnapshotDate)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(cancellationToken);
        return snapshots
            .Select(snapshot => new ForecastSnapshotItem(
                snapshot.Id,
                snapshot.SnapshotDate,
                snapshot.ComputedAt,
                snapshot.Method,
                snapshot.EtaDate,
                snapshot.BeyondHorizon,
                snapshot.RemainingSteps,
                snapshot.RemainingTokens,
                snapshot.Velocity,
                snapshot.Confidence,
                snapshot.Health,
                snapshot.Explanation))
            .ToList();
    }

    private static StageForecastItem BuildForecast(
        StageSource stage,
        StagePlan? plan,
        IReadOnlyList<StageTokenDay> days,
        int completedLast14,
        int completedSteps,
        int totalSteps,
        long? plannedTokens,
        long actualTokens,
        decimal? progress,
        DateOnly? dueDate,
        DateOnly today,
        TimeZoneInfo timeZone,
        ForecastThresholds thresholds)
    {
        if (MetricsMath.IsClosed(stage.Status))
        {
            var closedOn = stage.ActualEnd is { } actualEnd
                ? WorkloadTime.LocalDate(actualEnd, timeZone)
                : today;
            return new StageForecastItem(
                stage.Id, stage.Key, stage.Title, stage.Status, dueDate, closedOn, false,
                ForecastMethod.Closed, ForecastConfidence.High, StageHealth.Done,
                $"Стадия закрыта {FormatDate(closedOn)}; ETA — фактическая дата закрытия.",
                null, null, null, progress, CountActiveDays(days), null);
        }

        var tokens14 = days.Sum(day => day.Tokens);
        var tokenVelocity = tokens14 / (double)MetricsMath.VelocityWindowDays;
        var remainingSteps = plan is null ? (int?)null : Math.Max(totalSteps - completedSteps, 0);
        var remainingTokens = plannedTokens is null
            ? (long?)null
            : Math.Max(plannedTokens.Value - actualTokens, 0);
        var stepVelocity = completedLast14 / (double)MetricsMath.VelocityWindowDays;
        var activeDays = CountActiveDays(days);
        var variation = MetricsMath.CoefficientOfVariation(
            days.Select(day => day.Tokens).ToList());
        var confidence = MetricsMath.Confidence(activeDays, variation);

        ForecastMethod method;
        DateOnly? etaDate = null;
        var beyondHorizon = false;
        decimal? velocity = null;
        var explanation = "";

        if (plan is not null && totalSteps > 0 && remainingSteps == 0)
        {
            method = ForecastMethod.Steps;
            etaDate = today;
            velocity = 0m;
            explanation = "Все шаги плана закрыты; ETA — сегодня.";
        }
        else if (plan is not null && totalSteps > 0 && stepVelocity > 0)
        {
            method = ForecastMethod.Steps;
            etaDate = MetricsMath.EtaFromDailyVelocity(
                stepVelocity, remainingSteps!.Value, today, out beyondHorizon);
            velocity = decimal.Round((decimal)stepVelocity, 4, MidpointRounding.AwayFromZero);
            explanation = beyondHorizon
                ? $"Метод: шаги. За 14 дней закрыто {completedLast14}; при текущей скорости завершение позже чем через год."
                : $"Метод: шаги. За 14 дней закрыто {completedLast14}; скорость {FormatNumber(stepVelocity)} шаг/день. Осталось {remainingSteps}.";
        }
        else if (tokenVelocity > 0 && remainingTokens is > 0)
        {
            method = ForecastMethod.Tokens;
            etaDate = MetricsMath.EtaFromDailyVelocity(
                tokenVelocity, remainingTokens.Value, today, out beyondHorizon);
            velocity = decimal.Round((decimal)tokenVelocity, 2, MidpointRounding.AwayFromZero);
            explanation = beyondHorizon
                ? $"Метод: токены. За 14 дней {FormatNumber(tokens14)} токенов; при текущей скорости завершение позже чем через год."
                : $"Метод: токены. За 14 дней {FormatNumber(tokens14)} токенов; скорость {FormatNumber(tokenVelocity)}/день. Осталось {FormatNumber(remainingTokens.Value)}.";
        }
        else
        {
            method = ForecastMethod.NoData;
            explanation = plan is null
                ? "План не задан: прогноз не строится."
                : "Недостаточно данных для прогноза: за 14 дней нет закрытых шагов и токенов.";
        }

        if (etaDate is { } eta)
        {
            explanation += $" ETA {FormatDate(eta)}.";
        }

        if (beyondHorizon)
        {
            explanation += " Горизонт прогноза — более 1 года.";
        }

        if (plan is not null && totalSteps == 0 && plannedTokens is null)
        {
            method = ForecastMethod.NoData;
            explanation = "В плане нет шагов и оценки токенов: прогноз не строится.";
        }

        explanation += variation is { } cv
            ? $" Активных дней за 14: {activeDays}; вариативность токенов {cv.ToString("0.##", RussianCulture)}."
            : $" Активных дней за 14: {activeDays}.";

        var health = MetricsMath.Health(
            stage.Status, dueDate, etaDate, beyondHorizon, progress, today, thresholds.AtRiskDays);

        return new StageForecastItem(
            stage.Id,
            stage.Key,
            stage.Title,
            stage.Status,
            dueDate,
            etaDate,
            beyondHorizon,
            method,
            confidence,
            health,
            explanation,
            remainingSteps,
            remainingTokens,
            velocity,
            progress,
            activeDays,
            variation);
    }

    private static PlanFactVariance BuildVariance(
        StagePlan? plan,
        long actualTokens,
        decimal activeHours,
        decimal peopleHours,
        int? actualCalendarDays,
        DateTimeOffset? actualEnd,
        DateOnly? dueDate,
        TimeZoneInfo timeZone,
        ForecastThresholds thresholds)
    {
        var tokensPercent = MetricsMath.Percent(actualTokens, plan?.PlannedTokens);
        var activePercent = MetricsMath.Percent(activeHours, plan?.PlannedActiveHours);
        var peoplePercent = MetricsMath.Percent(peopleHours, plan?.PlannedPeopleHours);
        var deviations = new[] { tokensPercent, activePercent, peoplePercent }
            .Where(value => value is not null)
            .Select(value => MetricsMath.Deviation(
                value, thresholds.PlanFactWarningPercent, thresholds.PlanFactCriticalPercent))
            .ToList();
        var deviation = plan is null || deviations.Count == 0
            ? PlanFactDeviation.NoPlan
            : deviations.Contains(PlanFactDeviation.Critical)
                ? PlanFactDeviation.Critical
                : deviations.Contains(PlanFactDeviation.Warning)
                    ? PlanFactDeviation.Warning
                    : PlanFactDeviation.OnTrack;
        var calendarDays = actualEnd is { } end && dueDate is { } due
            ? WorkloadTime.LocalDate(end, timeZone).DayNumber - due.DayNumber
            : (int?)null;

        return new PlanFactVariance(
            plan?.PlannedTokens is { } planned ? actualTokens - planned : null,
            tokensPercent,
            plan?.PlannedActiveHours is { } plannedActive
                ? decimal.Round(activeHours - plannedActive, 2, MidpointRounding.AwayFromZero)
                : null,
            activePercent,
            plan?.PlannedPeopleHours is { } plannedPeople
                ? decimal.Round(peopleHours - plannedPeople, 2, MidpointRounding.AwayFromZero)
                : null,
            peoplePercent,
            calendarDays,
            deviation);
    }

    private static IReadOnlyList<StageTokenDay> BuildTokenDays(
        DateOnly from,
        DateOnly to,
        TimeZoneInfo timeZone,
        IReadOnlyList<RecentTurn> turns)
    {
        var byDate = turns
            .GroupBy(turn => WorkloadTime.LocalDate(turn.StartedAt, timeZone))
            .ToDictionary(
                group => group.Key,
                group => new StageTokenDay(
                    group.Key,
                    group.Sum(turn => turn.Tokens),
                    group.Sum(turn => turn.ActiveSeconds),
                    group.Count()));
        var result = new List<StageTokenDay>();
        foreach (var date in WorkloadTime.Dates(from, to))
        {
            result.Add(byDate.GetValueOrDefault(date) ?? new StageTokenDay(date, 0, 0, 0));
        }

        return result;
    }

    private static int CountActiveDays(IReadOnlyList<StageTokenDay> days) =>
        days.Count(day => day.Turns > 0 || day.Tokens > 0 || day.ActiveSeconds > 0);

    private static DateOnly? FirstActivityDate(
        StageSource stage,
        TurnTotals? turns,
        ManualTotals? manual,
        CommitTotals? commits,
        TimeZoneInfo timeZone)
    {
        if (stage.ActualStart is { } actualStart)
        {
            return WorkloadTime.LocalDate(actualStart, timeZone);
        }

        var dates = new List<DateOnly>();
        if (turns is not null)
        {
            dates.Add(WorkloadTime.LocalDate(turns.FirstStartedAt, timeZone));
        }

        if (manual is not null)
        {
            dates.Add(manual.FirstWorkDate);
        }

        if (commits is not null)
        {
            dates.Add(WorkloadTime.LocalDate(commits.FirstCommittedAt, timeZone));
        }

        return dates.Count == 0 ? null : dates.Min();
    }

    private static DateOnly LastActivityDate(
        StageSource stage,
        TurnTotals? turns,
        ManualTotals? manual,
        CommitTotals? commits,
        TimeZoneInfo timeZone,
        DateOnly fallback)
    {
        var dates = new List<DateOnly>();
        if (turns is not null)
        {
            dates.Add(WorkloadTime.LocalDate(turns.LastEndedAt, timeZone));
        }

        if (manual is not null)
        {
            dates.Add(manual.LastWorkDate);
        }

        if (commits is not null)
        {
            dates.Add(WorkloadTime.LocalDate(commits.LastCommittedAt, timeZone));
        }

        return dates.Count == 0 ? fallback : dates.Max();
    }

    private static DateTimeOffset? LatestActivityAt(
        StageSource stage,
        TurnTotals? turns,
        ManualTotals? manual,
        CommitTotals? commits,
        TimeZoneInfo timeZone)
    {
        var values = new List<DateTimeOffset>();
        if (turns is not null)
        {
            values.Add(turns.LastEndedAt);
        }

        if (manual is not null)
        {
            values.Add(WorkloadTime.StartOfDayUtc(manual.LastWorkDate, timeZone));
        }

        if (commits is not null)
        {
            values.Add(commits.LastCommittedAt);
        }

        return values.Count == 0 ? null : values.Max();
    }

    private async Task<Dictionary<Guid, string>> LoadUserNamesAsync(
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

    private static string FormatDate(DateOnly date) => date.ToString("dd.MM.yyyy", RussianCulture);

    private static string FormatNumber(double value) => value.ToString("0.##", RussianCulture);

    private static string FormatNumber(long value) => value.ToString("#,0", RussianCulture);

    private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

    private sealed record StageSource(
        Guid Id,
        Guid ProjectId,
        string ProjectKey,
        string ProjectName,
        string Key,
        int? Number,
        string Title,
        StageStatus Status,
        Guid? OwnerId,
        DateOnly? PlannedStart,
        DateOnly? PlannedEnd,
        DateTimeOffset? ActualStart,
        DateTimeOffset? ActualEnd,
        DateTimeOffset CreatedAt);

    private sealed record TurnTotals(
        Guid StageId,
        int Turns,
        int Sessions,
        double ActiveSeconds,
        long TokensInput,
        long TokensOutput,
        long TokensCacheCreation,
        long TokensCacheRead,
        DateTimeOffset FirstStartedAt,
        DateTimeOffset LastEndedAt)
    {
        public long TokensTotal =>
            TokensInput + TokensOutput + TokensCacheCreation + TokensCacheRead;
    }

    private sealed record ManualTotals(
        Guid StageId, int Minutes, DateOnly FirstWorkDate, DateOnly LastWorkDate);

    private sealed record CommitTotals(
        Guid StageId, int Count, DateTimeOffset FirstCommittedAt, DateTimeOffset LastCommittedAt);

    private sealed record RecentTurn(
        Guid StageId, DateTimeOffset StartedAt, double ActiveSeconds, long Tokens);
}
