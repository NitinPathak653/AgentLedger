using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ModelContextProtocol;

namespace AgentLedger.McpServer;

/// <summary>Where the API is, and the key that this server shows there. The key comes from user-secrets, not from a file in git.</summary>
public sealed record LedgerApiSettings
{
    public required string BaseUrl { get; init; }
    public string? ApiKey { get; init; }
}

/// <summary>
/// The only way from a tool to AgentLedger: ordinary HTTP calls to our own API. This project has no
/// connection string and no reference to Core, so a tool cannot go around the rules.
/// </summary>
public class LedgerApi(HttpClient http, IHttpContextAccessor context, ILogger<LedgerApi> logger)
{
    public Task<T> GetAsync<T>(string path, CancellationToken ct) =>
        SendAsync<T>(new HttpRequestMessage(HttpMethod.Get, path), ct);

    public Task<T> PostAsync<T>(string path, object? body, CancellationToken ct) =>
        SendAsync<T>(new HttpRequestMessage(HttpMethod.Post, path) { Content = body is null ? null : JsonContent.Create(body) }, ct);

    /// <summary>The caller is OUR setting. No tool has a parameter for it, so the model cannot choose who it is.</summary>
    public Task<T> ProposeAsync<T>(object body, string idempotencyKey, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "payment-proposals") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return SendAsync<T>(request, ct);
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        // The name comes from the agent's API key. No tool has a parameter for it, so the model cannot choose who it is.
        request.Headers.Add("X-Requested-By", context.HttpContext!.User.Identity!.Name);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The API did not answer {Method} {Path}", request.Method, request.RequestUri);
            throw new McpException("AgentLedger is not available. Do not try again now; tell the user.");
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
                return await ReadAsync<T>(response, ct);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) // OUR key is wrong, not the agent's
            {
                logger.LogError("The API refused our own key: {Method} {Path} gave {Status}", request.Method, request.RequestUri, (int)response.StatusCode);
                throw new McpException("AgentLedger is not set up correctly. Do not try again; tell the user.");
            }

            // Below 500, and 503, the API explains the problem in words that were written for the caller.
            var forTheCaller = (int)response.StatusCode < 500 || response.StatusCode == HttpStatusCode.ServiceUnavailable;
            var problem = await ReadProblemAsync(response, ct);
            logger.LogWarning("{Method} {Path} gave {Status}: {Problem}", request.Method, request.RequestUri, (int)response.StatusCode, problem);
            throw new McpException(forTheCaller ? problem : "AgentLedger had an internal error. Tell the user.");
        }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new JsonException("The answer was empty.");
        }
        catch (JsonException ex) // our bug, not the model's: the API changed and a record here did not
        {
            throw new InvalidOperationException($"The answer of the API does not fit {typeof(T).Name}.", ex);
        }
    }

    /// <summary>All errors of our API have the same shape (Step 6): title, detail and sometimes a list per field.</summary>
    private static async Task<string> ReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentType is not MediaTypeHeaderValue { MediaType: "application/problem+json" })
            return $"The request failed with status {(int)response.StatusCode}.";

        var problem = await response.Content.ReadFromJsonAsync<Problem>(ct);
        var fields = problem?.Errors?.SelectMany(e => e.Value) ?? [];
        return string.Join(" ", new[] { problem?.Detail ?? problem?.Title }.Concat(fields).Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    private sealed record Problem(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}