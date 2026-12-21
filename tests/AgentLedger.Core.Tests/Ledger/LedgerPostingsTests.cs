using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Tests.Ledger;

public class LedgerPostingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private static Invoice MatchedInvoice()
    {
        var invoice = new Invoice(Guid.NewGuid(), "INV-1001", "PO-1001", new DateOnly(2026, 12, 18), new Money(1200m, "EUR"));
        invoice.AddLine("LAPTOP-14", "14-inch business laptop", 1, 1200m);
        invoice.MarkMatched();
        return invoice;
    }

    private static PaymentProposal ProposalFor(Invoice invoice) => new(
        invoice.Id, invoice.VendorId, invoice.Total, "DE00123456789012345678", new DateOnly(2026, 12, 28),
        "human:test", "Matched invoice", Now);

    private static decimal Balance(IEnumerable<JournalEntry> entries, string account) =>
        entries.SelectMany(e => e.Lines).Where(l => l.AccountCode == account).Sum(l => l.Amount.Amount);

    [Fact]
    public void Recording_an_invoice_debits_expenses_and_credits_payables()
    {
        var entry = LedgerPostings.InvoiceRecorded(MatchedInvoice(), Now);

        Assert.Equal(1200m, Balance([entry], ChartOfAccounts.Expenses));
        Assert.Equal(-1200m, Balance([entry], ChartOfAccounts.AccountsPayable));
    }

    [Fact]
    public void An_unmatched_invoice_is_not_recorded()
    {
        var invoice = new Invoice(Guid.NewGuid(), "INV-1002", "PO-1002", new DateOnly(2026, 12, 18), new Money(50m, "EUR"));

        Assert.Throws<InvalidOperationException>(() => LedgerPostings.InvoiceRecorded(invoice, Now));
    }

    [Fact]
    public void A_proposal_that_is_not_approved_cannot_be_paid()
    {
        var invoice = MatchedInvoice();
        var proposal = ProposalFor(invoice);
        proposal.SendToHuman("Amount above threshold");

        Assert.Throws<InvalidOperationException>(() => LedgerPostings.Payment(proposal, invoice, Now));
    }

    [Fact]
    public void Recording_then_paying_leaves_nothing_owed()
    {
        var invoice = MatchedInvoice();
        var proposal = ProposalFor(invoice);
        proposal.SendToHuman("Test");
        proposal.ApproveByHuman("Checked");

        var entries = new[] { LedgerPostings.InvoiceRecorded(invoice, Now), LedgerPostings.Payment(proposal, invoice, Now) };

        Assert.Equal(0m, Balance(entries, ChartOfAccounts.AccountsPayable)); // the debt is settled
        Assert.Equal(1200m, Balance(entries, ChartOfAccounts.Expenses));     // what we spent
        Assert.Equal(-1200m, Balance(entries, ChartOfAccounts.Bank));        // money left the bank
        Assert.Equal(0m, entries.SelectMany(e => e.Lines).Sum(l => l.Amount.Amount)); // the whole ledger balances
    }
}