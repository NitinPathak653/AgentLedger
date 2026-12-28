using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentLedger.ApiKeys;

/// <summary>Answers one question for every request: who is calling? Reads "Authorization: Bearer al_...".</summary>
public sealed class ApiKeyHandler(IOptionsMonitor<List<ApiKeyEntry>> keys, IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(header.Parameter))
            return Task.FromResult(AuthenticateResult.NoResult());

        var hash = Encoding.ASCII.GetBytes(ApiKey.Hash(header.Parameter));
        var entry = keys.CurrentValue.FirstOrDefault(k => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(k.Hash), hash));
        if (entry is null)
            return Task.FromResult(AuthenticateResult.Fail("This API key is not known.")); // for our log; the caller gets a plain 401

        var claims = entry.Scopes.Select(scope => new Claim(ApiKeyAuthentication.ScopeClaim, scope)).Append(new Claim(ClaimTypes.Name, entry.Name));
        var caller = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(caller, Scheme.Name)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer"; // the standard way to say "send me a key"
        return base.HandleChallengeAsync(properties); // sets 401
    }
}