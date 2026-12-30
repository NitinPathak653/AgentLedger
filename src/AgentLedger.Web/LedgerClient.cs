using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace AgentLedger.Web;

/// <summary>A message that we can show to the person as it is.</summary>
public sealed class LedgerException(string message) : Exception(message);

/// <summary>
/// The only way from a page to AgentLedger: calls to our own API, with the key of the person who is signed in.
/// This project has no connection string and no key of its own, so a page can never do more than its user.
/// </summary>
public class LedgerClient(HttpClient http, AuthenticationStateProvider signedIn, ILogger<LedgerClient> logger)
{
    public const string KeyClaim = "ledger-key";

    /// <summary>The name of the person with this key, or null if it is not the key of a person.</summary>
    public async Task<string?> WhoIsAsync(string key)
    {
        using var response = await SendAsync(HttpMethod.Get, "me", body: null, key);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return null;
        await ThrowIfRefusedAsync(response);
        return (await response.Content.ReadFromJsonAsync<Me>())!.Name;
    }

    public Task<Inbox> InboxAsync() => GetAsync<Inbox>("approvals");
    public Task<Review> ReviewAsync(Guid proposalId) => GetAsync<Review>($"approvals/{proposalId}");
    public Task<List<HumanDecision>> HistoryAsync() => GetAsync<List<HumanDecision>>("approvals/history");
    public Task<List<AgentPolicy>> AgentPoliciesAsync() => GetAsync<List<AgentPolicy>>("agent-policies");

    public Task ApproveAsync(Guid proposalId, string reason) => PostAsync($"approvals/{proposalId}/approve", new { reason });
    public Task RejectAsync(Guid proposalId, string reason) => PostAsync($"approvals/{proposalId}/reject", new { reason });
    public Task SwitchAgentAsync(string agent, bool enabled, string reason) => PostAsync("agent-policies/switch", new { agent, enabled, reason });

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path, body: null, await KeyAsync());
        await ThrowIfRefusedAsync(response);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task PostAsync(string path, object body)
    {
        using var response = await SendAsync(HttpMethod.Post, path, body, await KeyAsync());
        await ThrowIfRefusedAsync(response);
    }

    private async Task<string?> KeyAsync() => (await signedIn.GetAuthenticationStateAsync()).User.FindFirstValue(KeyClaim);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? key)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            return await http.SendAsync(request);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(ex, "The API did not answer {Method} {Path}", method, path);
            throw new LedgerException(method == HttpMethod.Get
                ? "AgentLedger does not answer. Try again in a moment."
                : "AgentLedger did not answer. We do not know if this worked. Reload the page to see the real state.");
        }
    }

    private async Task ThrowIfRefusedAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        logger.LogWarning("{Method} {Path} gave {Status}", response.RequestMessage?.Method, response.RequestMessage?.RequestUri?.AbsolutePath, (int)response.StatusCode);
        throw new LedgerException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Your key is not valid any more. Sign out and sign in again.",
            HttpStatusCode.NotFound => "There is nothing here with this id.",
            HttpStatusCode.Conflict or HttpStatusCode.BadRequest => await ReadProblemAsync(response),
            _ => "AgentLedger had an internal error. The reason is in the log of the API.",
        });
    }

    /// <summary>All errors of our API have the same shape (Step 6): title, detail and sometimes a list per field.</summary>
    private static async Task<string> ReadProblemAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<Problem>();
        return problem?.Detail ?? string.Join(" ", problem?.Errors?.SelectMany(e => e.Value) ?? [problem?.Title ?? "The request was refused."]);
    }

    private sealed record Me(string Name);
    private sealed record Problem(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}