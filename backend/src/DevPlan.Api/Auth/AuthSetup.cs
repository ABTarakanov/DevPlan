using DevPlan.Api.Security;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DevPlan.Api.Auth;

/// <summary>
/// Вход: ASP.NET Core Identity, логин + пароль + TOTP (администратор может выключить его для всех в настройках),
/// cookie сессии (<c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Strict</c>). Cookie ставит API; браузер получает её через web (BFF).
/// </summary>
internal static class AuthSetup
{
    public const string SessionCookieName = "__Host-devplan_session";

    public const string TwoFactorCookieName = "__Host-devplan_2fa";

    public const int PasswordMinLength = 12;

    public const int MaxFailedAttempts = 5;

    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    public static readonly TimeSpan TwoFactorStepLifetime = TimeSpan.FromMinutes(5);

    /// <summary>Допустимые символы логина: латиница, цифры, точка, дефис, подчёркивание.</summary>
    public const string UserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-";

    public static IServiceCollection AddDevPlanAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);

        var dataProtection = services.AddDataProtection().SetApplicationName("DevPlan");
        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        services
            .AddIdentityCore<AppUser>(options =>
            {
                options.Password.RequiredLength = PasswordMinLength;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = MaxFailedAttempts;
                options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;

                options.User.AllowedUserNameCharacters = UserNameCharacters;
                options.User.RequireUniqueEmail = false;
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<DevPlanDbContext>()
            .AddSignInManager()
            .AddTokenProvider<TotpAuthenticatorTokenProvider>(TokenOptions.DefaultAuthenticatorProvider)
            .AddErrorDescriber<RussianIdentityErrorDescriber>();

        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
            })
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            ConfigureCookie(options, SessionCookieName);
            options.ExpireTimeSpan = SessionLifetime;
            options.SlidingExpiration = true;
            options.Events.OnValidatePrincipal = SessionValidator.ValidateAsync;
        });

        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
        {
            ConfigureCookie(options, TwoFactorCookieName);
            options.ExpireTimeSpan = TwoFactorStepLifetime;
            options.SlidingExpiration = false;
        });

        // Полный вход: второй фактор или — пока администратор его выключил — пароль.
        services.AddHttpContextAccessor();
        services.AddScoped<SecuritySettingsStore>();
        services.AddScoped<IAuthorizationHandler, FullAccessHandler>();

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.SignedIn, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(AuthPolicies.FullAccess, FullAccess)
            .AddPolicy(AuthPolicies.AdminOnly, policy =>
            {
                FullAccess(policy);
                policy.RequireRole(AccessRoles.Admin);
            })
            .AddPolicy(AuthPolicies.ManagerOnly, policy =>
            {
                FullAccess(policy);
                policy.RequireRole(AccessRoles.Admin, AccessRoles.Manager);
            })
            .AddPolicy(AuthPolicies.TechLeadOnly, policy =>
            {
                FullAccess(policy);
                policy.RequireRole(AccessRoles.Admin, AccessRoles.Manager, AccessRoles.TechLead);
            })
            .SetDefaultPolicy(FullAccessPolicy())
            .SetFallbackPolicy(FullAccessPolicy());

        return services;
    }

    private static AuthorizationPolicy FullAccessPolicy()
    {
        var builder = new AuthorizationPolicyBuilder();
        FullAccess(builder);
        return builder.Build();
    }

    /// <summary>
    /// Полный вход — пароль и второй фактор (claim <c>amr=mfa</c>) или, пока второй фактор выключен в настройках,
    /// только пароль — <see cref="FullAccessRequirement"/>.
    /// </summary>
    private static void FullAccess(AuthorizationPolicyBuilder policy) =>
        policy.RequireAuthenticatedUser().AddRequirements(new FullAccessRequirement());

    private static void ConfigureCookie(CookieAuthenticationOptions options, string name)
    {
        options.Cookie.Name = name;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.Path = "/";

        // API не перенаправляет на HTML-страницы: браузеру — 401/403, решение о входе принимает web.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    }
}

/// <summary>Политики доступа API.</summary>
public static class AuthPolicies
{
    /// <summary>Пользователь вошёл, но второй фактор ещё не подключён.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>
    /// Пароль и второй фактор (политика по умолчанию для всех методов API); пока второй фактор выключен в настройках —
    /// достаточно пароля.
    /// </summary>
    public const string FullAccess = "FullAccess";

    public const string AdminOnly = "AdminOnly";

    public const string ManagerOnly = "ManagerOnly";

    public const string TechLeadOnly = "TechLeadOnly";
}

/// <summary>Claim способа входа: <c>amr=mfa</c> — второй фактор, <c>amr=pwd</c> — только пароль.</summary>
public static class AuthClaims
{
    public const string AuthenticationMethod = "amr";

    public const string MultiFactor = "mfa";

    public const string Password = "pwd";
}
