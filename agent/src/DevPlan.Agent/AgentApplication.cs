using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DevPlan.Agent;

/// <summary>Команды агента: enroll, run, pause/resume, doctor, reconcile, export-outbox, version.</summary>
public sealed class AgentApplication(TextWriter output, TextWriter error)
{
    /// <summary>
    /// Heartbeat отправляется чаще, чем порог «онлайн» на сервере (5 минут), чтобы агент
    /// не мигал offline между снимками сессий.
    /// </summary>
    internal const int HeartbeatIntervalSeconds = 60;

    public async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            PrintHelp();
            return 2;
        }

        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "enroll" => await EnrollAsync(args),
                "run" => await RunLoopAsync(args),
                "pause" => Pause(args, paused: true),
                "resume" => Pause(args, paused: false),
                "doctor" => await DoctorAsync(args),
                "reconcile" => await ReconcileAsync(args),
                "export-outbox" => ExportOutbox(args),
                "version" => Version(),
                "help" or "--help" or "-h" => Help(),
                _ => Unknown(args[0]),
            };
        }
        catch (AgentApiException exception)
        {
            error.WriteLine($"Ошибка API: {exception.Message}" +
                            (exception.Detail is null ? "" : $" {exception.Detail}"));
            return 1;
        }
        catch (AgentException exception)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
        catch (HttpRequestException exception)
        {
            error.WriteLine($"Сервер недоступен: {exception.Message}");
            return 1;
        }
        catch (OperationCanceledException)
        {
            output.WriteLine("Остановлено.");
            return 0;
        }
    }

    private async Task<int> EnrollAsync(string[] args)
    {
        var options = CliOptions.Parse(args, 1);
        var config = ConfigLoader.Load(options.DefaultConfigPath);
        var service = options.Get("service") ?? config.ServiceUrl;
        var code = options.Required("code");
        var paths = new AgentPaths(options.DefaultConfigPath);
        var machineId = MachineIdentity.GetOrCreateMachineId(paths);
        using var client = new IngestClient(service);
        var response = await client.EnrollAsync(
            new EnrollmentRequest(
                code,
                machineId.ToString(),
                MachineIdentity.MachineName,
                MachineIdentity.Os,
                MachineIdentity.Version,
                config.TimeZone),
            CancellationToken.None);
        new CredentialStore(paths).Save(new AgentCredentials(response.AgentId, response.AgentToken));
        output.WriteLine($"Агент зарегистрирован: {response.AgentId}.");
        output.WriteLine($"Сервис: {service}; часовой пояс: {config.TimeZone}; машин: {config.Repositories.Count}.");
        output.WriteLine("Токен сохранён в защищённом хранилище; в конфиг и логи он не записывается.");
        return 0;
    }

    private async Task<int> RunLoopAsync(string[] args)
    {
        var options = CliOptions.Parse(args, 1);
        var config = ConfigLoader.Load(options.DefaultConfigPath);
        var paths = new AgentPaths(options.DefaultConfigPath);
        var credentials = LoadCredentials(paths);
        var log = new AgentLog(paths);
        using var spool = new SpoolStore(paths.SpoolPath(config));
        var once = options.Has("once");
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += handler;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                if (File.Exists(paths.PausePath))
                {
                    output.WriteLine("Агент на паузе (удалите .devplan/paused или выполните resume).");
                    if (once)
                    {
                        return 0;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(60), cancellation.Token);
                    continue;
                }

                var interval = HeartbeatIntervalSeconds;
                try
                {
                    interval = await RunCycleAsync(
                        config, paths, credentials, spool, log, forceScan: once, cancellation.Token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException
                                                  and not AgentException)
                {
                    // Сбой одного цикла не должен останавливать сбор до перезапуска службы.
                    log.Error($"Цикл сбора завершился ошибкой: {exception.Message}");
                    if (once)
                    {
                        return 1;
                    }
                }

                if (once)
                {
                    output.WriteLine($"Один цикл выполнен. Подробности: {paths.LogPath}");
                    return 0;
                }

                await Task.Delay(TimeSpan.FromSeconds(interval), cancellation.Token);
            }
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }

        return 0;
    }

    private async Task<int> RunCycleAsync(
        AgentConfig config,
        AgentPaths paths,
        AgentCredentials credentials,
        SpoolStore spool,
        AgentLog log,
        bool forceScan,
        CancellationToken cancellationToken)
    {
        using var client = new IngestClient(config.ServiceUrl, credentials.AgentToken);
        AgentConfigResponse serverConfig;
        try
        {
            serverConfig = await client.GetConfigAsync(cancellationToken);
            spool.SetState("server_config", JsonSerializer.Serialize(serverConfig, IngestJson.Options));
            if (serverConfig.AgentId != credentials.AgentId)
            {
                credentials = credentials with { AgentId = serverConfig.AgentId };
                new CredentialStore(paths).Save(credentials);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
                                              or AgentApiException { Retryable: true })
        {
            serverConfig = CachedConfig(spool, credentials.AgentId, config);
            log.Warn($"Сервер недоступен, работаем офлайн: {exception.Message}");
        }

        await FlushOutboxAsync(client, spool, log, cancellationToken);
        if (File.Exists(paths.PausePath))
        {
            return HeartbeatIntervalSeconds;
        }

        var now = DateTimeOffset.UtcNow;
        var snapshotInterval = serverConfig.SnapshotIntervalSeconds > 0
            ? serverConfig.SnapshotIntervalSeconds
            : 300;
        var lastScanAt = ReadTimestamp(spool.GetState("last_scan_at"));
        var scanDue = forceScan || IsScanDue(lastScanAt, now, snapshotInterval);
        var events = new List<EventEnvelope>();
        var pendingStates = new List<(string SessionId, SessionState State)>();
        var commits = new List<(string Repository, string Sha)>();
        var lastActivityAt = ReadTimestamp(spool.GetState("last_activity_at"));
        var scannedSessions = 0;

        if (scanDue)
        {
            var scan = new JournalScan();
            var sources = 0;
            try
            {
                if (Directory.Exists(config.ClaudeProjectsDir))
                {
                    scan.Merge(new ClaudeJournalReader(config).Scan(cancellationToken));
                    sources++;
                }
            }
            catch (AgentException exception)
            {
                log.Warn(exception.Message);
            }

            try
            {
                if (File.Exists(config.OpenCodeDb))
                {
                    scan.Merge(new OpenCodeJournalReader(config).Scan(cancellationToken));
                    sources++;
                }
            }
            catch (AgentException exception)
            {
                log.Warn(exception.Message);
            }

            if (sources == 0)
            {
                log.Warn("Не найдены источники сессий: ни журналы Claude Code, ни база OpenCode.");
            }

            var report = new UsageCalculator(serverConfig.IdleGapSeconds, serverConfig.BreakGapSeconds)
                .Calculate(scan);
            scannedSessions = report.Sessions.Count;
            foreach (var session in report.Sessions)
            {
                if (BuildSnapshot(session, config.TimeZone, serverConfig, spool, out var envelope, out var state))
                {
                    events.Add(envelope!);
                    pendingStates.Add((session.SessionId, state!));
                }
            }

            foreach (var repository in config.Repositories)
            {
                try
                {
                    var since = CommitSince(spool, repository);
                    var found = await new GitScanner().ScanAsync(repository, since, cancellationToken);
                    foreach (var commit in found)
                    {
                        if (spool.HasCommit(repository.RepositoryUrl, commit.Sha))
                        {
                            continue;
                        }

                        events.Add(CommitEvent(commit, repository, serverConfig));
                        commits.Add((repository.RepositoryUrl, commit.Sha));
                    }

                    spool.SetState($"commit_scan:{repository.RepositoryUrl}", DateTimeOffset.UtcNow.ToString("O"));
                }
                catch (AgentException exception)
                {
                    log.Warn(exception.Message);
                }
            }

            var latest = report.Sessions
                .SelectMany(s => s.Turns.Select(t => t.EndedAt))
                .Select(end => (DateTimeOffset?)end)
                .Max();
            lastActivityAt = latest ?? lastActivityAt;
            spool.SetState("last_scan_at", now.ToString("O"));
            if (lastActivityAt is { } activity)
            {
                spool.SetState("last_activity_at", activity.ToString("O"));
            }
        }

        var pendingBefore = spool.CountPending();
        events.Add(HeartbeatEvent(
            config,
            null,
            null,
            lastActivityAt,
            pendingBefore,
            serverConfig));
        if (scanDue)
        {
            log.Info($"Собрано сессий: {scannedSessions}, событий: {events.Count}");
        }

        var queued = EnqueueEvents(spool, credentials.AgentId, events, serverConfig.BatchMaxEvents, serverConfig.BatchMaxBytes);
        if (queued)
        {
            foreach (var (sessionId, state) in pendingStates)
            {
                spool.SetSessionState(sessionId, state, DateTimeOffset.UtcNow);
            }

            foreach (var (repository, sha) in commits)
            {
                spool.MarkCommit(repository, sha);
            }
        }

        await FlushOutboxAsync(client, spool, log, cancellationToken);
        return HeartbeatIntervalSeconds;
    }

    /// <summary>Снимки сессий собираются по интервалу с сервера, heartbeat — чаще.</summary>
    internal static bool IsScanDue(DateTimeOffset? lastScanAt, DateTimeOffset now, int snapshotIntervalSeconds)
    {
        if (lastScanAt is null)
        {
            return true;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(1, snapshotIntervalSeconds));
        return now - lastScanAt.Value >= interval;
    }

    private static DateTimeOffset? ReadTimestamp(string? value) =>
        DateTimeOffset.TryParse(
            value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : null;


    internal static bool BuildSnapshot(
        SessionUsage session,
        string timezone,
        AgentConfigResponse serverConfig,
        SpoolStore spool,
        out EventEnvelope? envelope,
        out SessionState? state)
    {
        envelope = null;
        state = null;
        var draft = new SessionSnapshot(
            session.SessionId,
            session.SessionId,
            session.ProjectKey,
            session.RepositoryUrl,
            session.StartedAt,
            session.EndedAt,
            timezone,
            1,
            session.IsFinal,
            MachineIdentity.Version,
            new SessionTotals(
                session.Turns.Count,
                session.ActiveSeconds,
                session.WaitSeconds,
                session.BreakSeconds,
                session.Tokens,
                session.SubagentTokens),
            session.Models,
            session.BranchTokens,
            [.. session.Turns.Select(turn => new TurnSnapshot(
                turn.TurnId,
                turn.Seq,
                turn.StartedAt,
                turn.EndedAt,
                turn.Branch,
                turn.StageKey,
                turn.Model,
                false,
                turn.ActiveSeconds,
                turn.WaitSeconds,
                turn.BreakSeconds,
                turn.BeforeWaitSeconds,
                turn.BeforeBreakSeconds,
                turn.Tokens,
                turn.ToolCalls,
                serverConfig.Privacy.SendToolNames ? [.. turn.ToolNames] : null))]);
        var hash = Hash(JsonSerializer.Serialize(draft, IngestJson.Options));
        var previous = spool.GetSessionState(session.SessionId);
        if (previous is not null && string.Equals(previous.Hash, hash, StringComparison.Ordinal))
        {
            return false;
        }

        var revision = (previous?.Revision ?? 0) + 1;
        envelope = new EventEnvelope
        {
            EventId = Guid.CreateVersion7().ToString(),
            Type = "session.snapshot",
            OccurredAt = session.EndedAt,
            Payload = draft with { Revision = revision },
        };
        state = new SessionState(revision, hash, session.IsFinal);
        return true;
    }

    private static EventEnvelope CommitEvent(
        GitCommit commit, RepositoryConfig repository, AgentConfigResponse serverConfig) =>
        new()
        {
            EventId = Guid.CreateVersion7().ToString(),
            Type = "commit.created",
            OccurredAt = commit.CommittedAt,
            Payload = new CommitPayload(
                commit.Sha,
                commit.ShortSha,
                repository.ProjectKey,
                repository.RepositoryUrl,
                commit.Branch,
                commit.CommittedAt,
                serverConfig.Privacy.SendCommitAuthor ? commit.AuthorEmail : null,
                serverConfig.Privacy.SendCommitSubject ? commit.Subject : null,
                commit.FilesChanged,
                commit.Insertions,
                commit.Deletions),
        };

    private static EventEnvelope HeartbeatEvent(
        AgentConfig config,
        TurnUsage? turn,
        SessionUsage? session,
        DateTimeOffset? lastEventAt,
        int queueSize,
        AgentConfigResponse serverConfig) =>
        new()
        {
            EventId = Guid.CreateVersion7().ToString(),
            Type = "agent.heartbeat",
            OccurredAt = DateTimeOffset.UtcNow,
            Payload = new HeartbeatPayload(
                MachineIdentity.Version,
                lastEventAt is not null && DateTimeOffset.UtcNow - lastEventAt < TimeSpan.FromMinutes(5)
                    ? "active"
                    : "idle",
                session?.ProjectKey,
                turn?.Branch,
                session?.SessionId,
                queueSize,
                lastEventAt,
                0),
        };

    private bool EnqueueEvents(
        SpoolStore spool, Guid agentId, List<EventEnvelope> events, int maxEvents, int maxBytes)
    {
        if (events.Count == 0)
        {
            return false;
        }

        var batches = new List<List<EventEnvelope>>();
        var current = new List<EventEnvelope>();
        var currentBytes = 0;
        foreach (var envelope in events)
        {
            var size = JsonSerializer.SerializeToUtf8Bytes(envelope, IngestJson.Options).Length;
            if (size > maxBytes)
            {
                error.WriteLine($"Событие {envelope.Type} больше лимита батча и не отправлено.");
                continue;
            }

            if (current.Count > 0 && (current.Count >= maxEvents || currentBytes + size > maxBytes))
            {
                batches.Add(current);
                current = [];
                currentBytes = 0;
            }

            current.Add(envelope);
            currentBytes += size;
        }

        if (current.Count > 0)
        {
            batches.Add(current);
        }

        var now = DateTimeOffset.UtcNow;
        var queued = false;
        foreach (var batchEvents in batches)
        {
            var batch = new BatchRequest
            {
                AgentId = agentId,
                BatchId = Guid.CreateVersion7().ToString(),
                SentAt = now,
                Events = batchEvents,
            };
            var payload = JsonSerializer.Serialize(batch, IngestJson.Options);
            spool.Enqueue(batch.BatchId, payload, now);
            queued = true;
        }

        return queued;
    }

    private async Task FlushOutboxAsync(
        IngestClient client, SpoolStore spool, AgentLog log, CancellationToken cancellationToken)
    {
        foreach (var item in spool.Pending(DateTimeOffset.UtcNow, 20))
        {
            BatchRequest? batch;
            try
            {
                batch = JsonSerializer.Deserialize<BatchRequest>(item.Payload, IngestJson.Options);
            }
            catch (JsonException)
            {
                spool.Complete(item.Id);
                log.Error("Батч в очереди повреждён и удалён.");
                continue;
            }

            if (batch is null)
            {
                spool.Complete(item.Id);
                continue;
            }

            try
            {
                var response = await client.SendBatchAsync(batch, cancellationToken);
                spool.Complete(item.Id);
                log.Info($"Батч {response.BatchId}: принято {response.Accepted}, дублей {response.Duplicates}, отклонено {response.Rejected.Count}.");
                foreach (var rejected in response.Rejected)
                {
                    log.Error(
                        $"Событие {rejected.EventId} отклонено: {rejected.Code} {rejected.Message}");
                }
            }
            catch (AgentApiException exception) when (exception.Retryable)
            {
                var delay = Math.Min(300, Math.Pow(2, item.Attempts));
                spool.Fail(item.Id, $"{exception.Code}: {exception.Message}", DateTimeOffset.UtcNow.AddSeconds(delay));
                log.Warn($"Батч {item.BatchId} отложен на {delay:0} с: {exception.Message}");
                break;
            }
            catch (AgentApiException exception) when (exception.StatusCode is System.Net.HttpStatusCode.Unauthorized
                or System.Net.HttpStatusCode.Forbidden)
            {
                log.Error($"Агент не авторизован: {exception.Message}");
                throw new AgentException("Токен агента недействителен или отозван. Зарегистрируйте устройство заново.");
            }
            catch (AgentApiException exception)
            {
                spool.Complete(item.Id);
                log.Error($"Батч {item.BatchId} отклонён сервером: {exception.Code} {exception.Message}");
            }
            catch (HttpRequestException exception)
            {
                var delay = Math.Min(300, Math.Pow(2, item.Attempts));
                spool.Fail(item.Id, exception.Message, DateTimeOffset.UtcNow.AddSeconds(delay));
                log.Warn($"Сервер недоступен, батч {item.BatchId} отложен: {exception.Message}");
                break;
            }
        }
    }

    private async Task<int> DoctorAsync(string[] args)
    {
        var options = CliOptions.Parse(args, 1);
        var config = ConfigLoader.Load(options.DefaultConfigPath);
        var paths = new AgentPaths(options.DefaultConfigPath);
        var credentials = new CredentialStore(paths).Load();
        using var spool = new SpoolStore(paths.SpoolPath(config));
        output.WriteLine($"Агент DevPlan {MachineIdentity.Version}, конфиг {paths.ConfigPath}");
        output.WriteLine($"Сервис: {config.ServiceUrl}");
        output.WriteLine($"Токен: {(credentials is null ? "нет — выполните enroll" : $"есть, агент {credentials.AgentId}")}");
        output.WriteLine($"Claude Code: {config.ClaudeProjectsDir}, файлов: {CountJournals(config.ClaudeProjectsDir)}");
        output.WriteLine(
            $"OpenCode: {config.OpenCodeDb}, база: {(File.Exists(config.OpenCodeDb) ? "есть" : "нет")}");
        foreach (var repository in config.Repositories)
        {
            var git = Directory.Exists(Path.Combine(repository.Path, ".git"));
            output.WriteLine($"Репозиторий {repository.ProjectKey}: {(Directory.Exists(repository.Path) ? "есть" : "нет")}, git: {(git ? "есть" : "нет")}");
        }

        output.WriteLine($"Очередь: {spool.CountPending()} батчей; пауза: {(File.Exists(paths.PausePath) ? "да" : "нет")}");
        using var client = new IngestClient(config.ServiceUrl, credentials?.AgentToken);
        try
        {
            var health = await client.GetHealthAsync(CancellationToken.None);
            var skew = (DateTimeOffset.UtcNow - health.ServerTime).TotalMilliseconds;
            output.WriteLine($"Сервер: {health.Status}; расхождение часов: {skew:0} мс");
        }
        catch (Exception exception) when (exception is HttpRequestException or AgentApiException)
        {
            output.WriteLine($"Сервер: недоступен ({exception.Message})");
        }

        return 0;
    }

    private async Task<int> ReconcileAsync(string[] args)
    {
        var options = CliOptions.Parse(args, 1);
        var config = ConfigLoader.Load(options.DefaultConfigPath);
        var branch = options.Required("branch");
        var from = DateOnly.ParseExact(options.Required("from"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(options.Required("to"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (to < from)
        {
            throw new AgentException("--to не может быть раньше --from.");
        }

        var scan = new ClaudeJournalReader(config).Scan();
        var report = new UsageCalculator().Calculate(scan);
        var timezone = TimeZoneInfo.FindSystemTimeZoneById(config.TimeZone);
        var turns = report.Sessions
            .SelectMany(s => s.Turns)
            .Where(t => BranchMatches(t.Branch, branch) && InRange(t.StartedAt, from, to, timezone))
            .ToList();
        var gaps = report.Sessions
            .SelectMany(s => s.Gaps)
            .Where(g => BranchMatches(g.Branch, branch) && InRange(g.Time, from, to, timezone))
            .ToList();
        var tokens = scan.Tokens
            .Where(t => BranchMatches(t.Branch, branch) && InRange(t.Timestamp, from, to, timezone))
            .Aggregate(TokenTotals.Zero, (sum, t) => sum.Add(t.Tokens));
        var local = new ReconciliationResponse(
            branch,
            from,
            to,
            turns.Select(t => t.SessionId).Distinct().Count(),
            turns.Count,
            turns.Sum(t => t.ActiveSeconds),
            turns.Sum(t => t.WaitSeconds) + gaps.Sum(g => g.WaitSeconds),
            turns.Sum(t => t.BreakSeconds) + gaps.Sum(g => g.BreakSeconds),
            tokens);
        ReconciliationResponse? server = null;
        if (!options.Has("local") && !branch.Contains('*') && !branch.Contains('?'))
        {
            var credentials = LoadCredentials(new AgentPaths(options.DefaultConfigPath));
            using var client = new IngestClient(config.ServiceUrl, credentials.AgentToken);
            try
            {
                server = await client.GetReconciliationAsync(branch, from, to, CancellationToken.None);
            }
            catch (AgentApiException exception)
            {
                error.WriteLine($"Серверная сверка недоступна: {exception.Message}");
            }
        }

        if (options.Has("json"))
        {
            output.WriteLine(JsonSerializer.Serialize(new
            {
                local,
                server,
                turns = turns.Select(t => new
                {
                    session = t.SessionId,
                    branch = t.Branch,
                    start = t.StartedAt,
                    end = t.EndedAt,
                    active = t.ActiveSeconds,
                    wait = t.WaitSeconds,
                    @break = t.BreakSeconds,
                }),
                gaps = gaps.Select(g => new
                {
                    session = g.SessionId,
                    branch = g.Branch,
                    time = g.Time,
                    wait = g.WaitSeconds,
                    @break = g.BreakSeconds,
                }),
            }, IngestJson.Options));
            return 0;
        }

        output.WriteLine($"Период: {from:dd.MM.yyyy}–{to:dd.MM.yyyy}, ветка {branch}");
        output.WriteLine("Метрика          Локально        Сервер          Разница");
        WriteMetric("Сессии", local.Sessions, server?.Sessions);
        WriteMetric("Ходы", local.Turns, server?.Turns);
        WriteMetric("Токены", local.Tokens.Total, server?.Tokens.Total);
        WriteMetric("Активное время", local.ActiveSeconds, server?.ActiveSeconds, seconds: true);
        WriteMetric("Ожидание", local.WaitSeconds, server?.WaitSeconds, seconds: true);
        WriteMetric("Перерывы", local.BreakSeconds, server?.BreakSeconds, seconds: true);
        return 0;
    }

    private int ExportOutbox(string[] args)
    {        var options = CliOptions.Parse(args, 1);
        var config = ConfigLoader.Load(options.DefaultConfigPath);
        using var spool = new SpoolStore(new AgentPaths(options.DefaultConfigPath).SpoolPath(config));
        output.WriteLine($"В очереди: {spool.CountPending()} батчей. Содержимое не выводится.");
        return 0;
    }

    private int Pause(string[] args, bool paused)
    {
        var options = CliOptions.Parse(args, 1);
        var paths = new AgentPaths(options.DefaultConfigPath);
        paths.EnsureStateDirectory();
        if (paused)
        {
            File.WriteAllText(paths.PausePath, DateTimeOffset.UtcNow.ToString("O"));
            output.WriteLine("Агент поставлен на паузу.");
        }
        else
        {
            if (File.Exists(paths.PausePath))
            {
                File.Delete(paths.PausePath);
            }

            output.WriteLine("Агент возобновлён.");
        }

        return 0;
    }

    private int Version()
    {
        output.WriteLine($"DevPlan.Agent {MachineIdentity.Version} ({Environment.OSVersion})");
        return 0;
    }

    private int Help()
    {
        PrintHelp();
        return 0;
    }

    private int Unknown(string command)
    {
        error.WriteLine($"Неизвестная команда: {command}");
        PrintHelp();
        return 2;
    }

    private void PrintHelp() =>
        output.WriteLine("""
            DevPlan Agent — сбор метаданных Claude Code.
              enroll --code <код> [--service <url>] [--config <path>]
              run [--once] [--config <path>]
              pause | resume
              doctor
              reconcile --branch <ветка> --from yyyy-MM-dd --to yyyy-MM-dd [--local] [--json]
              export-outbox
              version
            """);

    private static AgentCredentials LoadCredentials(AgentPaths paths) =>
        new CredentialStore(paths).Load()
        ?? throw new AgentException("Агент не зарегистрирован. Выполните enroll --code <код>.");

    private static AgentConfigResponse CachedConfig(
        SpoolStore spool, Guid agentId, AgentConfig config)
    {
        var cached = spool.GetState("server_config");
        if (cached is not null)
        {
            try
            {
                var value = JsonSerializer.Deserialize<AgentConfigResponse>(cached, IngestJson.Options);
                if (value is not null)
                {
                    return value with { AgentId = agentId };
                }
            }
            catch (JsonException)
            {
                // Используем значения по умолчанию.
            }
        }

        return new AgentConfigResponse(
            "1.0",
            agentId,
            60,
            300,
            300,
            1800,
            500,
            1_048_576,
            "0.1.0",
            new PrivacyResponse(
                config.Privacy.SendCommitSubject,
                config.Privacy.SendCommitAuthor,
                config.Privacy.SendToolNames),
            [],
            DateTimeOffset.UtcNow);
    }

    private static DateTimeOffset CommitSince(SpoolStore spool, RepositoryConfig repository)
    {
        var key = $"commit_scan:{repository.RepositoryUrl}";
        var value = spool.GetState(key);
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.AddDays(-1)
            : DateTimeOffset.UtcNow.AddDays(-30);
    }

    private static bool BranchMatches(string? branch, string pattern)
    {
        var value = string.IsNullOrWhiteSpace(branch) ? "(нет ветки)" : branch;
        if (!pattern.Contains('*') && !pattern.Contains('?'))
        {
            return string.Equals(value, pattern, StringComparison.Ordinal);
        }

        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal)
            .Replace("\\?", ".", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(value, regex, RegexOptions.CultureInvariant);
    }

    private static bool InRange(
        DateTimeOffset time, DateOnly from, DateOnly to, TimeZoneInfo timezone)
    {
        var local = TimeZoneInfo.ConvertTime(time, timezone);
        var date = DateOnly.FromDateTime(local.DateTime);
        return date >= from && date <= to;
    }

    private void WriteMetric(string name, double local, double? server, bool seconds = false)
    {
        var localText = seconds ? FormatDuration(local) : local.ToString("N0", CultureInfo.InvariantCulture);
        var serverText = server is null ? "—" : seconds ? FormatDuration(server.Value) : server.Value.ToString("N0", CultureInfo.InvariantCulture);
        var diff = server is null || local == 0 ? "—" : $"{(server.Value - local) / local * 100:+0.0;-0.0;0}%";
        output.WriteLine($"{name,-16} {localText,15} {serverText,15} {diff,15}");
    }

    private static string FormatDuration(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Round(seconds));
        return $"{(int)span.TotalHours} ч {span.Minutes:00} мин";
    }

    private static int CountJournals(string root)
    {
        try
        {
            return Directory.Exists(root) ? Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories).Count() : 0;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
