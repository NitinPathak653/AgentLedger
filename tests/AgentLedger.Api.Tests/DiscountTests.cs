using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AgentLedger.AI.Contracts;
using AgentLedger.AI.Tests;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Tests;

[Collection("api")]
public class DiscountTests(ApiFactory api)
{
    private const string Payment = "Invoices are payable within 45 days of the invoice date.";
    private const string Discount = "A discount of 3% applies if we pay within 14 days.";

    /// <summary>A matched invoice of today over 1,000 EUR, already recorded as a debt, with a plan that saves 30 EUR.</summary>
    private async Task<Guid> PlannedInvoiceAsync(string invoiceNumber)
    {
        (await api.CreateClient().PostAsync("/contracts", new MultipartFormDataContent
        {
            { new StringContent("Brightline IT Hardware"), "vendorName" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes($"# Agreement\n## 1. Payment\n{Payment}\n## 2. Discount\n{Discount}")), "file", "contract.md" },
        })).EnsureSuccessStatusCode();
        api.Model = new FakeChatClient(FakeChatClient.Says(JsonSerializer.Serialize(new RawPaymentTerms(Payment, 45, 3m, 14, Discount), JsonSerializerOptions.Web)));

        var invoiceId = await api.WithDbAsync(async db =>
        {
            var vendor = await db.Vendors.SingleAsync(v => v.Name == "Brightline IT Hardware");
            var invoice = new Invoice(vendor.Id, invoiceNumber, "PO-1004", DateOnly.FromDateTime(DateTime.UtcNow), new Money(1_000m, "EUR"));
            invoice.MarkMatched();
            db.AddRange(invoice, LedgerPostings.InvoiceRecorded(invoice, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
            return invoice.Id;
        });

        var plan = await (await api.CreateClient().PostAsync($"/invoices/{invoiceId}/payment-plan", content: null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Planned", plan.GetProperty("status").GetString());
        return invoiceId;
    }

    private async Task<JsonElement> ProposeAsync(Guid invoiceId, string requester) =>
        await (await api.ProposeAsync(invoiceId, Guid.NewGuid().ToString(), requester: requester)).Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>The balance of every account, counting only the entries about this invoice.</summary>
    private Task<Dictionary<string, decimal>> BalancesAsync(Guid invoiceId) =>
        api.WithDbAsync(async db => (await db.JournalEntries.Include(e => e.Lines).Where(e => e.SourceId == invoiceId).ToListAsync())
            .SelectMany(e => e.Lines).GroupBy(l => l.AccountCode).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount.Amount)));

    [Fact]
    public async Task An_early_payment_books_the_discount_and_leaves_no_debt()
    {
        await api.AddPolicyAsync("agent:early", threshold: 5_000m, cap: 25_000m, budget: 10_000m);
        var invoiceId = await PlannedInvoiceAsync("EARLY-17");

        var decision = await ProposeAsync(invoiceId, "agent:early");

        Assert.Equal("AutoApproved", decision.GetProperty("status").GetString());
        Assert.Equal("970.00 EUR", decision.GetProperty("amount").GetString());
        var balances = await BalancesAsync(invoiceId);
        Assert.Equal(-970m, balances[ChartOfAccounts.Bank]);
        Assert.Equal(-30m, balances[ChartOfAccounts.DiscountsReceived]);
        Assert.Equal(0m, balances[ChartOfAccounts.AccountsPayable]);
        var proposalId = decision.GetProperty("proposalId").GetGuid();
        var posted = await api.WithDbAsync(db => db.AuditLog.SingleAsync(a => a.EntityId == proposalId && a.Action == AuditAction.PaymentPosted));
        Assert.Contains("970.00 EUR", posted.Details); // what left the bank
    }

    [Fact]
    public async Task An_approval_after_the_last_discount_day_pays_nothing()
    {
        await api.AddPolicyAsync("agent:late", threshold: 500m, cap: 25_000m, budget: 10_000m);
        var invoiceId = await PlannedInvoiceAsync("LATE-42");
        var waiting = (await ProposeAsync(invoiceId, "agent:late")).GetProperty("proposalId").GetGuid();
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        await api.WithDbAsync(db => db.Invoices.Where(i => i.Id == invoiceId).ExecuteUpdateAsync(s => s.SetProperty(i => i.DiscountUntil, yesterday)));

        var approval = await api.CreateClient().PostAsJsonAsync($"/approvals/{waiting}/approve", new { reason = "Compared with the order" });

        Assert.Equal(HttpStatusCode.Conflict, approval.StatusCode);
        Assert.Contains("1000.00 EUR that is due today", await approval.Content.ReadAsStringAsync());
        Assert.False((await BalancesAsync(invoiceId)).ContainsKey(ChartOfAccounts.Bank));
        Assert.Equal(ProposalStatus.NeedsHuman, await api.WithDbAsync(db => db.PaymentProposals.Where(p => p.Id == waiting).Select(p => p.Status).SingleAsync()));

        // The way out: reject it and propose again, now for the full amount.
        (await api.CreateClient().PostAsJsonAsync($"/approvals/{waiting}/reject", new { reason = "The discount is over" })).EnsureSuccessStatusCode();
        Assert.Equal("1000.00 EUR", (await ProposeAsync(invoiceId, "agent:late")).GetProperty("amount").GetString());
    }
}