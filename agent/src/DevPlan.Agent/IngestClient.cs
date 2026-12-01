using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace DevPlan.Agent;

/// <summary>HTTP-клиент ingestion API. Ошибки сервера разбираются в <see cref="AgentApiException"/>.</summary>
public sealed class IngestClient : IDisposable
{
    private readonly HttpClient http;
    private readonly bool ownsClient;

    public IngestClient(string serviceUrl, string? token = null, HttpClient? httpClient = null)
    {
        if (httpClient is null)
        {
            http = new HttpClient { BaseAddress = new Uri(serviceUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(60) };
            ownsClient = true;
        }
        else
        {
            http = httpClient;
            if (http.BaseAddress is null)
            {
                http.BaseAddress = new Uri(serviceUrl.TrimEnd('/') + "/");
            }
        }

        if (!string.IsNullOrWhiteSpace(token))
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        http.DefaultRequestHeaders.UserAgent.ParseAdd($"DevPlan.Agent/{MachineIdentity.Version}");
    }

    public async Task<EnrollmentResponse> EnrollAsync(EnrollmentRequest request, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(
            "ingest/v1/enroll", request, IngestJson.Options, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync<EnrollmentResponse>(response, cancellationToken);
    }

    public async Task<AgentConfigResponse> GetConfigAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("ingest/v1/config", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync<AgentConfigResponse>(response, cancellationToken);
    }

    public async Task<BatchResponse> SendBatchAsync(BatchRequest batch, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(
            "ingest/v1/batches", batch, IngestJson.Options, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync<BatchResponse>(response, cancellationToken);
    }

    public async Task<ReconciliationResponse> GetReconciliationAsync(
        string branch, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var url = $"ingest/v1/reconciliation?branch={Uri.EscapeDataString(branch)}&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        using var response = await http.GetAsync(url, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync<ReconciliationResponse>(response, cancellationToken);
    }

    public async Task<IngestHealth> GetHealthAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("ingest/v1/health", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync<IngestHealth>(response, cancellationToken);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(IngestJson.Options, cancellationToken);
        return value ?? throw new AgentException("Сервер вернул пустой ответ.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? title = null;
        string? detail = null;
        string? code = null;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = document.RootElement;
            title = root.TryGetProperty("title", out var t) ? t.GetString() : null;
            detail = root.TryGetProperty("detail", out var d) ? d.GetString() : null;
            code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
        }
        catch (JsonException)
        {
            // Не ProblemDetails — оставляем общий текст.
        }

        throw new AgentApiException(
            response.StatusCode,
            code,
            title ?? $"Сервер вернул HTTP {(int)response.StatusCode}.",
            detail);
    }

    public void Dispose()
    {
        if (ownsClient)
        {
            http.Dispose();
        }
    }
}

public sealed record IngestHealth(
    [property: System.Text.Json.Serialization.JsonPropertyName("status")] string Status,
    [property: System.Text.Json.Serialization.JsonPropertyName("server_time")] DateTimeOffset ServerTime);

public sealed class AgentApiException(
    HttpStatusCode statusCode, string? code, string title, string? detail)
    : Exception(title)
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    public string? Code { get; } = code;

    public string? Detail { get; } = detail;

    public bool Retryable => StatusCode is HttpStatusCode.RequestTimeout
        or HttpStatusCode.TooManyRequests
        or HttpStatusCode.InternalServerError
        or HttpStatusCode.BadGateway
        or HttpStatusCode.ServiceUnavailable
        or HttpStatusCode.GatewayTimeout;
}
