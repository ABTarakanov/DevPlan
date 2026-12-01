using System.Security.Claims;
using System.Text.Encodings.Web;
using DevPlan.Api.Ingest;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Ingest;

/// <summary>Схема аутентификации агента: Bearer-токен, scopes и привязка к пользователю/машине.</summary>
public static class AgentAuth
{
    public const string Scheme = "AgentToken";

    public const string IngestPolicy = "AgentIngest";

    public const string ConfigPolicy = "AgentConfig";

    public const string AgentIdClaim = "agent_id";

    public const string UserIdClaim = "user_id";

    public const string ScopeClaim = "scope";

    public const string AuthenticatedAgentItem = "DevPlan.AuthenticatedAgent";
}

internal sealed class AgentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return AuthenticateResult.NoResult();
        }

        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.Fail("Ожидается Bearer-токен агента.");
        }

        var token = header["Bearer ".Length..].Trim();
        var service = Context.RequestServices.GetRequiredService<AgentTokenService>();
        var authenticated = await service.AuthenticateAsync(token, requiredScope: null, Context.RequestAborted);
        if (authenticated is null)
        {
            return AuthenticateResult.Fail("Токен агента недействителен.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, authenticated.Agent.Id.ToString()),
            new(AgentAuth.AgentIdClaim, authenticated.Agent.Id.ToString()),
            new(AgentAuth.UserIdClaim, authenticated.Agent.UserId.ToString()),
            new(ClaimTypes.Name, authenticated.User.UserName ?? ""),
        };
        claims.AddRange(authenticated.Token.Scopes
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(scope => new Claim(AgentAuth.ScopeClaim, scope)));

        var identity = new ClaimsIdentity(claims, AgentAuth.Scheme);
        Context.Items[AgentAuth.AuthenticatedAgentItem] = authenticated;
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), AgentAuth.Scheme));
    }
}
