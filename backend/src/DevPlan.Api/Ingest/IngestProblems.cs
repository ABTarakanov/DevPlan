using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Ingest;

/// <summary>Единый формат ошибок ingestion API: ProblemDetails с машинным <c>code</c>.</summary>
public static class IngestProblems
{
    public static ObjectResult Create(
        int status,
        string code,
        string title,
        string? detail = null,
        string? eventId = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Type = $"https://devplan.example.local/errors/{code.ToLowerInvariant()}",
        };
        problem.Extensions["code"] = code;
        if (eventId is not null)
        {
            problem.Extensions["event_id"] = eventId;
        }

        return new ObjectResult(problem)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
    }

    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}
