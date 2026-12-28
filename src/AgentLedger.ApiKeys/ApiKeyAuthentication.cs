using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace AgentLedger.ApiKeys;

public static class ApiKeyAuthentication
{
    public const string ScopeClaim = "scope";

    /// <summary>
    /// Reads the list "ApiKeys" from the configuration and uses it to recognise callers.
    /// Nothing is protected yet: the server still has to say which policy it wants, and where.
    /// </summary>
    public static AuthorizationBuilder AddApiKeys(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<List<ApiKeyEntry>>(builder.Configuration.GetSection("ApiKeys"));
        builder.Services.AddAuthentication("ApiKey").AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>("ApiKey", null);
        return builder.Services.AddAuthorizationBuilder();
    }
}