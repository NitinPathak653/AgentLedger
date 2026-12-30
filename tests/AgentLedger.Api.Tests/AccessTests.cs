using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AgentLedger.Core.Audit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AgentLedger.Api.Tests;

/// <summary>Step 13: who may do what, at both doors.</summary>
[Collection("api")]
public class AccessTests(ApiFactory api) : IAsyncLifetime
{
    private readonly McpFactory _server = new(() => api.Server.CreateHandler());

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync() => await _server.DisposeAsync();

    // ---------- The door of the API ----------

    [Theory]
    [InlineData(null)]
    [InlineData("al_0000")]
    [InlineData("")]
    public async Task Without_a_known_key_the_API_says_401(string? key)
    {
        var client = api.CreateClientWithKey(null);
        if (key is not null) client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {key}");

        var response = await client.GetAsync("/invoices");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public void These_are_all_the_endpoints_that_the_MCP_server_may_use()
    {
        var open = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == "tools"))
            .Select(e => $"{e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Single()} {e.RoutePattern.RawText}");

        Assert.Equal(
        [
            "GET /invoices", "GET /invoices/{id:guid}", "GET /invoices/{id:guid}/details", "GET /payment-proposals/{id:guid}",
            "POST /contracts/ask", "POST /invoices/{id:guid}/match", "POST /invoices/{id:guid}/payment-plan", "POST /payment-proposals/",
        ], open.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("GET", "/me")]
    [InlineData("GET", "/approvals")]
    [InlineData("POST", "/approvals/01a2b3c5-1cec-7ceb-bfef-b03596808a04/approve")]
    [InlineData("POST", "/agent-policies/switch")]
    [InlineData("POST", "/dev/invoices/from-po/PO-1001")]
    [InlineData("POST", "/contracts")]
    [InlineData("GET", "/vendors")] // shows bank accounts
    [InlineData("GET", "/audit-log")]
    public async Task What_no_tool_needs_the_MCP_server_may_not_do(string method, string path)
    {
        var response = await api.CreateClientWithKey(ApiFactory.McpServerKey).SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(true, "agent:ap-agent-1")] // a person cannot pretend to be an agent
    [InlineData(true, "human:somebody-else")]
    [InlineData(false, "human:tester")]    // and the MCP server cannot pretend to be a person
    public async Task Nobody_can_borrow_a_name(bool person, string name)
    {
        var client = api.CreateClientWithKey(person ? ApiFactory.PersonKey : ApiFactory.McpServerKey);
        var request = new HttpRequestMessage(HttpMethod.Post, "/payment-proposals")
        {
            Content = JsonContent.Create(new { invoiceId = Guid.NewGuid(), justification = "Trust me." }),
            Headers = { { "X-Requested-By", name }, { "Idempotency-Key", Guid.NewGuid().ToString() } },
        };

        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task An_approval_carries_the_name_on_the_key()
    {
        var proposal = await api.ProposeAsync(await api.RecordInvoiceAsync("PO-1025"), Guid.NewGuid().ToString());
        var id = (await proposal.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("proposalId").GetGuid();

        (await api.CreateClient().PostAsJsonAsync($"/approvals/{id}/approve", new { reason = "Compared with the order" })).EnsureSuccessStatusCode();

        var actor = await api.WithDbAsync(db => db.AuditLog.Where(a => a.EntityId == id && a.Action == AuditAction.HumanApproved).Select(a => a.Actor).SingleAsync());
        Assert.Equal("human:tester", actor);
    }

    // ---------- The door of the MCP server ----------

    [Fact]
    public async Task Without_a_known_key_the_MCP_server_shows_nothing()
    {
        foreach (var key in new[] { "al_0000", ApiFactory.McpServerKey, ApiFactory.PersonKey }) // keys of the API are strangers here
        {
            var refused = await Assert.ThrowsAsync<HttpRequestException>(() => _server.ConnectAsync(key));
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }
    }

    [Fact]
    public async Task A_key_that_may_only_read_sees_only_the_tools_that_read()
    {
        await using var mcp = await _server.ConnectAsync(McpFactory.ReaderKey);

        var tools = await mcp.ListToolsAsync();

        Assert.Equal(["get_invoice", "get_payment_plan", "get_proposal_status", "search_invoices", "search_vendor_contract"],
            tools.Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Every_tool_asks_for_a_scope()
    {
        await using var mcp = await _server.ConnectAsync(McpFactory.NothingKey);

        Assert.Empty(await mcp.ListToolsAsync()); // fails if somebody adds a tool and forgets [Authorize]
    }

    [Theory]
    [InlineData("propose_payment")]
    [InlineData("run_three_way_match")]
    public async Task Knowing_the_name_of_a_hidden_tool_does_not_help(string tool)
    {
        await using var mcp = await _server.ConnectAsync(McpFactory.ReaderKey);

        var arguments = new Dictionary<string, object?> { ["invoiceId"] = Guid.NewGuid(), ["justification"] = "Trust me." };

        await Assert.ThrowsAsync<McpProtocolException>(async () => await mcp.CallToolAsync(tool, arguments));
    }

    [Fact]
    public async Task The_audit_log_says_which_agent_ran_a_match()
    {
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1016", "ACCESS-1");
        await using var mcp = await _server.ConnectAsync();

        await mcp.CallToolAsync("run_three_way_match", new Dictionary<string, object?> { ["invoiceId"] = invoiceId });

        var details = await api.WithDbAsync(db => db.AuditLog.Where(a => a.EntityId == invoiceId).Select(a => a.Details).FirstAsync());
        Assert.Equal("agent:ap-agent-1", JsonSerializer.Deserialize<JsonElement>(details).GetProperty("requestedBy").GetString());
    }

    [Fact]
    public async Task If_our_own_key_is_wrong_the_agent_is_not_blamed()
    {
        await using var server = new McpFactory(() => api.Server.CreateHandler(), apiKey: "al_wrong");
        await using var mcp = await server.ConnectAsync();

        var result = await mcp.CallToolAsync("search_invoices", new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("not set up correctly", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }
}