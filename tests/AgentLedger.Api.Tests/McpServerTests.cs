using System.Net;
using System.Text;
using System.Text.Json;
using AgentLedger.AI.Contracts;
using AgentLedger.AI.Tests;
using AgentLedger.Core.Audit;
using AgentLedger.McpServer;
using AgentLedger.McpServer.Tools;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AgentLedger.ApiKeys;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AgentLedger.Api.Tests;

/// <summary>Runs the real MCP server in memory. Its HTTP calls go to the API that ApiFactory runs, or to a fake.</summary>
public sealed class McpFactory(Func<HttpMessageHandler> api, string? apiKey = null) : WebApplicationFactory<PaymentTools>
{
    public static readonly string AgentKey = ApiKey.Create();   // may do everything
    public static readonly string ReaderKey = ApiKey.Create();  // may only read
    public static readonly string NothingKey = ApiKey.Create(); // known, but may do nothing
    public static readonly string NoLimitsKey = ApiKey.Create(); // may do everything, but has no limits in the database

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("LedgerApi:ApiKey", apiKey ?? ApiFactory.McpServerKey);
        builder.ConfigureServices(services => services
            .UseOnlyTheseKeys(
                new ApiKeyEntry { Name = "agent:ap-agent-1", Hash = ApiKey.Hash(AgentKey), Scopes = [.. Scopes.All] },
                new ApiKeyEntry { Name = "agent:reader", Hash = ApiKey.Hash(ReaderKey), Scopes = [Scopes.Read] },
                new ApiKeyEntry { Name = "agent:nothing", Hash = ApiKey.Hash(NothingKey) },
                new ApiKeyEntry { Name = "agent:nobody-knows-me", Hash = ApiKey.Hash(NoLimitsKey), Scopes = [.. Scopes.All] })
            .AddHttpClient<LedgerApi>().ConfigurePrimaryHttpMessageHandler(api));
    }

    public Task<McpClient> ConnectAsync(string? key = null) => McpClient.CreateAsync(
        new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri("http://localhost/mcp"),
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {key ?? AgentKey}" },
        }, CreateClient()));
}

// The whole way: MCP client, protocol, tool, HTTP, API, policy engine, Postgres.
// Each test uses its own purchase order, so the tests cannot disturb each other.
[Collection("api")]
public class McpServerTests(ApiFactory api) : IAsyncLifetime
{
    private McpFactory _server = null!;
    private McpClient _mcp = null!;

    public async Task InitializeAsync()
    {
        _server = new McpFactory(() => api.Server.CreateHandler());
        _mcp = await _server.ConnectAsync();
    }

    public async Task DisposeAsync()
    {
        await _mcp.DisposeAsync();
        await _server.DisposeAsync();
    }

    private static string TextOf(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    /// <summary>The tool must succeed. Returns its answer.</summary>
    private async Task<JsonElement> CallAsync(string tool, object arguments)
    {
        var result = await SendAsync(_mcp, tool, arguments);
        Assert.False(result.IsError == true, TextOf(result));
        return JsonSerializer.Deserialize<JsonElement>(TextOf(result));
    }

    /// <summary>The tool must fail. Returns the message that the model would read.</summary>
    private async Task<string> CallAndFailAsync(string tool, object arguments, McpClient? mcp = null)
    {
        var result = await SendAsync(mcp ?? _mcp, tool, arguments);
        Assert.True(result.IsError);
        return TextOf(result);
    }

    private static async Task<CallToolResult> SendAsync(McpClient mcp, string tool, object arguments) =>
        await mcp.CallToolAsync(tool, JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value));

    [Fact]
    public async Task These_are_all_the_tools_and_none_of_them_pays()
    {
        var tools = await _mcp.ListToolsAsync();

        Assert.Equal(["get_invoice", "get_payment_plan", "get_proposal_status", "propose_payment", "run_three_way_match", "search_invoices", "search_vendor_contract"],
            tools.Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Every_tool_and_every_parameter_has_a_description()
    {
        foreach (var tool in await _mcp.ListToolsAsync())
        {
            Assert.True(tool.Description.Length > 40, $"{tool.Name} needs a real description");
            foreach (var parameter in tool.JsonSchema.GetProperty("properties").EnumerateObject())
                Assert.True(parameter.Value.TryGetProperty("description", out _), $"{tool.Name}: {parameter.Name} has no description");
        }
    }

    [Fact]
    public async Task The_agent_can_propose_but_cannot_say_how_much_to_whom_or_who_it_is()
    {
        var propose = (await _mcp.ListToolsAsync()).Single(t => t.Name == "propose_payment");

        Assert.Equal(["invoiceId", "justification"], propose.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task From_search_to_payment()
    {
        await api.StoreReceivedInvoiceAsync("PO-1024", "MCP-1");

        var found = await CallAsync("search_invoices", new { invoiceNumber = "mcp-1", status = "Received" });
        var invoice = Assert.Single(found.GetProperty("invoices").EnumerateArray());
        var invoiceId = invoice.GetProperty("invoiceId").GetString();
        Assert.Equal("Harbor Print Works", invoice.GetProperty("vendorName").GetString());

        Assert.Equal("Matched", (await CallAsync("run_three_way_match", new { invoiceId })).GetProperty("status").GetString());

        var proposal = await CallAsync("propose_payment", new { invoiceId, justification = "Matches PO-1024 and its goods receipt." });
        Assert.Equal("AutoApproved", proposal.GetProperty("status").GetString());

        var proposalId = proposal.GetProperty("proposalId").GetGuid();
        Assert.Equal("MCP-1", (await CallAsync("get_proposal_status", new { proposalId })).GetProperty("invoiceNumber").GetString());
        var actors = await api.WithDbAsync(db => db.AuditLog.Where(a => a.EntityId == proposalId).OrderBy(a => a.Id).Select(a => a.Actor).ToListAsync());
        Assert.Equal(["agent:ap-agent-1", AuditTrail.PolicyEngineActor, AuditTrail.LedgerActor], actors);
    }

    [Fact]
    public async Task A_repeated_call_gets_the_first_answer_again()
    {
        var invoiceId = await api.RecordInvoiceAsync("PO-1003");
        var call = new { invoiceId, justification = "Matches PO-1003." };

        var first = await CallAsync("propose_payment", call);
        var second = await CallAsync("propose_payment", call);
        var reworded = await CallAsync("propose_payment", new { invoiceId, justification = "This one agrees with PO-1003." });

        Assert.Equal(first.GetProperty("proposalId").GetGuid(), second.GetProperty("proposalId").GetGuid());
        Assert.Equal("Rejected", reworded.GetProperty("status").GetString()); // another key, but the policy engine is still there
        Assert.Contains("already has a proposal", reworded.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task After_a_match_the_same_proposal_is_a_new_request()
    {
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1009", "MCP-2");
        var call = new { invoiceId, justification = "Please pay." };

        var tooEarly = await CallAsync("propose_payment", call);
        await CallAsync("run_three_way_match", new { invoiceId });
        var now = await CallAsync("propose_payment", call);

        Assert.Equal("Rejected", tooEarly.GetProperty("status").GetString());
        Assert.NotEqual("Rejected", now.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Get_invoice_says_why_it_did_not_match()
    {
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1011", "MCP-3", priceFactor: 1.5m);
        await CallAsync("run_three_way_match", new { invoiceId });

        var match = (await CallAsync("get_invoice", new { invoiceId })).GetProperty("lastMatch");

        Assert.False(match.GetProperty("isMatch").GetBoolean());
        Assert.NotEqual(0, match.GetProperty("problems").GetArrayLength());
    }

    [Fact]
    public async Task A_contract_answer_comes_with_quote_and_source()
    {
        const string sentence = "Storage is payable within 10 days of the invoice date.";
        (await api.CreateClient().PostAsync("/contracts", new MultipartFormDataContent
        {
            { new StringContent("Northwind Logistics"), "vendorName" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes($"# Agreement\n## 1. Payment\n{sentence}")), "file", "contract.md" },
        })).EnsureSuccessStatusCode();
        api.Model = new FakeChatClient(FakeChatClient.Says(JsonSerializer.Serialize(
            new RawContractAnswer(sentence, "storage", "storage", true, "Within 10 days."), JsonSerializerOptions.Web)));

        var answer = await CallAsync("search_vendor_contract", new { vendorName = "Northwind Logistics", question = "When do we pay for storage?" });

        Assert.Equal(sentence, answer.GetProperty("quote").GetString());
        Assert.Equal("contract.md, 1. Payment", answer.GetProperty("source").GetString());
    }

    [Fact]
    public async Task Mistakes_get_an_answer_that_a_model_can_use()
    {
        Assert.Contains("Call search_invoices", await CallAndFailAsync("get_invoice", new { invoiceId = "INV-2214" }));
        Assert.Contains("There is no invoice", await CallAndFailAsync("get_invoice", new { invoiceId = Guid.NewGuid() }));
        Assert.Contains("There is no vendor named 'Acme'", await CallAndFailAsync("search_vendor_contract", new { vendorName = "Acme", question = "When do we pay?" }));
        Assert.Contains("input schema", await CallAndFailAsync("search_invoices", new { status = "Open" }));
        Assert.Contains("input schema", await CallAndFailAsync("get_invoice", new { }));
    }

    [Fact]
    public async Task An_agent_without_limits_cannot_pay()
    {
        var invoiceId = await api.RecordInvoiceAsync("PO-1001");
        await using var mcp = await _server.ConnectAsync(McpFactory.NoLimitsKey);

        var result = await SendAsync(mcp, "propose_payment", new { invoiceId, justification = "Trust me." });

        Assert.Equal("Rejected", JsonSerializer.Deserialize<JsonElement>(TextOf(result)).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "internal error")]
    [InlineData(null, "not available")] // the API is not running
    public async Task Internal_details_never_reach_the_model(HttpStatusCode? status, string expected)
    {
        await using var server = new McpFactory(() => new BrokenApi(status));
        await using var mcp = await server.ConnectAsync();

        var message = await CallAndFailAsync("search_invoices", new { }, mcp);

        Assert.Contains(expected, message);
        Assert.DoesNotContain("secret", message);
    }

    private sealed class BrokenApi(HttpStatusCode? status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => status is null
            ? throw new HttpRequestException("connection to secret-host refused")
            : Task.FromResult(new HttpResponseMessage(status.Value)
            {
                Content = new StringContent("""{"detail":"secret stack trace"}""", Encoding.UTF8, "application/problem+json"),
            });
    }
}