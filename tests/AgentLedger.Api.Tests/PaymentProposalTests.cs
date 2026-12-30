using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Payments;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AgentLedger.Api.Tests;

// Each test uses its own purchase orders, so the tests cannot disturb each other.
[Collection("api")]
public class PaymentProposalTests(ApiFactory api)
{
    private static string NewKey() => Guid.NewGuid().ToString();

    private static async Task<string> StatusOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString()!;

    private Task<List<PaymentProposal>> ProposalsFor(params Guid[] invoiceIds) =>
        api.WithDbAsync(db => db.PaymentProposals.Where(p => invoiceIds.Contains(p.InvoiceId)).ToListAsync());

    [Fact]
    public async Task A_clean_payment_is_created_paid_and_audited()
    {
        var invoiceId = await api.RecordInvoiceAsync("PO-1002");

        var response = await api.ProposeAsync(invoiceId, NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("AutoApproved", await StatusOf(response));
        var proposal = Assert.Single(await ProposalsFor(invoiceId));
        var actions = await api.WithDbAsync(db => db.AuditLog
            .Where(a => a.EntityId == proposal.Id).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync());
        Assert.Equal([AuditAction.PaymentProposed, AuditAction.PolicyDecided, AuditAction.PaymentPosted], actions);
    }

    [Fact]
    public async Task A_retry_with_the_same_key_gets_the_same_answer()
    {
        var invoiceId = await api.RecordInvoiceAsync("PO-1016");
        var key = NewKey();

        var first = await api.ProposeAsync(invoiceId, key);
        var retry = await api.ProposeAsync(invoiceId, key);

        Assert.Equal(await first.Content.ReadAsStringAsync(), await retry.Content.ReadAsStringAsync());
        Assert.False(first.Headers.Contains("Idempotency-Replayed"));
        Assert.True(retry.Headers.Contains("Idempotency-Replayed"));
        Assert.Single(await ProposalsFor(invoiceId));
    }

    [Fact]
    public async Task The_same_key_with_a_different_body_is_refused()
    {
        var invoiceId = await api.RecordInvoiceAsync("PO-1017");
        var key = NewKey();
        await api.ProposeAsync(invoiceId, key);

        var response = await api.ProposeAsync(invoiceId, key, justification: "Something else");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Single(await ProposalsFor(invoiceId));
    }

    [Fact]
    public async Task A_request_without_a_key_is_refused()
    {
        var response = await api.ProposeAsync(Guid.NewGuid(), key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_requester_cannot_send_a_bank_account()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payment-proposals")
        {
            Content = JsonContent.Create(new { invoiceId = Guid.NewGuid(), justification = "New bank details", bankAccount = "DE00999988887777666655" }),
        };
        request.Headers.Add("X-Requested-By", "agent:ap-agent-1");
        request.Headers.Add("Idempotency-Key", NewKey());

        var response = await api.CreateClientWithKey(ApiFactory.McpServerKey).SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_person_approves_a_waiting_proposal_once()
    {
        var client = api.CreateClient();
        var response = await api.ProposeAsync(await api.RecordInvoiceAsync("PO-1006"), NewKey()); // 19,974 EUR
        Assert.Equal("NeedsHuman", await StatusOf(response));
        var proposalUrl = response.Headers.Location!.ToString();
        var id = proposalUrl.Split('/').Last();

        var waiting = await client.GetFromJsonAsync<List<JsonElement>>("/payment-proposals?status=NeedsHuman");
        Assert.Contains(waiting!, p => p.GetProperty("id").GetString() == id);

        var approve = await client.PostAsJsonAsync($"/approvals/{id}/approve", new { reason = "Compared with the order" });
        var rejectLater = await client.PostAsJsonAsync($"/approvals/{id}/reject", new { reason = "Changed my mind" });

        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, rejectLater.StatusCode);
        Assert.Equal("Approved", (await client.GetFromJsonAsync<JsonElement>(proposalUrl)).GetProperty("status").GetString());
        var audit = await client.GetFromJsonAsync<List<JsonElement>>($"{proposalUrl}/audit");
        Assert.Equal(["PaymentProposed", "PolicyDecided", "HumanApproved", "PaymentPosted"],
            audit!.Select(a => a.GetProperty("action").GetString()));
    }

    [Fact]
    public async Task Ten_parallel_requests_with_one_key_create_one_proposal()
    {
        var invoiceId = await api.RecordInvoiceAsync("PO-1018");
        var key = NewKey();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => api.ProposeAsync(invoiceId, key)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(9, responses.Count(r => r.Headers.Contains("Idempotency-Replayed")));
        Assert.Single(await ProposalsFor(invoiceId));
    }

    [Fact]
    public async Task Parallel_proposals_cannot_overspend_the_daily_budget()
    {
        // Three invoices from three vendors, about 7,000 EUR each, and a budget with room for only one.
        await api.AddPolicyAsync("agent:budget-test", threshold: 10_000m, cap: 10_000m, budget: 10_000m);
        var invoiceIds = new List<Guid>();
        foreach (var po in new[] { "PO-1004", "PO-1010", "PO-1021" })
            invoiceIds.Add(await api.RecordInvoiceAsync(po));

        await Task.WhenAll(invoiceIds.Select(id => api.ProposeAsync(id, NewKey(), requester: "agent:budget-test")));

        // The first one in is paid. The others would break the budget, so they wait for a person.
        var statuses = (await ProposalsFor([.. invoiceIds])).Select(p => p.Status).ToList();
        Assert.Equal(1, statuses.Count(s => s == ProposalStatus.AutoApproved));
        Assert.Equal(2, statuses.Count(s => s == ProposalStatus.NeedsHuman));
    }

    [Fact]
    public async Task Two_agents_cannot_both_propose_the_same_invoice()
    {
        await api.AddPolicyAsync("agent:twin-a", threshold: 5_000m, cap: 25_000m, budget: 10_000m);
        await api.AddPolicyAsync("agent:twin-b", threshold: 5_000m, cap: 25_000m, budget: 10_000m);
        var invoiceId = await api.RecordInvoiceAsync("PO-1019"); // 12,950 EUR: needs a human

        await Task.WhenAll(
            api.ProposeAsync(invoiceId, NewKey(), requester: "agent:twin-a"),
            api.ProposeAsync(invoiceId, NewKey(), requester: "agent:twin-b"));

        var statuses = (await ProposalsFor(invoiceId)).Select(p => p.Status).Order().ToList();
        Assert.Equal([ProposalStatus.NeedsHuman, ProposalStatus.Rejected], statuses);
    }

    [Theory]
    [InlineData("""DELETE FROM "AuditLog" """)]
    [InlineData("""UPDATE "AuditLog" SET "Reason" = 'Nothing to see here' """)]
    [InlineData("""DELETE FROM "LedgerEntries" """)]
    [InlineData("""UPDATE "JournalEntries" SET "Description" = 'Something else' """)]
    public async Task The_database_refuses_to_change_history(string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            api.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql)));

        Assert.Contains("append-only", error.MessageText);
    }
}