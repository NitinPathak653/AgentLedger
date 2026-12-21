using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;
using static AgentLedger.Core.Ledger.JournalLine;

namespace AgentLedger.Core.Ledger;

/// <summary>
/// The accounting rules of accounts payable, in one place: which accounts
/// each business event debits and credits.
/// </summary>
public static class LedgerPostings
{
    /// <summary>A matched invoice becomes a debt: debit Expenses, credit Accounts Payable.</summary>
    public static JournalEntry InvoiceRecorded(Invoice invoice, DateTimeOffset postedAt)
    {
        if (invoice.Status != InvoiceStatus.Matched)
            throw new InvalidOperationException($"Invoice {invoice.InvoiceNumber} is {invoice.Status}; only a matched invoice is recorded as a debt.");

        return new JournalEntry(JournalEntryKind.InvoiceRecorded, invoice.Id,
            $"Invoice {invoice.InvoiceNumber} recorded", postedAt,
            [
                Debit(ChartOfAccounts.Expenses, invoice.Total),
                Credit(ChartOfAccounts.AccountsPayable, invoice.Total),
            ]);
    }

    /// <summary>Paying an approved proposal: debit Accounts Payable, credit Bank.</summary>
    public static JournalEntry Payment(PaymentProposal proposal, Invoice invoice, DateTimeOffset postedAt)
    {
        if (proposal.Status is not (ProposalStatus.AutoApproved or ProposalStatus.Approved))
            throw new InvalidOperationException($"The proposal is {proposal.Status}; only an approved proposal can be paid.");
        if (proposal.InvoiceId != invoice.Id)
            throw new InvalidOperationException("The proposal is for a different invoice.");
        if (proposal.Amount != invoice.Total)
            throw new InvalidOperationException($"The proposal amount {proposal.Amount} differs from the invoice total {invoice.Total}.");

        return new JournalEntry(JournalEntryKind.Payment, invoice.Id,
            $"Payment of invoice {invoice.InvoiceNumber} (proposal {proposal.Id})", postedAt,
            [
                Debit(ChartOfAccounts.AccountsPayable, proposal.Amount),
                Credit(ChartOfAccounts.Bank, proposal.Amount),
            ]);
    }
}