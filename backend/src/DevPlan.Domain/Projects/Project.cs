namespace DevPlan.Domain.Projects;

/// <summary>Статус проекта: активный или архив. Физического удаления нет — история и факты сохраняются.</summary>
public enum ProjectStatus
{
    Active,
    Archived,
}

/// <summary>
/// Проект — продукт или система, к которой привязаны репозитории, стадии и активность разработчиков.
/// Ключ уникален в организации; архив вместо удаления.
/// </summary>
public sealed class Project
{
    public const int KeyMaxLength = 64;
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int ArchiveReasonMaxLength = 1000;

    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    public string Key { get; set; } = "";

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public ProjectStatus Status { get; set; } = ProjectStatus.Active;

    public Guid? OwnerId { get; set; }

    public DateOnly? StartDate { get; set; }

    public DateOnly? DueDate { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    public Guid? ArchivedBy { get; set; }

    public string? ArchiveReason { get; set; }

    public List<ProjectRepository> Repositories { get; set; } = [];

    public List<ProjectMember> Members { get; set; } = [];

    public List<Stage> Stages { get; set; } = [];
}

/// <summary>Git-репозиторий проекта и правила распознавания стадий по веткам.</summary>
public sealed class ProjectRepository
{
    public const int UrlMaxLength = 512;
    public const int RepositoryKeyMaxLength = 512;
    public const int ProviderMaxLength = 32;
    public const int DefaultBranchMaxLength = 256;
    public const int PatternMaxLength = 256;

    public const string DefaultStagePattern = @"^stage/(?<key>[0-9]+[a-z]?)-";
    public const string DefaultFixPattern = @"^fix/(?<key>.+)$";

    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public string Provider { get; set; } = "git";

    /// <summary>URL в том виде, как его прислал агент или указал администратор.</summary>
    public string Url { get; set; } = "";

    /// <summary>Нормализованный URL: без учётных данных, `.git`, хвостового `/`, host в нижнем регистре.</summary>
    public string RepositoryKey { get; set; } = "";

    public string? DefaultBranch { get; set; }

    public string StagePattern { get; set; } = DefaultStagePattern;

    public string FixPattern { get; set; } = DefaultFixPattern;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Project? Project { get; set; }
}

/// <summary>Участник проекта. Роли участников в MVP не разграничивают права — задел для этапа 04.</summary>
public sealed class ProjectMember
{
    public const int RoleMaxLength = 32;

    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public Guid UserId { get; set; }

    public string Role { get; set; } = "Member";

    public DateTimeOffset AddedAt { get; set; }

    public Project? Project { get; set; }
}

/// <summary>Нормализация URL репозитория: одна и та же запись с `.git`, без него и с хвостовым `/`.</summary>
public static class RepositoryUrls
{
    public static string Normalize(string url)
    {
        var value = (url ?? "").Trim();
        if (value.Length == 0)
        {
            return "";
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return value.TrimEnd('/').ToLowerInvariant();
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        var port = uri.IsDefaultPort ? "" : $":{uri.Port}";
        return $"{uri.Scheme.ToLowerInvariant()}://{uri.Host.ToLowerInvariant()}{port}{path}";
    }
}
