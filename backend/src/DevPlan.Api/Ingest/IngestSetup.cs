using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

namespace DevPlan.Api.Ingest;

/// <summary>Регистрация ingestion API: схема токена агента, политики scope и сервисы обработки.</summary>
public static class IngestSetup
{
    public static IServiceCollection AddHarnessIngest(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<HarnessOptions>(configuration.GetSection(HarnessOptions.SectionName));
        services.AddScoped<AgentTokenService>();
        services.AddScoped<IngestBatchService>();

        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, AgentAuthenticationHandler>(AgentAuth.Scheme, _ => { });

        services.AddAuthorizationBuilder()
            .AddPolicy(AgentAuth.IngestPolicy, policy => policy
                .AddAuthenticationSchemes(AgentAuth.Scheme)
                .RequireAuthenticatedUser()
                .RequireClaim(AgentAuth.ScopeClaim, AgentTokenService.IngestScope))
            .AddPolicy(AgentAuth.ConfigPolicy, policy => policy
                .AddAuthenticationSchemes(AgentAuth.Scheme)
                .RequireAuthenticatedUser()
                .RequireClaim(AgentAuth.ScopeClaim, AgentTokenService.ConfigScope));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("ingest", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.FindFirst(AgentAuth.AgentIdClaim)?.Value
                        ?? context.Connection.RemoteIpAddress?.ToString()
                        ?? "anonymous",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
        });

        return services;
    }
}
