using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DevPlan.Api.Health;

/// <summary>Ответ <c>/health</c>: общее состояние и состояние базы. Подробности ошибок — только в логе.</summary>
internal sealed record HealthResponse(string Status, string Database)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = null };

    public static HealthResponse From(HealthReport report)
    {
        var database = report.Entries.TryGetValue(DatabaseHealthCheck.Name, out var entry)
            ? entry.Status.ToString()
            : "Unknown";
        return new HealthResponse(report.Status.ToString(), database);
    }

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(JsonSerializer.Serialize(From(report), JsonOptions));
    }
}
