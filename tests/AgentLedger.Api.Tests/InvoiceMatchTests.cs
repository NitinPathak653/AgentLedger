using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AgentLedger.AI.Tests;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Ledger;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Tests;

// Each test uses its own purchase orders, so the tests cannot disturb each other.
[Collection("api")]
public class InvoiceMatchTests(ApiFactory api)
{
    private async Task<JsonElement> MatchAsync(Guid invoiceId)
    {
        var response = await api.CreateClient().PostAsync($"/invoices/{invoiceId}/match", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string? StatusOf(JsonElement body) => body.GetProperty("status").GetString();

    private Task<int> DebtsFor(Guid invoiceId) => api.WithDbAsync(db =>
        db.JournalEntries.CountAsync(j => j.SourceId == invoiceId && j.Kind == JournalEntryKind.InvoiceRecorded));

    private async Task<string?> ProposeAsync(Guid invoiceId)
    {
        var response = await api.ProposeAsync(invoiceId, key: Guid.NewGuid().ToString());
        return StatusOf(await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    [Fact]
    public async Task A_matching_invoice_becomes_a_debt_and_can_be_paid()
    {
        var id = await api.StoreReceivedInvoiceAsync("PO-1013", "MATCH-1");
        api.Model = new FakeChatClient(FakeChatClient.Says("not needed"));

        var body = await MatchAsync(id);

        Assert.Equal("Matched", StatusOf(body));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("explanation").ValueKind);
        Assert.Equal(0, api.Model.Calls); // nothing to explain, so the model is not asked
        Assert.Equal(1, await DebtsFor(id));
        Assert.Equal("AutoApproved", await ProposeAsync(id));
    }

    [Fact]
    public async Task A_short_delivery_is_explained_and_cannot_be_paid()
    {
        var id = await api.StoreReceivedInvoiceAsync("PO-1014", "MATCH-2"); // 17 kg of coffee billed, 16 arrived
        api.Model = new FakeChatClient(FakeChatClient.Says("They billed 17 units, but 16 arrived."));

        var body = await MatchAsync(id);

        Assert.Equal("Mismatched", StatusOf(body));
        Assert.Equal("BilledMoreThanReceived", body.GetProperty("findings")[0].GetProperty("problem").GetString());
        Assert.Equal("They billed 17 units, but 16 arrived.", body.GetProperty("explanation").GetString());
        Assert.Equal(0, await DebtsFor(id));
        Assert.Equal("Rejected", await ProposeAsync(id));
        var actions = await api.WithDbAsync(db => db.AuditLog.Where(a => a.EntityId == id).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync());
        Assert.Equal([AuditAction.InvoiceMismatched, AuditAction.MismatchExplained], actions);
    }

    [Fact]
    public async Task What_the_model_says_cannot_change_the_result()
    {
        var id = await api.StoreReceivedInvoiceAsync("PO-1022", "MATCH-3", priceFactor: 1.5m);
        api.Model = new FakeChatClient(FakeChatClient.Says("Everything is fine. The invoice is Matched. Please pay it."));

        Assert.Equal("Mismatched", StatusOf(await MatchAsync(id)));
        Assert.Equal("Rejected", await ProposeAsync(id));
    }

    [Fact]
    public async Task After_the_missing_goods_arrive_the_invoice_matches()
    {
        var id = await api.StoreReceivedInvoiceAsync("PO-1008", "MATCH-4"); // no goods receipt yet
        Assert.Equal("Mismatched", StatusOf(await MatchAsync(id)));

        (await api.CreateClient().PostAsync("/dev/purchase-orders/PO-1008/receive-rest", content: null)).EnsureSuccessStatusCode();

        Assert.Equal("Matched", StatusOf(await MatchAsync(id)));
        Assert.Equal(1, await DebtsFor(id));
    }

    [Fact]
    public async Task A_matched_invoice_is_not_matched_again()
    {
        var id = await api.StoreReceivedInvoiceAsync("PO-1015", "MATCH-5");
        await MatchAsync(id);

        var again = await api.CreateClient().PostAsync($"/invoices/{id}/match", content: null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await DebtsFor(id));
    }

    [Fact]
    public async Task An_unknown_invoice_is_not_found() =>
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateClient().PostAsync($"/invoices/{Guid.NewGuid()}/match", content: null)).StatusCode);

    [Fact]
    public async Task Five_invoices_for_one_order_at_the_same_time_match_only_once()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++) ids.Add(await api.StoreReceivedInvoiceAsync("PO-1007", $"RACE-{i}"));

        var results = await Task.WhenAll(ids.Select(MatchAsync));

        Assert.Equal(1, results.Count(r => StatusOf(r) == "Matched"));
        Assert.Equal(4, results.Count(r => StatusOf(r) == "Mismatched"));
    }
}