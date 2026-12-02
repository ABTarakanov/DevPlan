using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace DevPlan.Agent;

/// <summary>Локальная конфигурация агента (devplan.yaml). Токен здесь не хранится.</summary>
public sealed class AgentConfig
{
    public string ServiceUrl { get; set; } = "http://localhost:5081";

    public string TimeZone { get; set; } = "Europe/Moscow";

    public string ClaudeProjectsDir { get; set; } = "";

    /// <summary>База OpenCode (SQLite). Пусто — стандартный путь <c>~/.local/share/opencode/opencode.db</c>.</summary>
    /// <remarks>
    /// Псевдоним обязателен: <c>UnderscoredNamingConvention</c> превращает <c>OpenCodeDb</c> в
    /// <c>open_code_db</c>, а контракт и пример конфига используют <c>opencode_db</c>. Без псевдонима
    /// ключ молча игнорировался и агент читал OpenCode по стандартному пути.
    /// </remarks>
    [YamlMember(Alias = "opencode_db")]
    public string OpenCodeDb { get; set; } = "";

    public List<RepositoryConfig> Repositories { get; set; } = [];

    public SpoolConfig Spool { get; set; } = new();

    public PrivacyConfig Privacy { get; set; } = new();
}

public sealed class RepositoryConfig
{
    public string Path { get; set; } = "";

    public string ProjectKey { get; set; } = "";

    public string RepositoryUrl { get; set; } = "";

    public string StagePattern { get; set; } = @"^stage/(?<key>[0-9]+[a-z]?)-";

    public string FixPattern { get; set; } = @"^fix/(?<key>.+)$";
}

public sealed class SpoolConfig
{
    public string Path { get; set; } = ".devplan/spool.db";

    public int MaxMb { get; set; } = 100;

    public int MaxDays { get; set; } = 30;
}

public sealed class PrivacyConfig
{
    public bool SendCommitSubject { get; set; } = true;

    public bool SendCommitAuthor { get; set; } = true;

    public bool SendToolNames { get; set; }
}

/// <summary>Загрузка YAML и вычисление путей состояния рядом с конфигом.</summary>
public static class ConfigLoader
{
    public static AgentConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new AgentException($"Не найден конфиг агента: {path}. Скопируйте devplan.example.yaml в devplan.yaml.");
        }

        var yaml = File.ReadAllText(path, Encoding.UTF8);
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();
        var config = deserializer.Deserialize<AgentConfig>(yaml) ?? new AgentConfig();
        config.ServiceUrl = config.ServiceUrl.TrimEnd('/');
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(config.ClaudeProjectsDir))
        {
            config.ClaudeProjectsDir = Path.Combine(profile, ".claude", "projects");
        }

        if (string.IsNullOrWhiteSpace(config.OpenCodeDb))
        {
            config.OpenCodeDb = Path.Combine(profile, ".local", "share", "opencode", "opencode.db");
        }

        if (string.IsNullOrWhiteSpace(config.TimeZone))
        {
            config.TimeZone = "Europe/Moscow";
        }

        if (config.Repositories.Count == 0)
        {
            throw new AgentException("В devplan.yaml не задан ни один репозиторий.");
        }

        foreach (var repository in config.Repositories)
        {
            if (string.IsNullOrWhiteSpace(repository.Path) || string.IsNullOrWhiteSpace(repository.ProjectKey)
                || string.IsNullOrWhiteSpace(repository.RepositoryUrl))
            {
                throw new AgentException("У каждого репозитория должны быть path, project_key и repository_url.");
            }
        }

        return config;
    }
}

/// <summary>Пути состояния агента: токен, spool, machine id, пауза, логи.</summary>
public sealed class AgentPaths
{
    public AgentPaths(string configPath)
    {
        ConfigPath = System.IO.Path.GetFullPath(configPath);
        var directory = System.IO.Path.GetDirectoryName(ConfigPath)!;
        StateDirectory = System.IO.Path.Combine(directory, ".devplan");
    }

    public string ConfigPath { get; }

    public string StateDirectory { get; }

    public string TokenPath => System.IO.Path.Combine(StateDirectory, "agent.token");

    public string MachineIdPath => System.IO.Path.Combine(StateDirectory, "machine.id");

    public string PausePath => System.IO.Path.Combine(StateDirectory, "paused");

    public string LogPath => System.IO.Path.Combine(StateDirectory, "agent.log");

    public string SpoolPath(AgentConfig config) =>
        System.IO.Path.IsPathRooted(config.Spool.Path)
            ? config.Spool.Path
            : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(ConfigPath)!, config.Spool.Path);

    public void EnsureStateDirectory() => Directory.CreateDirectory(StateDirectory);
}

/// <summary>Токен агента в защищённом хранилище. На Windows — DPAPI CurrentUser; на других ОС — файл 0600.</summary>
public sealed class CredentialStore(AgentPaths paths)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public AgentCredentials? Load()
    {
        if (!File.Exists(paths.TokenPath))
        {
            return null;
        }

        try
        {
            var stored = File.ReadAllBytes(paths.TokenPath);
            var json = OperatingSystem.IsWindows()
                ? ProtectedData.Unprotect(stored, null, DataProtectionScope.CurrentUser)
                : stored;
            return JsonSerializer.Deserialize<AgentCredentials>(json, JsonOptions);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            throw new AgentException("Не удалось прочитать токен агента. Выполните регистрацию заново.");
        }
    }

    public void Save(AgentCredentials credentials)
    {
        paths.EnsureStateDirectory();
        var json = JsonSerializer.SerializeToUtf8Bytes(credentials, JsonOptions);
        var stored = OperatingSystem.IsWindows()
            ? ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser)
            : json;
        File.WriteAllBytes(paths.TokenPath, stored);
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(paths.TokenPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch (PlatformNotSupportedException)
            {
                // На Windows эта ветка не выполняется; на экзотической ФС права не выставить — не блокируем работу.
            }
        }
    }
}

public sealed record AgentCredentials(Guid AgentId, string AgentToken);

/// <summary>Стабильный идентификатор машины и её описание для регистрации.</summary>
public static class MachineIdentity
{
    public static Guid GetOrCreateMachineId(AgentPaths paths)
    {
        paths.EnsureStateDirectory();
        if (File.Exists(paths.MachineIdPath)
            && Guid.TryParse(File.ReadAllText(paths.MachineIdPath).Trim(), out var existing))
        {
            return existing;
        }

        var id = Guid.NewGuid();
        File.WriteAllText(paths.MachineIdPath, id.ToString());
        return id;
    }

    public static string MachineName => Environment.MachineName;

    public static string Os => RuntimeInformation.OSDescription;

    public static string Version =>
        Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.1.0";
}

/// <summary>Локальный лог без промптов, кода и токенов; ротация по размеру.</summary>
public sealed class AgentLog(AgentPaths paths)
{
    private const long MaxBytes = 5 * 1024 * 1024;

    private readonly object gate = new();

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        lock (gate)
        {
            try
            {
                paths.EnsureStateDirectory();
                if (File.Exists(paths.LogPath) && new FileInfo(paths.LogPath).Length > MaxBytes)
                {
                    var old = paths.LogPath + ".1";
                    File.Move(paths.LogPath, old, overwrite: true);
                }

                File.AppendAllText(
                    paths.LogPath,
                    $"{DateTimeOffset.UtcNow:O} {level} {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
            catch (IOException)
            {
                // Диагностика не должна ронять сбор данных.
            }
        }
    }
}

public sealed class AgentException(string message) : Exception(message);
