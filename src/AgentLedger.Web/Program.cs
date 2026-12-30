using AgentLedger.ServiceDefaults;
using AgentLedger.Web;
using AgentLedger.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry(); // traces, metrics and logs, if somebody listens

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(CostReader.FromEnvironment());
builder.Services.AddHttpClient<LedgerClient>(http =>
{
    http.BaseAddress = new Uri(builder.Configuration["LedgerApi:BaseUrl"]!);
    http.Timeout = TimeSpan.FromSeconds(20); // no model works behind these calls
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(cookie =>
{
    cookie.LoginPath = "/login";
    cookie.Cookie.Name = "agentledger";
    cookie.Cookie.HttpOnly = true;                 // JavaScript cannot read it
    cookie.Cookie.SameSite = SameSiteMode.Strict;  // no other website can use it
    cookie.ExpireTimeSpan = TimeSpan.FromHours(8); // one working day
    cookie.SlidingExpiration = false;
});
builder.Services.AddAuthorizationBuilder() // closed unless opened, as in the API (Step 13)
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error", createScopeForErrors: true);
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthentication(); // who is it?
app.UseAuthorization();  // may they do this?
app.UseAntiforgery();    // did this form really come from our page?

app.MapStaticAssets().AllowAnonymous(); // the style sheet and Blazor's script: the sign-in page needs them too
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "AgentLedger.Web" })).AllowAnonymous();
app.MapPost("/logout", async (HttpContext context) =>
{
    await context.SignOutAsync();
    return Results.LocalRedirect("/login");
});
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

internal partial class Program; // keeps it apart from the API's Program in the tests