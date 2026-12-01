using System.Security.Cryptography;
using System.Text;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Ingest;

/// <summary>Одноразовые коды регистрации и долговременные токены агентов.</summary>
public sealed partial class AgentTokenService(
    DevPlanDbContext db,
    Microsoft.Extensions.Options.IOptions<HarnessOptions> options,
    TimeProvider clock,
    ILogger<AgentTokenService> logger)
{
    public const string EnrollmentPrefix = "dp_enroll_";

    public const string AgentPrefix = "dp_agent_";

    public const string IngestScope = "ingest:write";

    public const string ConfigScope = "config:read";

    public async Task<(string Code, DateTimeOffset ExpiresAt)> CreateEnrollmentCodeAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var code = EnrollmentPrefix + RandomToken(options.Value.EnrollmentCodeBytes);
        var expiresAt = now.Add(options.Value.EnrollmentCodeLifetime);
        db.EnrollmentTokens.Add(new EnrollmentToken
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            TokenHash = Hash(code),
            CreatedAt = now,
            ExpiresAt = expiresAt,
        });
        await db.SaveChangesAsync(cancellationToken);
        LogEnrollmentCodeCreated(logger, userId);
        return (code, expiresAt);
    }

    public async Task<EnrollmentResult> EnrollAsync(EnrollmentRequest request, CancellationToken cancellationToken)
    {
        var hash = Hash(request.EnrollmentToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var enrollment = await db.EnrollmentTokens
            .FromSqlInterpolated($"select * from enrollment_tokens where token_hash = {hash} for update")
            .SingleOrDefaultAsync(cancellationToken);

        if (enrollment is null)
        {
            return EnrollmentResult.Failed(EnrollmentFailure.InvalidCode);
        }

        var now = clock.GetUtcNow();
        if (enrollment.UsedAt is not null)
        {
            return EnrollmentResult.Failed(EnrollmentFailure.AlreadyUsed);
        }

        if (enrollment.ExpiresAt <= now)
        {
            return EnrollmentResult.Failed(EnrollmentFailure.Expired);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == enrollment.UserId, cancellationToken);
        if (user is null || user.IsBlocked)
        {
            return EnrollmentResult.Failed(EnrollmentFailure.UserUnavailable);
        }

        var agent = new Agent
        {
            Id = Guid.CreateVersion7(now),
            UserId = user.Id,
            MachineId = Trim(request.MachineId, Agent.MachineIdMaxLength),
            Name = Trim(request.MachineName, Agent.NameMaxLength),
            Os = Trim(request.Os, Agent.OsMaxLength),
            Version = Trim(request.AgentVersion, Agent.VersionMaxLength),
            TimeZone = Trim(request.Timezone, Agent.TimeZoneMaxLength),
            CreatedAt = now,
            LastSeenAt = now,
            LastHeartbeatAt = now,
            LastStatus = "active",
            Status = AgentStatus.Active,
        };
        var token = AgentPrefix + RandomToken(options.Value.AgentTokenBytes);
        var tokenExpiresAt = now.Add(options.Value.AgentTokenLifetime);
        db.Agents.Add(agent);
        db.AgentTokens.Add(new AgentToken
        {
            Id = Guid.CreateVersion7(now),
            AgentId = agent.Id,
            TokenPrefix = Prefix(token),
            TokenHash = Hash(token),
            Scopes = $"{IngestScope} {ConfigScope}",
            CreatedAt = now,
            ExpiresAt = tokenExpiresAt,
        });
        enrollment.UsedAt = now;
        enrollment.UsedByAgentId = agent.Id;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogAgentEnrolled(logger, agent.Id, user.Id, agent.MachineId);
        return EnrollmentResult.Success(agent.Id, token, tokenExpiresAt);
    }

    public async Task<AuthenticatedAgent?> AuthenticateAsync(string token, string? requiredScope, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var hash = Hash(token);
        var now = clock.GetUtcNow();
        var found = await db.AgentTokens
            .Include(t => t.Agent)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (found is null || found.RevokedAt is not null || found.ExpiresAt <= now
            || found.Agent.Status != AgentStatus.Active)
        {
            return null;
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == found.Agent.UserId, cancellationToken);
        if (user is null || user.IsBlocked)
        {
            return null;
        }

        if (requiredScope is not null
            && !found.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Contains(requiredScope, StringComparer.Ordinal))
        {
            return null;
        }

        return new AuthenticatedAgent(found.Agent, user, found);
    }

    public async Task<bool> RevokeAgentAsync(Guid agentId, Guid? actorId, CancellationToken cancellationToken)
    {
        var agent = await db.Agents.SingleOrDefaultAsync(a => a.Id == agentId, cancellationToken);
        if (agent is null)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        agent.Status = AgentStatus.Revoked;
        agent.RevokedAt = now;
        foreach (var token in await db.AgentTokens
                     .Where(t => t.AgentId == agentId && t.RevokedAt == null)
                     .ToListAsync(cancellationToken))
        {
            token.RevokedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        LogAgentRevoked(logger, agentId, actorId);
        return true;
    }

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static string Prefix(string token) =>
        token[..Math.Min(AgentToken.PrefixMaxLength, token.Length)];

    private static string RandomToken(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string Trim(string value, int maxLength) =>
        (value ?? "").Trim() is var trimmed && trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;

    [LoggerMessage(LogLevel.Information, "Создан код регистрации агента для пользователя {UserId}")]
    private static partial void LogEnrollmentCodeCreated(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Information, "Агент {AgentId} зарегистрирован пользователем {UserId}, машина {MachineId}")]
    private static partial void LogAgentEnrolled(ILogger logger, Guid agentId, Guid userId, string machineId);

    [LoggerMessage(LogLevel.Warning, "Агент {AgentId} отозван; администратор {ActorId}")]
    private static partial void LogAgentRevoked(ILogger logger, Guid agentId, Guid? actorId);
}

public sealed record EnrollmentResult(
    bool Succeeded,
    EnrollmentFailure? Failure,
    Guid? AgentId,
    string? AgentToken,
    DateTimeOffset? TokenExpiresAt)
{
    public static EnrollmentResult Success(Guid agentId, string token, DateTimeOffset expiresAt) =>
        new(true, null, agentId, token, expiresAt);

    public static EnrollmentResult Failed(EnrollmentFailure failure) =>
        new(false, failure, null, null, null);
}

public enum EnrollmentFailure
{
    InvalidCode,
    AlreadyUsed,
    Expired,
    UserUnavailable,
}

public sealed record AuthenticatedAgent(Agent Agent, AppUser User, AgentToken Token);
