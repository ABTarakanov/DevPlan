using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace DevPlan.Agent;

public sealed record GitCommit(
    string Sha,
    string ShortSha,
    string? Branch,
    DateTimeOffset CommittedAt,
    string AuthorEmail,
    string Subject,
    int FilesChanged,
    int Insertions,
    int Deletions);

/// <summary>Читает коммиты локального git-репозитория. Тело коммита, diff и список файлов не сохраняются.</summary>
public sealed class GitScanner
{
    public async Task<IReadOnlyList<GitCommit>> ScanAsync(
        RepositoryConfig repository, DateTimeOffset since, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(repository.Path))
        {
            throw new AgentException($"Репозиторий не найден: {repository.Path}");
        }

        var arguments = new[]
        {
            "-C", repository.Path,
            "log", "--all", "--no-merges",
            $"--since={since.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}",
            "--date=iso-strict",
            "--pretty=format:%H%x1f%h%x1f%aI%x1f%ae%x1f%s%x1f%D",
            "--numstat",
        };
        var output = await RunGitAsync(arguments, cancellationToken);
        return Parse(output);
    }

    public static IReadOnlyList<GitCommit> Parse(string output)
    {
        var commits = new List<GitCommit>();
        string? sha = null;
        string? shortSha = null;
        DateTimeOffset committedAt = default;
        string? email = null;
        string? subject = null;
        string? decorations = null;
        var files = 0;
        var insertions = 0;
        var deletions = 0;

        void Flush()
        {
            if (sha is null)
            {
                return;
            }

            commits.Add(new GitCommit(
                sha,
                shortSha ?? sha[..Math.Min(7, sha.Length)],
                BranchFromDecorations(decorations),
                committedAt,
                email ?? "",
                subject ?? "",
                files,
                insertions,
                deletions));
        }

        foreach (var line in output.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
            {
                continue;
            }

            var fields = trimmed.Split('\u001f');
            if (fields.Length >= 6 && fields[0].Length >= 7 && IsHex(fields[0]))
            {
                Flush();
                sha = fields[0];
                shortSha = fields[1];
                DateTimeOffset.TryParse(
                    fields[2], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out committedAt);
                email = fields[3];
                subject = fields[4];
                decorations = fields[5];
                files = 0;
                insertions = 0;
                deletions = 0;
                continue;
            }

            if (sha is null)
            {
                continue;
            }

            var stats = trimmed.Split('\t');
            if (stats.Length < 3)
            {
                continue;
            }

            files++;
            insertions += ParseNumber(stats[0]);
            deletions += ParseNumber(stats[1]);
        }

        Flush();
        return commits;
    }

    private static string? BranchFromDecorations(string? decorations)
    {
        if (string.IsNullOrWhiteSpace(decorations))
        {
            return null;
        }

        foreach (var raw in decorations.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var value = raw.StartsWith("HEAD -> ", StringComparison.Ordinal) ? raw["HEAD -> ".Length..] : raw;
            if (value.StartsWith("tag: ", StringComparison.Ordinal) || value.StartsWith("origin/", StringComparison.Ordinal))
            {
                continue;
            }

            return value;
        }

        return null;
    }

    private static int ParseNumber(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0;

    private static bool IsHex(string value) => value.All(Uri.IsHexDigit);

    private static async Task<string> RunGitAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new AgentException("Не удалось запустить git.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var text = await output;
        if (process.ExitCode != 0)
        {
            throw new AgentException($"git завершился с кодом {process.ExitCode}: {Truncate(await error)}");
        }

        return text;
    }

    private static string Truncate(string value) =>
        value.Length > 300 ? value[..300] : value;
}
