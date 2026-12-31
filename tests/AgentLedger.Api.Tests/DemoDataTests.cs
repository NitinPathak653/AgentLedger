using AgentLedger.Api.Data;
using AgentLedger.Core.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgentLedger.Api.Tests;

/// <summary>Step 20: what the job in the cloud adds. It gets its own database, because the other tests use the same orders.</summary>
public class DemoDataTests
{
    [Fact]
    public async Task The_demo_data_can_be_added_twice_and_shows_every_kind_of_decision()
    {
        await using var app = new DemoFactory();
        for (var i = 0; i < 2; i++)
        {
            await using var scope = app.Services.CreateAsyncScope();
            if (i == 0) await scope.ServiceProvider.GetRequiredService<AgentLedgerDbContext>().Database.EnsureDeletedAsync();
            await scope.ServiceProvider.GetRequiredService<AgentLedgerDbContext>().Database.MigrateAsync();
            await DemoData.AddAsync(scope.ServiceProvider);
        }

        await using var check = app.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AgentLedgerDbContext>();
        var invoices = await db.Invoices.OrderBy(i => i.InvoiceNumber).Select(i => $"{i.PoNumber} {i.Status}").ToListAsync();
        var proposals = await db.PaymentProposals.OrderBy(p => p.CreatedAt).Select(p => p.Status).ToListAsync();

        Assert.Equal(["PO-1001 Matched", "PO-1008 Mismatched", "PO-1016 Paid", "PO-1017 Matched", "PO-1021 Matched", "PO-1025 Matched"], invoices);
        Assert.Equal([ProposalStatus.AutoApproved, ProposalStatus.NeedsHuman], proposals);
        Assert.Equal(0m, await db.LedgerEntries.SumAsync(e => e.Amount.Amount));
    }

    private sealed class DemoFactory : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
            builder.UseSetting("ConnectionStrings:AgentLedger",
                "Host=localhost;Port=5432;Database=agentledger_demo_tests;Username=postgres;Password=agentledger-dev");
    }
}