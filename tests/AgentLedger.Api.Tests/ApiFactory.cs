using System.Net.Http.Json;
using System.Text.Json;
using AgentLedger.Api.Data;
using AgentLedger.Core.Policy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using AgentLedger.AI.Tests;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using System.Net.Http.Headers;
using AgentLedger.ApiKeys;

namespace AgentLedger.Api.Tests;

/// <summary>
/// Runs the real API in memory against a real Postgres, in its own database
/// ("agentledger_tests"), which is dropped and rebuilt at the start of every test run.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string TestDatabase =
        "Host=localhost;Port=5432;Database=agentledger_tests;Username=postgres;Password=agentledger-dev";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // we need the /dev endpoint that records invoices
        builder.UseSetting("ConnectionStrings:AgentLedger", TestDatabase);
        builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command", "Warning");
        builder.ConfigureServices(services => services.UseOnlyTheseKeys(
            new ApiKeyEntry { Name = "human:tester", Hash = ApiKey.Hash(PersonKey), Scopes = ["person"] },
            new ApiKeyEntry { Name = "service:mcp-server", Hash = ApiKey.Hash(McpServerKey), Scopes = ["tools"] }));
        builder.ConfigureServices(services => services.AddTransient<IChatClient>(_ => Model)); // replaces the real model
        builder.ConfigureServices(services => services.AddTransient<IEmbeddingGenerator<string, Embedding<float>>>(_ => Embeddings));
    }

    /// <summary>The fake model. A test sets it before it uploads an invoice.</summary>
    public FakeChatClient Model { get; set; } = new(FakeChatClient.Says("{}"));

    /// <summary>The fake embedding model. It counts the texts it was sent.</summary>
    public FakeEmbeddingGenerator Embeddings { get; set; } = new();

    // New keys for every test run. The tests never use the ones on your computer.
    public static readonly string PersonKey = ApiKey.Create();
    public static readonly string McpServerKey = ApiKey.Create();

    /// <summary>CreateClient() is a person. This one is the MCP server, or anybody else with this key.</summary>
    public HttpClient CreateClientWithKey(string? key)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = key is null ? null : new AuthenticationHeaderValue("Bearer", key);
        return client;
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", PersonKey);
    }

    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgentLedgerDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync(); // all migrations, then the seed data
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    /// <summary>Runs some code against the test database directly, without going through HTTP.</summary>
    public async Task<T> WithDbAsync<T>(Func<AgentLedgerDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AgentLedgerDbContext>());
    }

    public Task AddPolicyAsync(string requester, decimal threshold, decimal cap, decimal budget) =>
        WithDbAsync(async db =>
        {
            db.AgentPolicies.Add(new AgentPolicy(requester, "EUR", threshold, cap, budget));
            return await db.SaveChangesAsync();
        });

    /// <summary>Records a matched invoice for a purchase order and returns its id.</summary>
    public async Task<Guid> RecordInvoiceAsync(string poNumber)
    {
        var response = await CreateClient().PostAsync($"/dev/invoices/from-po/{poNumber}", content: null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("invoiceId").GetGuid();
    }

    /// <summary>
    /// Stores an invoice that copies a purchase order, as if it had just been uploaded: Received, not matched.
    /// </summary>
    public Task<Guid> StoreReceivedInvoiceAsync(string poNumber, string invoiceNumber, decimal priceFactor = 1m) =>
        WithDbAsync(async db =>
        {
            var po = await db.PurchaseOrders.SingleAsync(p => p.PoNumber == poNumber);
            var invoice = new Invoice(po.VendorId, invoiceNumber, po.PoNumber, po.OrderDate, new Money(po.Total.Amount * priceFactor, po.Currency));
            foreach (var line in po.Lines)
                invoice.AddLine(line.ItemCode, line.Description, line.Quantity, line.UnitPrice.Amount * priceFactor);
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync();
            return invoice.Id;
        });

    public Task<HttpResponseMessage> ProposeAsync(Guid invoiceId, string? key,
        string justification = "Matched invoice, Net 30 terms", string requester = "agent:ap-agent-1")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payment-proposals")
        {
            Content = JsonContent.Create(new { invoiceId, justification }),
        };
        request.Headers.Add("X-Requested-By", requester);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
            return CreateClientWithKey(McpServerKey).SendAsync(request); // an agent asks through the MCP server
    }
}

/// <summary>All test classes in this collection share one ApiFactory and run one after the other.</summary>
[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory>;

public static class TestKeys
{
    /// <summary>Forgets the keys from the settings files of the server and takes these.</summary>
    public static IServiceCollection UseOnlyTheseKeys(this IServiceCollection services, params ApiKeyEntry[] entries) =>
        services.PostConfigure<List<ApiKeyEntry>>(keys =>
        {
            keys.Clear();
            keys.AddRange(entries);
        });
}