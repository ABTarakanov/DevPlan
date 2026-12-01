using System.Text.RegularExpressions;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>
/// Разбор очереди unmapped: привязка ветки к существующей стадии, создание стадии или игнорирование.
/// Любое решение сохраняется правилом и применяется к уже накопленным ходам и коммитам.
/// </summary>
public sealed class UnmappedService(
    DevPlanDbContext db,
    StageMappingService mapping,
    TimeProvider clock)
{
    public async Task LinkAsync(
        Guid stageId, string repositoryUrl, string? branch, Guid? actorId, CancellationToken cancellationToken)
    {
        var stage = await db.Stages.SingleOrDefaultAsync(s => s.Id == stageId, cancellationToken)
            ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "Стадия не найдена.");
        var repository = await EnsureRepositoryAsync(stage.ProjectId, repositoryUrl, cancellationToken);
        var now = clock.GetUtcNow();
        await mapping.ReassignAsync(
            repository.RepositoryKey, branch, stage.ProjectId, stage.Id, actorId, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> CreateStageAsync(
        Guid projectId,
        string repositoryUrl,
        string? branch,
        string? key,
        string? title,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new ProjectOperationException(StatusCodes.Status404NotFound, "Проект не найден.");
        if (project.Status == ProjectStatus.Archived)
        {
            throw new ProjectOperationException(StatusCodes.Status400BadRequest, "Проект в архиве.");
        }

        var repository = await EnsureRepositoryAsync(projectId, repositoryUrl, cancellationToken);
        var stageKey = string.IsNullOrWhiteSpace(key)
            ? DeriveKey(branch, repository)
            : key.Trim();
        if (stageKey.Length == 0 || stageKey.Length > Stage.KeyMaxLength)
        {
            throw new ProjectOperationException(StatusCodes.Status400BadRequest, "Не удалось определить ключ стадии.");
        }

        var exists = await db.Stages.AnyAsync(
            s => s.ProjectId == projectId && s.Key == stageKey, cancellationToken);
        if (exists)
        {
            throw new ProjectOperationException(StatusCodes.Status409Conflict, $"Стадия с ключом «{stageKey}» уже есть.");
        }

        var now = clock.GetUtcNow();
        var stage = new Stage
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = projectId,
            Key = stageKey,
            Number = LeadingNumber(stageKey),
            Title = Truncate(
                string.IsNullOrWhiteSpace(title) ? $"Стадия {stageKey}" : title.Trim(),
                Stage.TitleMaxLength),
            Status = StageStatus.InProgress,
            Branch = TruncateNullable(branch, Stage.BranchMaxLength),
            ActualStart = now,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actorId,
        };
        db.Stages.Add(stage);
        db.StageStatusHistory.Add(new StageStatusHistory
        {
            Id = Guid.CreateVersion7(now),
            StageId = stage.Id,
            FromStatus = null,
            ToStatus = StageStatus.InProgress,
            ChangedBy = actorId,
            ChangedAt = now,
            Reason = "Создана из очереди unmapped.",
        });
        await mapping.ReassignAsync(
            repository.RepositoryKey, branch, projectId, stage.Id, actorId, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return stage.Id;
    }

    public async Task IgnoreAsync(string repositoryUrl, string? branch, CancellationToken cancellationToken)
    {
        var key = RepositoryUrls.Normalize(repositoryUrl);
        var repository = await db.ProjectRepositories.AsNoTracking()
            .FirstOrDefaultAsync(r => r.RepositoryKey == key, cancellationToken);
        var now = clock.GetUtcNow();
        await mapping.ReassignAsync(key, branch, repository?.ProjectId, null, null, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<ProjectRepository> EnsureRepositoryAsync(
        Guid projectId, string url, CancellationToken cancellationToken)
    {
        var key = RepositoryUrls.Normalize(url);
        var other = await db.ProjectRepositories
            .FirstOrDefaultAsync(r => r.RepositoryKey == key && r.ProjectId != projectId, cancellationToken);
        if (other is not null)
        {
            throw new ProjectOperationException(
                StatusCodes.Status409Conflict, "Репозиторий уже привязан к другому проекту.");
        }

        return await mapping.EnsureRepositoryAsync(projectId, url, clock.GetUtcNow(), cancellationToken);
    }

    private static string DeriveKey(string? branch, ProjectRepository repository)
    {
        var value = (branch ?? "").Trim();
        if (value.Length == 0)
        {
            return "";
        }

        var stage = Match(value, repository.StagePattern);
        if (stage is not null)
        {
            return Truncate(Sanitize(stage), Stage.KeyMaxLength);
        }

        var fix = Match(value, repository.FixPattern);
        if (fix is not null)
        {
            return Truncate(Sanitize("fix-" + fix), Stage.KeyMaxLength);
        }

        return Truncate(Sanitize(value.Replace('/', '-')), Stage.KeyMaxLength);
    }

    private static string? Match(string branch, string pattern)
    {
        try
        {
            var match = Regex.Match(branch, pattern);
            return match.Success && match.Groups["key"].Success ? match.Groups["key"].Value : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string Sanitize(string value)
    {
        var sanitized = new string(value
            .Select(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '-')
            .ToArray())
            .Trim('-');
        return sanitized.Length == 0 ? "stage" : sanitized;
    }

    private static int? LeadingNumber(string key)
    {
        var digits = new string(key.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var number) ? number : null;
    }

    private static string? TruncateNullable(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value[..maxLength] : value;
}

public sealed class ProjectOperationException(int statusCode, string title) : Exception(title)
{
    public int StatusCode { get; } = statusCode;

    public string Title { get; } = title;
}
