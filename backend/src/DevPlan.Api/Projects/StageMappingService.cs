using System.Text.RegularExpressions;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>
/// Распознавание проектов и стадий по репозиторию и ветке. Один и тот же алгоритм используют приём
/// снимков, коммитов и перепривязка исторических данных при добавлении репозитория.
/// </summary>
public sealed partial class StageMappingService(
    DevPlanDbContext db, TimeProvider clock, ILogger<StageMappingService> logger)
{
    public async Task ApplySnapshotAsync(
        WorkSession session, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = RepositoryUrls.Normalize(session.RepositoryUrl);
        session.RepositoryKey = key;
        var project = await ResolveProjectAsync(key, session.ProjectKey, cancellationToken);
        session.ProjectId = project?.Id;
        var context = await CreateContextAsync(project, key, cancellationToken);
        foreach (var turn in session.Turns)
        {
            var resolution = ResolveInContext(context, turn.Branch, now);
            turn.ProjectId = resolution.ProjectId;
            turn.StageId = resolution.StageId;
        }
    }

    public async Task<BranchResolution> ResolveCommitAsync(
        string repositoryUrl, string projectKey, string? branch, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = RepositoryUrls.Normalize(repositoryUrl);
        var project = await ResolveProjectAsync(key, projectKey, cancellationToken);
        var context = await CreateContextAsync(project, key, cancellationToken);
        var resolution = ResolveInContext(context, branch, now);
        return new BranchResolution(key, resolution.ProjectId, resolution.StageId, resolution.Ignored);
    }

    /// <summary>Перепривязать исторические сессии и коммиты после добавления или изменения репозитория.</summary>
    public async Task ReapplyProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking()
            .Include(p => p.Repositories)
            .SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
        {
            return;
        }

        foreach (var repository in project.Repositories)
        {
            await ReapplyRepositoryAsync(project, repository, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Запомнить правило ветки и перепривязать все ходы и коммиты этой ветки.
    /// <paramref name="stageId"/> = null — ветка игнорируется.
    /// </summary>
    public async Task ReassignAsync(
        string repositoryKey,
        string? branch,
        Guid? projectId,
        Guid? stageId,
        Guid? actorId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var branchKey = Truncate(branch ?? "", StageBranchMapping.BranchMaxLength);
        var mapping = await db.StageBranchMappings
            .SingleOrDefaultAsync(m => m.RepositoryKey == repositoryKey && m.Branch == branchKey, cancellationToken);
        if (mapping is null)
        {
            mapping = new StageBranchMapping
            {
                Id = Guid.CreateVersion7(now),
                RepositoryKey = repositoryKey,
                Branch = branchKey,
                CreatedBy = actorId,
                CreatedAt = now,
            };
            db.StageBranchMappings.Add(mapping);
        }

        mapping.ProjectId = projectId;
        mapping.StageId = stageId;

        var sessions = await db.WorkSessions
            .Include(s => s.Turns)
            .Where(s => s.RepositoryKey == repositoryKey || s.RepositoryKey == "")
            .ToListAsync(cancellationToken);
        foreach (var session in sessions.Where(s => RepositoryUrls.Normalize(s.RepositoryUrl) == repositoryKey))
        {
            session.RepositoryKey = repositoryKey;
            var matched = false;
            foreach (var turn in session.Turns.Where(t => (t.Branch ?? "") == branchKey))
            {
                turn.ProjectId = projectId;
                turn.StageId = stageId;
                matched = true;
            }

            if (matched && projectId is not null)
            {
                session.ProjectId = projectId;
            }
        }

        var commits = await db.Commits
            .Where(c => c.RepositoryKey == repositoryKey || c.RepositoryKey == "")
            .ToListAsync(cancellationToken);
        foreach (var commit in commits.Where(c => RepositoryUrls.Normalize(c.RepositoryUrl) == repositoryKey))
        {
            commit.RepositoryKey = repositoryKey;
            if ((commit.Branch ?? "") != branchKey)
            {
                continue;
            }

            commit.ProjectId = projectId;
            commit.StageId = stageId;
        }
    }

    /// <summary>Добавить репозиторий в проект, если такого URL ещё нет; вернуть существующий.</summary>
    public async Task<ProjectRepository> EnsureRepositoryAsync(
        Guid projectId, string url, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = RepositoryUrls.Normalize(url);
        var existing = await db.ProjectRepositories
            .FirstOrDefaultAsync(r => r.ProjectId == projectId && r.RepositoryKey == key, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var repository = new ProjectRepository
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = projectId,
            Provider = "git",
            Url = url.Trim(),
            RepositoryKey = key,
            StagePattern = ProjectRepository.DefaultStagePattern,
            FixPattern = ProjectRepository.DefaultFixPattern,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.ProjectRepositories.Add(repository);
        return repository;
    }

    private async Task ReapplyRepositoryAsync(
        Project project, ProjectRepository repository, CancellationToken cancellationToken)
    {
        var key = RepositoryUrls.Normalize(repository.Url);
        repository.RepositoryKey = key;
        var now = clock.GetUtcNow();
        var context = await CreateContextAsync(project, key, cancellationToken);
        var sessions = await db.WorkSessions
            .Include(s => s.Turns)
            .Where(s => s.RepositoryKey == key || s.RepositoryKey == "")
            .ToListAsync(cancellationToken);
        foreach (var session in sessions.Where(s => RepositoryUrls.Normalize(s.RepositoryUrl) == key))
        {
            session.RepositoryKey = key;
            session.ProjectId = project.Id;
            foreach (var turn in session.Turns)
            {
                var resolution = ResolveInContext(context, turn.Branch, now);
                turn.ProjectId = resolution.ProjectId;
                turn.StageId = resolution.StageId;
            }
        }

        var commits = await db.Commits
            .Where(c => c.RepositoryKey == key || c.RepositoryKey == "")
            .ToListAsync(cancellationToken);
        foreach (var commit in commits.Where(c => RepositoryUrls.Normalize(c.RepositoryUrl) == key))
        {
            commit.RepositoryKey = key;
            var resolution = ResolveInContext(context, commit.Branch, now);
            commit.ProjectId = resolution.ProjectId;
            commit.StageId = resolution.StageId;
        }

        LogReapplied(logger, project.Id, key, sessions.Count, commits.Count);
    }

    private async Task<Project?> ResolveProjectAsync(
        string repositoryKey, string projectKey, CancellationToken cancellationToken)
    {
        var byRepository = await (
                from repository in db.ProjectRepositories.AsNoTracking()
                join project in db.Projects.AsNoTracking() on repository.ProjectId equals project.Id
                where repository.RepositoryKey == repositoryKey
                select project)
            .FirstOrDefaultAsync(cancellationToken);
        if (byRepository is not null)
        {
            return byRepository;
        }

        return string.IsNullOrWhiteSpace(projectKey)
            ? null
            : await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Key == projectKey, cancellationToken);
    }

    private async Task<MapContext> CreateContextAsync(
        Project? project, string repositoryKey, CancellationToken cancellationToken)
    {
        var repository = project is null
            ? null
            : await db.ProjectRepositories
                .FirstOrDefaultAsync(r => r.ProjectId == project.Id && r.RepositoryKey == repositoryKey, cancellationToken);
        var mappings = await db.StageBranchMappings
            .Where(m => m.RepositoryKey == repositoryKey)
            .ToDictionaryAsync(m => m.Branch, StringComparer.Ordinal, cancellationToken);
        var stages = project is null
            ? new Dictionary<string, Stage>(StringComparer.Ordinal)
            : await db.Stages
                .Where(s => s.ProjectId == project.Id)
                .ToDictionaryAsync(s => s.Key, StringComparer.Ordinal, cancellationToken);

        // В одном батче приходит несколько снимков: добавленные, но ещё не сохранённые
        // правила и стадии не видны в запросах выше, поэтому учитываем их явно.
        // Иначе две сессии с одной новой веткой создают стадию дважды и батч падает.
        foreach (var entry in db.ChangeTracker.Entries<StageBranchMapping>())
        {
            if (entry.State == EntityState.Added && entry.Entity.RepositoryKey == repositoryKey)
            {
                mappings[entry.Entity.Branch] = entry.Entity;
            }
        }

        foreach (var entry in db.ChangeTracker.Entries<Stage>())
        {
            if (entry.State == EntityState.Added && entry.Entity.ProjectId == project?.Id)
            {
                stages[entry.Entity.Key] = entry.Entity;
            }
        }

        return new MapContext(project, repository, repositoryKey, mappings, stages);
    }

    private Resolution ResolveInContext(MapContext context, string? branch, DateTimeOffset now)
    {
        var branchKey = Truncate(branch ?? "", StageBranchMapping.BranchMaxLength);
        if (context.Mappings.TryGetValue(branchKey, out var mapping))
        {
            return new Resolution(
                mapping.ProjectId ?? context.Project?.Id,
                mapping.StageId,
                mapping.StageId is null);
        }

        if (context.Project is null || context.Project.Status == ProjectStatus.Archived || branchKey.Length == 0)
        {
            return new Resolution(context.Project?.Id, null, false);
        }

        var match = MatchBranch(
            branchKey,
            context.Repository?.StagePattern ?? ProjectRepository.DefaultStagePattern,
            context.Repository?.FixPattern ?? ProjectRepository.DefaultFixPattern);
        if (match is null)
        {
            return new Resolution(context.Project.Id, null, false);
        }

        var stage = GetOrCreateStage(context, match, branchKey, now);
        var created = new StageBranchMapping
        {
            Id = Guid.CreateVersion7(now),
            RepositoryKey = context.RepositoryKey,
            Branch = branchKey,
            ProjectId = context.Project.Id,
            StageId = stage.Id,
            CreatedAt = now,
        };

        // Репозитория может не быть в проекте: ключ ветки всё равно запоминаем по URL сессии.
        if (created.RepositoryKey.Length == 0)
        {
            return new Resolution(context.Project.Id, stage.Id, false);
        }

        context.Mappings[branchKey] = created;
        db.StageBranchMappings.Add(created);
        return new Resolution(context.Project.Id, stage.Id, false);
    }

    private Stage GetOrCreateStage(MapContext context, BranchMatch match, string branch, DateTimeOffset now)
    {
        if (context.Stages.TryGetValue(match.Key, out var existing))
        {
            return existing;
        }

        var stage = new Stage
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = context.Project!.Id,
            Key = match.Key,
            Number = match.Number,
            Title = Truncate(match.Title, Stage.TitleMaxLength),
            Status = StageStatus.InProgress,
            Branch = Truncate(branch, Stage.BranchMaxLength),
            ActualStart = now,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var history = new StageStatusHistory
        {
            Id = Guid.CreateVersion7(now),
            StageId = stage.Id,
            FromStatus = null,
            ToStatus = StageStatus.InProgress,
            ChangedAt = now,
            Reason = Truncate($"Создана автоматически по ветке {branch}", StageStatusHistory.ReasonMaxLength),
        };

        context.Stages[match.Key] = stage;
        db.Stages.Add(stage);
        db.StageStatusHistory.Add(history);
        return stage;
    }

    private static BranchMatch? MatchBranch(string branch, string stagePattern, string fixPattern)
    {
        var stage = Match(branch, stagePattern);
        if (stage is not null)
        {
            var key = Sanitize(stage, Stage.KeyMaxLength);
            return new BranchMatch(
                key,
                LeadingNumber(key),
                Truncate($"Стадия {key}", Stage.TitleMaxLength),
                false);
        }

        var fix = Match(branch, fixPattern);
        if (fix is null)
        {
            return null;
        }

        var fixKey = Sanitize("fix-" + fix, Stage.KeyMaxLength);
        return new BranchMatch(
            fixKey,
            null,
            Truncate($"Фикс {fix}", Stage.TitleMaxLength),
            true);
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

    private static string Sanitize(string value, int maxLength)
    {
        var sanitized = new string(value
            .Select(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '-')
            .ToArray())
            .Trim('-');
        if (sanitized.Length == 0)
        {
            sanitized = "stage";
        }

        return sanitized.Length > maxLength ? sanitized[..maxLength] : sanitized;
    }

    private static int? LeadingNumber(string key)
    {
        var digits = new string(key.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var number) ? number : null;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value[..maxLength] : value;

    [LoggerMessage(LogLevel.Information, "Перепривязан проект {ProjectId}: репозиторий {RepositoryKey}, сессий {Sessions}, коммитов {Commits}")]
    private static partial void LogReapplied(
        ILogger logger, Guid projectId, string repositoryKey, int sessions, int commits);

    private sealed record MapContext(
        Project? Project,
        ProjectRepository? Repository,
        string RepositoryKey,
        Dictionary<string, StageBranchMapping> Mappings,
        Dictionary<string, Stage> Stages);

    private sealed record Resolution(Guid? ProjectId, Guid? StageId, bool Ignored);

    private sealed record BranchMatch(string Key, int? Number, string Title, bool IsFix);
}

public sealed record BranchResolution(
    string RepositoryKey,
    Guid? ProjectId,
    Guid? StageId,
    bool Ignored);
