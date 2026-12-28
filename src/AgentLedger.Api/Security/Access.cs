using System.Security.Claims;
using AgentLedger.ApiKeys;
using Microsoft.AspNetCore.Authorization;

namespace AgentLedger.Api.Security;

/// <summary>
/// Two kinds of callers. A person may use every endpoint. The MCP server may use only the endpoints
/// that are marked with ForTools(). A new endpoint without a mark is for people only.
/// </summary>
public static class Access
{
    public const string Person = "person";
    public const string Tools = "tools";

    public static void AddAccessRules(this WebApplicationBuilder builder) => builder.AddApiKeys()
        // For endpoints marked with ForTools(): one of the two scopes is enough.
        .AddPolicy(Tools, policy => policy.RequireClaim(ApiKeyAuthentication.ScopeClaim, Tools, Person))
        // For all the others, also for those that somebody writes next year.
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireClaim(ApiKeyAuthentication.ScopeClaim, Person).Build());

    public static RouteHandlerBuilder ForTools(this RouteHandlerBuilder endpoint) => endpoint.RequireAuthorization(Tools);

    /// <summary>
    /// Who is really asking? For a person, the name on the key is the answer.
    /// The MCP server speaks for an agent and names it in the header, but it can never speak for a person.
    /// </summary>
    /// <returns>The name, or the reason why we do not accept it.</returns>
    public static (string? Name, string? Refusal) RequesterOf(ClaimsPrincipal caller, string? onBehalfOf)
    {
        var name = caller.Identity!.Name!;
        if (caller.HasClaim(ApiKeyAuthentication.ScopeClaim, Person))
            return onBehalfOf is null || onBehalfOf == name
                ? (name, null)
                : (null, $"You are {name}. Only the MCP server may ask on behalf of an agent.");

        return onBehalfOf?.StartsWith("human:", StringComparison.Ordinal) == true
            ? (null, $"{name} may ask on behalf of an agent, never of a person.")
            : (onBehalfOf, null);
    }
}