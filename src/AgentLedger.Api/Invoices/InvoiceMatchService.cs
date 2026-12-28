using System.Text.Json;
using AgentLedger.AI;
using AgentLedger.AI.Matching;
using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Matching;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Invoices;

/// <summary>Loads what the 3-way match needs, stores its answer, and asks for an explanation if there is a mismatch.</summary>
public class InvoiceMatchService(AgentLedgerDbContext db, LedgerService ledger, MismatchExplainer explainer, AiSettings ai, TimeProvider clock)
{
    public const string ExplainerActor = "system:mismatch-explainer";

    /// <summary>
    /// One transaction: the new status, the audit entry and, if it matches, the debt in the ledger.
    /// Returns null if there is no such invoice.
    /// </summary>
    /// <exception cref="InvalidOperationException">The invoice is already matched or paid.</exception>
    public async Task<(Invoice Invoice, MatchResult Result)?> MatchAsync(Guid invoiceId, string requestedBy, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Lock first, load second (Step 6): two invoices for one order must not both see "nothing billed yet".
        var poNumber = await db.Invoices.Where(i => i.Id == invoiceId).Select(i => i.PoNumber).SingleOrDefaultAsync(ct);
        if (poNumber is null) return null;
        await db.LockAsync($"po:{poNumber}", ct);

        var invoice = await db.Invoices.SingleAsync(i => i.Id == invoiceId, ct);
        var po = await db.PurchaseOrders.SingleOrDefaultAsync(p => p.PoNumber == poNumber, ct);
        var receipts = po is null ? [] : await db.GoodsReceipts.Where(r => r.PurchaseOrderId == po.Id).ToListAsync(ct);
        var otherInvoices = await db.Invoices.Where(i => i.PoNumber == poNumber && i.Id != invoiceId).ToListAsync(ct);

        var result = ThreeWayMatcher.Match(invoice, po, receipts, otherInvoices, MatchTolerance.Default);

        if (result.IsMatch) invoice.MarkMatched(); // both throw if it is already matched or paid
        else invoice.MarkMismatched();
        db.AuditLog.Add(AuditTrail.Matched(invoice, result, requestedBy, clock.GetUtcNow()));

        if (result.IsMatch) await ledger.RecordInvoiceAsync(invoice, ct); // saves, inside our open transaction
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (invoice, result);
    }

    /// <summary>Slow, so call it after MatchAsync: the answer is already stored, and no lock is held while the model writes.</summary>
    public async Task<MismatchExplanation> ExplainAsync(Invoice invoice, MatchResult result, CancellationToken ct)
    {
        var vendorName = await db.Vendors.Where(v => v.Id == invoice.VendorId).Select(v => v.Name).SingleAsync(ct);
        var explanation = await explainer.ExplainAsync(vendorName, result.Findings.Select(f => f.Message).ToList(), ct);

        db.AuditLog.Add(new AuditEntry(clock.GetUtcNow(), ExplainerActor, AuditAction.MismatchExplained,
            nameof(Invoice), invoice.Id, explanation.Text, JsonSerializer.Serialize(new
            {
                model = ai.Model,
                explanation.WrittenByModel,
                explanation.Problem,
                explanation.InputTokens,
                explanation.OutputTokens,
            }, JsonSerializerOptions.Web)));
        await db.SaveChangesAsync(ct);
        return explanation;
    }
}