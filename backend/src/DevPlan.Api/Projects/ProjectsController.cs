using System.Text.RegularExpressions;
using DevPlan.Api.Auth;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>
/// Проекты и репозитории. Читают все полные сессии; создают, меняют и архивируют — администратор и руководитель.
/// </summary>
[ApiController]
[Route("api/v1/projects")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class ProjectsController(
    DevPlanDbContext db,
    ProjectQueries queries,
    StageMappingService mapping,
    UserManager<AppUser> userManager,
    TimeProvider clock,
    ILogger<ProjectsController> logger) : ControllerBase
{
    /// <summary>Список проектов с фильтрами по статусу, владельцу и поиску.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProjectListItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ProjectListItem>> List(
        [FromQuery] ProjectStatus? status,
        [FromQuery] Guid? ownerId,
        [FromQuery] string? q,
        [FromQuery] bool includeArchived = false) =>
        await queries.ListProjectsAsync(status, ownerId, q, includeArchived, HttpContext.RequestAborted);

    /// <summary>Карточка проекта: репозитории, участники, стадии, последние коммиты и факты.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ProjectDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectDetail>> Get(Guid id)
    {
        var project = await queries.ProjectDetailAsync(id, HttpContext.RequestAborted);
        return project is null ? NotFound() : project;
    }

    /// <summary>Создать проект с репозиториями и участниками.</summary>
    [HttpPost]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType<ProjectDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDetail>> Create(CreateProjectRequest request)
    {
        var key = request.Key.Trim();
        if (await db.Projects.AnyAsync(p => p.Key == key, HttpContext.RequestAborted))
        {
            return Problem(StatusCodes.Status409Conflict, $"Проект с ключом «{key}» уже есть.");
        }

        var validation = await ValidateUsersAsync(request.OwnerId, request.MemberIds, HttpContext.RequestAborted);
        if (validation is not null)
        {
            return validation;
        }

        var repositories = request.Repositories ?? [];
        var repositoryValidation = ValidateRepositories(repositories);
        if (repositoryValidation is not null)
        {
            return repositoryValidation;
        }

        foreach (var repository in repositories)
        {
            var repositoryKey = RepositoryUrls.Normalize(repository.Url);
            if (await db.ProjectRepositories.AnyAsync(
                    r => r.RepositoryKey == repositoryKey, HttpContext.RequestAborted))
            {
                return Problem(
                    StatusCodes.Status409Conflict,
                    $"Репозиторий {repository.Url} уже привязан к другому проекту.");
            }
        }

        var now = clock.GetUtcNow();
        var project = new Project
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = Organization.DefaultId,
            Key = key,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? "",
            Status = ProjectStatus.Active,
            OwnerId = request.OwnerId,
            StartDate = request.StartDate,
            DueDate = request.DueDate,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = CurrentUserId(),
        };
        if (project.DueDate < project.StartDate)
        {
            return Problem(StatusCodes.Status400BadRequest, "Срок проекта раньше даты начала.");
        }

        foreach (var repository in repositories)
        {
            project.Repositories.Add(NewRepository(project.Id, repository, now));
        }

        foreach (var memberId in (request.MemberIds ?? []).Distinct())
        {
            project.Members.Add(new ProjectMember
            {
                Id = Guid.CreateVersion7(now),
                ProjectId = project.Id,
                UserId = memberId,
                AddedAt = now,
            });
        }

        db.Projects.Add(project);
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        await mapping.ReapplyProjectAsync(project.Id, HttpContext.RequestAborted);
        LogProjectCreated(logger, project.Id, project.Key, CurrentUserId());
        var detail = await queries.ProjectDetailAsync(project.Id, HttpContext.RequestAborted);
        return detail is null
            ? CreatedAtAction(nameof(Get), new { id = project.Id }, null)
            : CreatedAtAction(nameof(Get), new { id = project.Id }, detail);
    }

    /// <summary>Изменить проект, участников и владельца. Ключ проекта не меняется.</summary>
    [HttpPatch("{id:guid}")]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType<ProjectDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectDetail>> Update(Guid id, UpdateProjectRequest request)
    {
        var project = await db.Projects.Include(p => p.Members)
            .SingleOrDefaultAsync(p => p.Id == id, HttpContext.RequestAborted);
        if (project is null)
        {
            return NotFound();
        }

        if (request.Name is not null && string.IsNullOrWhiteSpace(request.Name))
        {
            return Problem(StatusCodes.Status400BadRequest, "Название проекта не может быть пустым.");
        }

        var validation = await ValidateUsersAsync(
            request.ClearOwner ? null : request.OwnerId,
            request.MemberIds,
            HttpContext.RequestAborted);
        if (validation is not null)
        {
            return validation;
        }

        var start = request.ClearDates ? null : request.StartDate ?? project.StartDate;
        var due = request.ClearDates ? null : request.DueDate ?? project.DueDate;
        if (due < start)
        {
            return Problem(StatusCodes.Status400BadRequest, "Срок проекта раньше даты начала.");
        }

        project.Name = request.Name?.Trim() ?? project.Name;
        project.Description = request.Description?.Trim() ?? project.Description;
        if (request.ClearOwner)
        {
            project.OwnerId = null;
        }
        else if (request.OwnerId is not null)
        {
            project.OwnerId = request.OwnerId;
        }

        project.StartDate = start;
        project.DueDate = due;
        project.UpdatedAt = clock.GetUtcNow();

        if (request.MemberIds is not null)
        {
            var wanted = request.MemberIds.Distinct().ToHashSet();
            foreach (var member in project.Members.Where(m => !wanted.Contains(m.UserId)).ToList())
            {
                db.ProjectMembers.Remove(member);
            }

            var existing = project.Members.Select(m => m.UserId).ToHashSet();
            foreach (var memberId in wanted.Where(memberId => !existing.Contains(memberId)))
            {
                project.Members.Add(new ProjectMember
                {
                    Id = Guid.CreateVersion7(clock.GetUtcNow()),
                    ProjectId = project.Id,
                    UserId = memberId,
                    AddedAt = clock.GetUtcNow(),
                });
            }
        }

        await db.SaveChangesAsync(HttpContext.RequestAborted);
        LogProjectUpdated(logger, project.Id, CurrentUserId());
        var detail = await queries.ProjectDetailAsync(project.Id, HttpContext.RequestAborted);
        return detail is null ? NotFound() : detail;
    }

    /// <summary>Архивировать проект. Данные и история сохраняются.</summary>
    [HttpPost("{id:guid}/archive")]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Archive(Guid id, ArchiveRequest request)
    {
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, HttpContext.RequestAborted);
        if (project is null)
        {
            return NotFound();
        }

        var now = clock.GetUtcNow();
        project.Status = ProjectStatus.Archived;
        project.ArchivedAt = now;
        project.ArchivedBy = CurrentUserId();
        project.ArchiveReason = request.Reason.Trim();
        project.UpdatedAt = now;
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        LogProjectArchived(logger, project.Id, CurrentUserId());
        return NoContent();
    }

    /// <summary>Вернуть проект из архива.</summary>
    [HttpPost("{id:guid}/unarchive")]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unarchive(Guid id)
    {
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, HttpContext.RequestAborted);
        if (project is null)
        {
            return NotFound();
        }

        project.Status = ProjectStatus.Active;
        project.ArchivedAt = null;
        project.ArchivedBy = null;
        project.ArchiveReason = null;
        project.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        return NoContent();
    }

    /// <summary>Добавить репозиторий и сразу перепривязать исторические данные.</summary>
    [HttpPost("{id:guid}/repositories")]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType<ProjectRepositoryItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectRepositoryItem>> AddRepository(
        Guid id, ProjectRepositoryRequest request)
    {
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, HttpContext.RequestAborted);
        if (project is null)
        {
            return NotFound();
        }

        var validation = ValidateRepositories([request]);
        if (validation is not null)
        {
            return validation;
        }

        var key = RepositoryUrls.Normalize(request.Url);
        var conflict = await db.ProjectRepositories
            .AnyAsync(r => r.RepositoryKey == key && r.ProjectId != id, HttpContext.RequestAborted);
        if (conflict)
        {
            return Problem(StatusCodes.Status409Conflict, "Репозиторий уже привязан к другому проекту.");
        }

        if (await db.ProjectRepositories.AnyAsync(
                r => r.ProjectId == id && r.RepositoryKey == key, HttpContext.RequestAborted))
        {
            return Problem(StatusCodes.Status409Conflict, "Этот репозиторий уже добавлен в проект.");
        }

        var now = clock.GetUtcNow();
        var repository = NewRepository(id, request, now);
        db.ProjectRepositories.Add(repository);
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        await mapping.ReapplyProjectAsync(id, HttpContext.RequestAborted);
        return StatusCode(
            StatusCodes.Status201Created,
            new ProjectRepositoryItem(
                repository.Id,
                repository.Provider,
                repository.Url,
                repository.DefaultBranch,
                repository.StagePattern,
                repository.FixPattern));
    }

    /// <summary>Изменить URL или шаблоны веток репозитория.</summary>
    [HttpPatch("{id:guid}/repositories/{repositoryId:guid}")]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType<ProjectRepositoryItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectRepositoryItem>> UpdateRepository(
        Guid id, Guid repositoryId, UpdateRepositoryRequest request)
    {
        var repository = await db.ProjectRepositories
            .SingleOrDefaultAsync(r => r.Id == repositoryId && r.ProjectId == id, HttpContext.RequestAborted);
        if (repository is null)
        {
            return NotFound();
        }

        var url = string.IsNullOrWhiteSpace(request.Url) ? repository.Url : request.Url.Trim();
        var key = RepositoryUrls.Normalize(url);
        var conflict = await db.ProjectRepositories
            .AnyAsync(r => r.RepositoryKey == key && r.Id != repository.Id, HttpContext.RequestAborted);
        if (conflict)
        {
            return Problem(StatusCodes.Status409Conflict, "Репозиторий уже привязан к другому проекту.");
        }

        var stagePattern = string.IsNullOrWhiteSpace(request.StagePattern)
            ? repository.StagePattern
            : request.StagePattern.Trim();
        var fixPattern = string.IsNullOrWhiteSpace(request.FixPattern)
            ? repository.FixPattern
            : request.FixPattern.Trim();
        var validation = ValidatePatterns(stagePattern, fixPattern);
        if (validation is not null)
        {
            return validation;
        }

        repository.Url = url;
        repository.RepositoryKey = key;
        repository.DefaultBranch = request.DefaultBranch?.Trim() ?? repository.DefaultBranch;
        repository.StagePattern = stagePattern;
        repository.FixPattern = fixPattern;
        repository.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        await mapping.ReapplyProjectAsync(id, HttpContext.RequestAborted);
        return new ProjectRepositoryItem(
            repository.Id,
            repository.Provider,
            repository.Url,
            repository.DefaultBranch,
            repository.StagePattern,
            repository.FixPattern);
    }

    /// <summary>Убрать репозиторий из проекта; факты и стадии остаются.</summary>
    [HttpDelete("{id:guid}/repositories/{repositoryId:guid}")]
    [Authorize(Policy = AuthPolicies.ManagerOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveRepository(Guid id, Guid repositoryId)
    {
        var repository = await db.ProjectRepositories
            .SingleOrDefaultAsync(r => r.Id == repositoryId && r.ProjectId == id, HttpContext.RequestAborted);
        if (repository is null)
        {
            return NotFound();
        }

        db.ProjectRepositories.Remove(repository);
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        return NoContent();
    }

    private ProjectRepository NewRepository(Guid projectId, ProjectRepositoryRequest request, DateTimeOffset now)
    {
        var stagePattern = string.IsNullOrWhiteSpace(request.StagePattern)
            ? ProjectRepository.DefaultStagePattern
            : request.StagePattern.Trim();
        var fixPattern = string.IsNullOrWhiteSpace(request.FixPattern)
            ? ProjectRepository.DefaultFixPattern
            : request.FixPattern.Trim();
        return new ProjectRepository
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = projectId,
            Provider = "git",
            Url = request.Url.Trim(),
            RepositoryKey = RepositoryUrls.Normalize(request.Url),
            DefaultBranch = request.DefaultBranch?.Trim(),
            StagePattern = stagePattern,
            FixPattern = fixPattern,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private async Task<ObjectResult?> ValidateUsersAsync(
        Guid? ownerId, IReadOnlyList<Guid>? memberIds, CancellationToken cancellationToken)
    {
        var ids = (memberIds ?? []).Append(ownerId ?? Guid.Empty).Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return null;
        }

        var found = await db.Users.CountAsync(u => ids.Contains(u.Id), cancellationToken);
        return found == ids.Length
            ? null
            : Problem(StatusCodes.Status400BadRequest, "Пользователь не найден.");
    }

    private ObjectResult? ValidateRepositories(IReadOnlyList<ProjectRepositoryRequest> repositories)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var repository in repositories)
        {
            if (string.IsNullOrWhiteSpace(repository.Url))
            {
                return Problem(StatusCodes.Status400BadRequest, "URL репозитория не может быть пустым.");
            }

            if (!keys.Add(RepositoryUrls.Normalize(repository.Url)))
            {
                return Problem(StatusCodes.Status400BadRequest, "Репозиторий указан дважды.");
            }

            var validation = ValidatePatterns(repository.StagePattern, repository.FixPattern);
            if (validation is not null)
            {
                return validation;
            }
        }

        return null;
    }

    private ObjectResult? ValidatePatterns(string? stagePattern, string? fixPattern)
    {
        if (stagePattern is not null && !TryRegex(stagePattern))
        {
            return Problem(StatusCodes.Status400BadRequest, "Шаблон стадии — невалидная регулярка.");
        }

        if (fixPattern is not null && !TryRegex(fixPattern))
        {
            return Problem(StatusCodes.Status400BadRequest, "Шаблон фикса — невалидная регулярка.");
        }

        return null;
    }

    private static bool TryRegex(string pattern)
    {
        try
        {
            _ = new Regex(pattern);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(userManager.GetUserId(User), out var id) ? id : null;

    private ObjectResult Problem(int status, string title) => base.Problem(statusCode: status, title: title);

    [LoggerMessage(LogLevel.Information, "Создан проект {ProjectId} ({Key}); создал {ActorId}")]
    private static partial void LogProjectCreated(ILogger logger, Guid projectId, string key, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Изменён проект {ProjectId}; изменил {ActorId}")]
    private static partial void LogProjectUpdated(ILogger logger, Guid projectId, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Проект {ProjectId} архивирован; администратор {ActorId}")]
    private static partial void LogProjectArchived(ILogger logger, Guid projectId, Guid? actorId);
}
