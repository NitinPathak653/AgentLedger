using System.Net;
using System.Text.RegularExpressions;
using AgentLedger.Agent;
using AgentLedger.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgentLedger.Api.Tests;

/// <summary>Runs the real web pages in memory. Their calls go to the API that ApiFactory runs.</summary>
public sealed class WebFactory(Func<HttpMessageHandler> api) : WebApplicationFactory<LedgerClient>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureServices(services => services.AddHttpClient<LedgerClient>().ConfigurePrimaryHttpMessageHandler(api));
}

/// <summary>Step 19: the door of the web page, and the whole way from the page to Postgres.</summary>
[Collection("api")]
public class WebTests(ApiFactory api) : IAsyncLifetime
{
    private readonly WebFactory _web = new(() => api.Server.CreateHandler());

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync() => await _web.DisposeAsync();

    private HttpClient NewBrowser() => _web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }); // keeps cookies

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string key, string returnUrl = "/")
    {
        var address = $"/login?ReturnUrl={Uri.EscapeDataString(returnUrl)}";
        var form = await browser.GetStringAsync(address);
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
        return await browser.PostAsync(address, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "login", ["__RequestVerificationToken"] = token, ["Key"] = key,
        }));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/history")]
    [InlineData("/agents")]
    [InlineData("/costs")]
    [InlineData("/review/01a2b3c5-1cec-7ceb-bfef-b03596808a04")]
    public async Task Every_page_asks_who_you_are(string page)
    {
        var response = await NewBrowser().GetAsync(page);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Only_a_person_can_sign_in()
    {
        foreach (var key in new[] { "al_0000", ApiFactory.McpServerKey, McpFactory.AgentKey })
        {
            var browser = NewBrowser();

            Assert.Contains("not the key of a person", await (await SignInAsync(browser, key)).Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Redirect, (await browser.GetAsync("/")).StatusCode); // still outside
        }
    }

    [Theory]
    [InlineData("/history", "/history")]
    [InlineData("https://evil.example/login", "/")]
    [InlineData("//evil.example/login", "/")]
    [InlineData("/\\evil.example/login", "/")]
    public async Task After_signing_in_you_stay_on_our_site(string returnUrl, string expected)
    {
        var response = await SignInAsync(NewBrowser(), ApiFactory.PersonKey, returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expected, response.Headers.Location!.IsAbsoluteUri ? response.Headers.Location.PathAndQuery : response.Headers.Location.ToString());
    }

    [Fact]
    public async Task The_page_shows_a_proposal_from_the_real_API()
    {
        var id = await ApprovalTests.NewWaitingProposalAsync(api, "agent:page", "<script>alert('paid')</script>");
        var browser = NewBrowser();
        await SignInAsync(browser, ApiFactory.PersonKey);

        var html = await browser.GetStringAsync($"/review/{id}");

        Assert.Contains("Pay 6,000.00 EUR to Test Vendor", html);
        Assert.Contains("Our own words for a chair", html);
        Assert.Contains("&lt;script&gt;alert(", html); // shown as text
        Assert.DoesNotContain("<script>alert(", html); // and not run
        Assert.DoesNotContain(ApiFactory.PersonKey, html); // the key never reaches the page
    }

    [Fact]
    public void The_page_about_costs_can_read_the_files_of_the_agent()
    {
        var folder = Directory.CreateTempSubdirectory("agentledger-runs-").FullName;
        try
        {
            var now = DateTimeOffset.UtcNow;
            new RunStore(folder).Save(new AgentRun
            {
                Id = "1", Task = "INV-1", Model = "test-model", StartedAt = now, Status = RunStatus.Finished,
                Seconds = 12, CostUsd = 0.5m, ModelCalls = [new ModelCall(100, 20, 5), new ModelCall(200, 30, 7)],
            });

            var row = Assert.Single(new CostReader(folder).Load(DateOnly.FromDateTime(now.UtcDateTime), days: 1));

            Assert.Equal(("test-model", 1, 0, 350L, 0.5m), (row.Model, row.Runs, row.NotFinished, row.Tokens, row.CostUsd));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}