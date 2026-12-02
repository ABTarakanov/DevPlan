using System.Globalization;
using DevPlan.Api.Audit;
using DevPlan.Api.Auth;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Reports;

/// <summary>
/// Отчёты по проекту и сотруднику, строка Redmine и экспорт CSV/XLSX.
/// Проектные отчёты — тимлид+, отчёт сотрудника — тимлид+ или сам сотрудник.
/// </summary>
[ApiController]
[Route("api/v1/reports")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class ReportsController(
    ReportQueries queries,
    AuditService audit,
    UserManager<AppUser> userManager) : ControllerBase
{
    private const int MaxReportDays = 366;

    /// <summary>Отчёт по проекту: стадии с планом / фактом, участники и строка Redmine.</summary>
    [HttpGet("project/{projectId:guid}")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<ProjectReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectReportResponse>> Project(
        Guid projectId, [FromQuery] bool includeClosed = true)
    {
        var report = await queries.ProjectAsync(projectId, includeClosed, HttpContext.RequestAborted);
        if (report is null)
        {
            return NotFound();
        }

        await audit.RecordAsync(
            ActorId(),
            AuditActions.ReportProjectView,
            "Project",
            projectId.ToString(),
            null,
            new { includeClosed },
            HttpContext.RequestAborted);
        return report;
    }

    /// <summary>Отчёт по сотруднику за период: активность, токены, загрузка и отметки.</summary>
    [HttpGet("employee/{userId:guid}")]
    [ProducesResponseType<EmployeeReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EmployeeReportResponse>> Employee(
        Guid userId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        if (ActorId() is not { } actorId)
        {
            return Unauthorized();
        }

        if (actorId != userId && !CanManage())
        {
            return Problem(StatusCodes.Status403Forbidden, "Чужой отчёт видит только тимлид.");
        }

        var range = await ResolveRangeAsync(from, to, HttpContext.RequestAborted);
        if (range is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "Период задан неверно: не больше 366 дней.");
        }

        var report = await queries.EmployeeAsync(
            userId, range.Value.From, range.Value.To, HttpContext.RequestAborted);
        if (report is null)
        {
            return NotFound();
        }

        await audit.RecordAsync(
            actorId,
            AuditActions.ReportEmployeeView,
            "User",
            userId.ToString(),
            null,
            new { range = new { range.Value.From, range.Value.To }, self = actorId == userId },
            HttpContext.RequestAborted);
        return report;
    }

    /// <summary>Отчёт о внедрении ИИ: доля стадий с активностью, токены и активное время (P1).</summary>
    [HttpGet("adoption")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<AdoptionReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdoptionReportResponse>> Adoption(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var range = await ResolveRangeAsync(from, to, HttpContext.RequestAborted);
        if (range is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "Период задан неверно: не больше 366 дней.");
        }

        var report = await queries.AdoptionAsync(
            range.Value.From, range.Value.To, HttpContext.RequestAborted);
        await audit.RecordAsync(
            ActorId(),
            AuditActions.ReportAdoptionView,
            "Report",
            "adoption",
            null,
            new { range = new { range.Value.From, range.Value.To } },
            HttpContext.RequestAborted);
        return report;
    }

    /// <summary>Экспорт отчёта CSV или XLSX. Для проекта — стадии и участники, для сотрудника — дни и стадии.</summary>
    [HttpGet("export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Export(
        [FromQuery] ReportExportKind kind,
        [FromQuery] ReportExportFormat format,
        [FromQuery] Guid? projectId,
        [FromQuery] Guid? userId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] bool includeClosed = true)
    {
        if (ActorId() is not { } actorId)
        {
            return Unauthorized();
        }

        IReadOnlyList<ReportSheet> sheets;
        string fileName;
        string entityType;
        string entityId;
        object details;

        if (kind == ReportExportKind.Project)
        {
            if (!CanManage())
            {
                return Problem(StatusCodes.Status403Forbidden, "Экспорт проекта доступен тимлиду и выше.");
            }

            if (projectId is not { } id)
            {
                return Problem(StatusCodes.Status400BadRequest, "Не указан проект.");
            }

            var report = await queries.ProjectAsync(id, includeClosed, HttpContext.RequestAborted);
            if (report is null)
            {
                return NotFound();
            }

            sheets = ProjectSheets(report);
            fileName = $"project-{report.Project.Key}";
            entityType = "Project";
            entityId = id.ToString();
            details = new { kind, format, includeClosed };
        }
        else
        {
            if (userId is not { } id)
            {
                return Problem(StatusCodes.Status400BadRequest, "Не указан сотрудник.");
            }

            if (actorId != id && !CanManage())
            {
                return Problem(StatusCodes.Status403Forbidden, "Чужой отчёт видит только тимлид.");
            }

            var range = await ResolveRangeAsync(from, to, HttpContext.RequestAborted);
            if (range is null)
            {
                return Problem(StatusCodes.Status400BadRequest, "Период задан неверно: не больше 366 дней.");
            }

            var report = await queries.EmployeeAsync(
                id, range.Value.From, range.Value.To, HttpContext.RequestAborted);
            if (report is null)
            {
                return NotFound();
            }

            sheets = EmployeeSheets(report);
            fileName = $"employee-{report.User.UserName}";
            entityType = "User";
            entityId = id.ToString();
            details = new { kind, format, range = new { range.Value.From, range.Value.To } };
        }

        await audit.RecordAsync(
            actorId,
            AuditActions.ReportExport,
            entityType,
            entityId,
            null,
            details,
            HttpContext.RequestAborted);

        var safeName = string.Concat(fileName.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-'));
        if (format == ReportExportFormat.Xlsx)
        {
            return File(
                ReportExport.Xlsx(sheets),
                ReportExport.XlsxContentType,
                $"{safeName}.xlsx");
        }

        return File(
            ReportExport.Csv(sheets),
            ReportExport.CsvContentType,
            $"{safeName}.csv");
    }

    private async Task<(DateOnly From, DateOnly To)?> ResolveRangeAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var today = await queries.TodayAsync(cancellationToken);
        var rangeTo = to ?? today;
        var rangeFrom = from ?? rangeTo.AddDays(-29);
        return rangeFrom > rangeTo || rangeTo.DayNumber - rangeFrom.DayNumber >= MaxReportDays
            ? null
            : (rangeFrom, rangeTo);
    }

    private static IReadOnlyList<ReportSheet> ProjectSheets(ProjectReportResponse report)
    {
        var stageRows = new List<IReadOnlyList<string>>
        {
            new[]
            {
                "Ключ", "Стадия", "Название", "Статус", "Ответственный", "Срок",
                "План токенов", "Факт токенов", "% плана", "План ИИ, ч", "Факт ИИ, ч",
                "План люди, ч", "Факт люди, ч", "Прогресс, %", "ETA", "Метод", "Health",
            },
        };
        foreach (var row in report.Stages)
        {
            stageRows.Add(new[]
            {
                row.StageKey,
                row.StageNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                row.StageTitle,
                StageStatusLabel(row.StageStatus),
                row.OwnerName ?? "",
                FormatDate(row.Forecast.DueDate),
                FormatNumber(row.Plan.PlannedTokens),
                FormatNumber(row.Actual.TokensInPlanBasis),
                FormatDecimal(row.Variance.TokensPercent),
                FormatDecimal(row.Plan.PlannedActiveHours),
                FormatDecimal(row.Actual.ActiveHours),
                FormatDecimal(row.Plan.PlannedPeopleHours),
                FormatDecimal(row.Actual.PeopleHours),
                FormatDecimal(row.Plan.ProgressPercent),
                row.Forecast.BeyondHorizon ? "> 1 года" : FormatDate(row.Forecast.EtaDate),
                row.Forecast.Method.ToString(),
                row.Forecast.Health.ToString(),
            });
        }

        var participantRows = new List<IReadOnlyList<string>>
        {
            new[]
            {
                "Сотрудник", "Роль", "Токены", "Активные часы", "Ручные минуты",
                "Человеко-часы", "Сессии", "Ходы", "Коммиты", "Последняя активность",
            },
        };
        participantRows.AddRange(report.Participants.Select(item => new[]
        {
            item.DisplayName,
            item.Role ?? "",
            FormatNumber(item.Tokens),
            FormatDecimal(item.ActiveHours),
            item.ManualMinutes.ToString(CultureInfo.InvariantCulture),
            FormatDecimal(item.PeopleHours),
            item.Sessions.ToString(CultureInfo.InvariantCulture),
            item.Turns.ToString(CultureInfo.InvariantCulture),
            item.Commits.ToString(CultureInfo.InvariantCulture),
            item.LastActivityAt?.ToString("dd.MM.yyyy HH:mm", RussianCulture) ?? "",
        }));

        return
        [
            new ReportSheet("Стадии", stageRows),
            new ReportSheet("Участники", participantRows),
            new ReportSheet("Redmine", RedmineRows(report.RedmineLines)),
        ];
    }

    private static IReadOnlyList<ReportSheet> EmployeeSheets(EmployeeReportResponse report)
    {
        var dayRows = new List<IReadOnlyList<string>>
        {
            new[]
            {
                "Дата", "Токены", "Активные часы", "Ручные минуты",
                "Человеко-часы", "Сессии", "Ходы", "Коммиты",
            },
        };
        dayRows.AddRange(report.Days.Select(day => new[]
        {
            FormatDate(day.Date),
            FormatNumber(day.TokensTotal),
            FormatDecimal(day.ActiveHours),
            day.ManualMinutes.ToString(CultureInfo.InvariantCulture),
            FormatDecimal(day.PeopleHours),
            day.Sessions.ToString(CultureInfo.InvariantCulture),
            day.Turns.ToString(CultureInfo.InvariantCulture),
            day.Commits.ToString(CultureInfo.InvariantCulture),
        }));

        var stageRows = new List<IReadOnlyList<string>>
        {
            new[]
            {
                "Проект", "Ключ проекта", "Стадия", "Название стадии", "Токены",
                "Активные часы", "Ручные минуты", "Человеко-часы", "Сессии", "Ходы", "Коммиты",
            },
        };
        stageRows.AddRange(report.Stages.Select(item => new[]
        {
            item.ProjectName ?? "Без проекта",
            item.ProjectKey ?? "",
            item.StageKey ?? "",
            item.StageTitle ?? "",
            FormatNumber(item.TokensTotal),
            FormatDecimal(item.ActiveHours),
            item.ManualMinutes.ToString(CultureInfo.InvariantCulture),
            FormatDecimal(item.PeopleHours),
            item.Sessions.ToString(CultureInfo.InvariantCulture),
            item.Turns.ToString(CultureInfo.InvariantCulture),
            item.Commits.ToString(CultureInfo.InvariantCulture),
        }));

        return
        [
            new ReportSheet("Дни", dayRows),
            new ReportSheet("Стадии", stageRows),
            new ReportSheet("Redmine", RedmineRows([report.RedmineLine])),
        ];
    }

    private static IReadOnlyList<IReadOnlyList<string>> RedmineRows(IReadOnlyList<RedmineLine> lines)
    {
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "Ключ", "Заголовок", "Строка отчёта" },
        };
        rows.AddRange(lines.Select(line => new[] { line.Key, line.Title, line.Text }));
        return rows;
    }

    private bool CanManage() =>
        User.IsInRole(AccessRoles.Admin)
        || User.IsInRole(AccessRoles.Manager)
        || User.IsInRole(AccessRoles.TechLead);

    private Guid? ActorId() =>
        Guid.TryParse(userManager.GetUserId(User), out var actorId) && actorId != Guid.Empty
            ? actorId
            : null;

    private ObjectResult Problem(int status, string title) =>
        base.Problem(statusCode: status, title: title);

    private static string StageStatusLabel(StageStatus status) =>
        status switch
        {
            StageStatus.Draft => "Заготовка",
            StageStatus.NotStarted => "Не начата",
            StageStatus.InProgress => "В работе",
            StageStatus.AwaitingAcceptance => "Ждёт приёмки",
            StageStatus.AcceptanceIssues => "Замечания приёмки",
            StageStatus.PartiallyClosed => "Частично закрыта",
            StageStatus.Closed => "Закрыта",
            StageStatus.Cancelled => "Отменена",
            _ => status.ToString(),
        };

    private static string FormatDate(DateOnly? date) =>
        date?.ToString("dd.MM.yyyy", RussianCulture) ?? "";

    private static string FormatNumber(long? value) =>
        value?.ToString("0", CultureInfo.InvariantCulture) ?? "";

    private static string FormatDecimal(decimal? value) =>
        value?.ToString("0.##", RussianCulture) ?? "";

    private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");
}
