using AgentLedger.Api.Data;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Ledger;

/// <summary>
/// Writes to the ledger. Core decides what the entries are (LedgerPostings);
/// this class only loads what is needed and saves everything in one transaction.
/// </summary>
public class LedgerService(AgentLedgerDbContext db, TimeProvider clock)
{
    public async Task<JournalEntry> RecordInvoiceAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        var entry = LedgerPostings.InvoiceRecorded(invoice, clock.GetUtcNow());
        db.JournalEntries.Add(entry);

        // One SaveChanges = one database transaction: the invoice (if it is new)
        // and its journal entry are stored together, or not at all.
        await db.SaveChangesAsync(cancellationToken);
        return entry;
    }

    public async Task<JournalEntry> PayAsync(PaymentProposal proposal, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.SingleAsync(i => i.Id == proposal.InvoiceId, cancellationToken);

        var entry = LedgerPostings.Payment(proposal, invoice, clock.GetUtcNow()); // throws unless approved
        invoice.MarkPaid();                                                       // throws unless Matched
        db.JournalEntries.Add(entry);

        // One transaction: the proposal, the invoice's new status and the payment entry.
        await db.SaveChangesAsync(cancellationToken);
        return entry;
    }
}