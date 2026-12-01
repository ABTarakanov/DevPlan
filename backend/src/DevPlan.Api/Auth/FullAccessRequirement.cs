using System.Security.Claims;
using DevPlan.Api.Security;
using Microsoft.AspNetCore.Authorization;

namespace DevPlan.Api.Auth;

/// <summary>
/// Полный вход (политика <see cref="AuthPolicies.FullAccess"/> — по умолчанию и запасная): сессия со вторым фактором
/// (claim <c>amr=mfa</c>) или — только пока администратор выключил второй фактор — по паролю. Включили обратно — сессии
/// по паролю закрываются насовсем (<see cref="SessionValidator"/>), сессии шага подключения фактора — 403 к данным.
/// </summary>
internal sealed class FullAccessRequirement : IAuthorizationRequirement;

internal sealed class FullAccessHandler(SecuritySettingsStore settings, IHttpContextAccessor httpContextAccessor)
    : AuthorizationHandler<FullAccessRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, FullAccessRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        if (HasMultiFactor(context.User))
        {
            context.Succeed(requirement);
            return;
        }

        var cancellationToken = httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;
        if (!await settings.IsTwoFactorRequiredAsync(cancellationToken))
        {
            context.Succeed(requirement);
        }
    }

    public static bool HasMultiFactor(ClaimsPrincipal user) =>
        user.HasClaim(AuthClaims.AuthenticationMethod, AuthClaims.MultiFactor);
}
