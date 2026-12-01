namespace DevPlan.Agent;

/// <summary>Сопоставление пути из журнала или базы ИИ-инструмента с настроенным репозиторием.</summary>
public static class RepositoryMatcher
{
    /// <summary>Находит самый специфичный репозиторий, содержащий путь (или совпадающий с ним).</summary>
    public static RepositoryConfig? Match(IReadOnlyList<RepositoryConfig> repositories, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var normalized = Normalize(path);
        return repositories
            .Where(repository =>
            {
                var root = Normalize(repository.Path);
                return normalized.Equals(root, StringComparison.Ordinal)
                    || normalized.StartsWith(root + "\\", StringComparison.Ordinal);
            })
            .OrderByDescending(repository => repository.Path.Length)
            .FirstOrDefault();
    }

    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(path.Replace('/', '\\')).ToLowerInvariant();
}
