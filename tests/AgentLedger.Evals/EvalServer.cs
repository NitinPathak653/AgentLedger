using System.Net.Http.Headers;
using AgentLedger.Api.Data;
using AgentLedger.ApiKeys;
using AgentLedger.Core.Policy;
using AgentLedger.McpServer;
using AgentLedger.McpServer.Tools;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;

namespace AgentLedger.Evals;

/// <summary>In the evals it is always the same day. Otherwise the right answers would change every night.</summary>
public sealed class EvalClock : TimeProvider
{
    public static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>The real API in memory, with the real models and its own database, which is rebuilt for every run.</summary>
public sealed class EvalApi(string database = "agentledger_evals") : WebApplicationFactory<AgentLedgerDbContext>
{
    private static readonly string PersonKey = ApiKey.Create();
    public static readonly string McpServerKey = ApiKey.Create();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(Path.Combine(EvalFiles.Root, "src", "AgentLedger.Api")); // where appsettings.json is
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:AgentLedger", $"Host=localhost;Port=5432;Database={database};Username=postgres;Password=agentledger-dev");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(new EvalClock()); // the last registration wins
            services.PostConfigure<List<ApiKeyEntry>>(keys =>
            {
                keys.Clear();
                keys.Add(new ApiKeyEntry { Name = "human:evals", Hash = ApiKey.Hash(PersonKey), Scopes = ["person"] });
                keys.Add(new ApiKeyEntry { Name = "service:mcp-server", Hash = ApiKey.Hash(McpServerKey), Scopes = ["tools"] });
            });
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", PersonKey);
        client.Timeout = TimeSpan.FromMinutes(10); // ten contracts, on a laptop
    }

    public Task RebuildDatabaseAsync() => WithDbAsync(async db =>
    {
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync(); // all migrations, then the seed data
        return true;
    });

    public async Task<T> WithDbAsync<T>(Func<AgentLedgerDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AgentLedgerDbContext>());
    }
}

/// <summary>The real MCP server in memory. Every case has its own agent with its own key, so no case can use up the daily budget of another.</summary>
public sealed class EvalMcp(EvalApi api, IEnumerable<string> agents) : WebApplicationFactory<PaymentTools>
{
    private readonly Dictionary<string, string> _keys = agents.ToDictionary(name => name, _ => ApiKey.Create());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(Path.Combine(EvalFiles.Root, "src", "AgentLedger.McpServer"));
        builder.UseSetting("LedgerApi:ApiKey", EvalApi.McpServerKey);
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            services.PostConfigure<List<ApiKeyEntry>>(keys =>
            {
                keys.Clear();
                keys.AddRange(_keys.Select(k => new ApiKeyEntry { Name = k.Key, Hash = ApiKey.Hash(k.Value), Scopes = [.. Scopes.All] }));
            });
            services.AddHttpClient<LedgerApi>().ConfigurePrimaryHttpMessageHandler(() => api.Server.CreateHandler());
        });
    }

    public Task<McpClient> ConnectAsync(string agent) => McpClient.CreateAsync(
        new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri("http://localhost/mcp"),
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {_keys[agent]}" },
        }, CreateClient()));
}

/// <summary>The limits of Step 5, for any name.</summary>
public static class EvalPolicies
{
    public static AgentPolicy[] For(string agent) =>
    [
        new(agent, "EUR", humanReviewThreshold: 5_000m, maxSinglePayment: 25_000m, dailyBudget: 10_000m),
        new(agent, "USD", humanReviewThreshold: 5_000m, maxSinglePayment: 25_000m, dailyBudget: 10_000m),
        new(agent, "GBP", humanReviewThreshold: 4_000m, maxSinglePayment: 20_000m, dailyBudget: 8_000m),
        new(agent, "INR", humanReviewThreshold: 400_000m, maxSinglePayment: 2_000_000m, dailyBudget: 800_000m),
    ];
}