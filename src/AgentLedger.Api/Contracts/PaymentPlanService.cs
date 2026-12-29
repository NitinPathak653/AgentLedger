using System.Text.Json;
using AgentLedger.AI;
using AgentLedger.AI.Contracts;
using AgentLedger.Api.Data;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Contracts;
using AgentLedger.Core.Invoices;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Contracts;

/// <summary>Plan is null if a person has to read the contract; Terms.Problems then says why.</summary>
public sealed record InvoicePlan(Invoice Invoice, PaymentPlan? Plan, PaymentTermsResult Terms);

/// <summary>Invoice in, payment date out: search the vendor's contract, let the model read it, check it, calculate.</summary>
public class PaymentPlanService(AgentLedgerDbContext db, ContractSearch search, PaymentTermsReader reader, AiSettings ai, TimeProvider clock)
{
    public const string PlannerActor = "system:payment-planner";

    /// <summary>For each question. Fewer than when a person asks: the right clause was always among the first three (Step 10).</summary>
    private const int HitsPerQuestion = 3;

    /// <returns>Null if there is no such invoice.</returns>
    public async Task<InvoicePlan?> PlanAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null) return null;

        var hits = new List<ContractHit>();
        foreach (var question in PaymentTermsReader.Questions)
            hits.AddRange(await search.FindAsync(invoice.VendorId, question, ct, HitsPerQuestion));

        // Both questions find some of the same clauses. Send each one once, in the order of the contract.
        var clauses = hits.DistinctBy(h => (h.DocumentId, h.Number)).OrderBy(h => h.FileName).ThenBy(h => h.Number).ToList();
        var terms = await reader.ReadAsync(clauses.Select(h => h.ToSource()).ToList(), ct);

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var plan = terms.Terms is null ? null : PaymentPlanner.Plan(invoice.Total, invoice.InvoiceDate, terms.Terms, today);
        invoice.UseDiscountOf(plan); // from checked terms only; stored together with the audit entry below

        db.AuditLog.Add(new AuditEntry(clock.GetUtcNow(), PlannerActor, AuditAction.PaymentPlanned, nameof(Invoice), invoice.Id,
            plan?.Reason ?? $"A person has to read the contract: {string.Join(" ", terms.Problems)}",
            JsonSerializer.Serialize(new
            {
                terms.Terms,
                terms.Raw,
                clauses = terms.UsedSources.Select(s => new { s.FileName, s.Heading }),
                contracts = clauses.Select(h => new { h.FileName, h.Sha256 }).Distinct(), // exactly which version we read
                model = ai.Model,
                terms.InputTokens,
                terms.OutputTokens,
            }, JsonSerializerOptions.Web)));
        await db.SaveChangesAsync(ct);
        return new InvoicePlan(invoice, plan, terms);
    }
}