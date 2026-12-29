using AgentLedger.Core.Common;
using AgentLedger.Core.Contracts;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Policy.Rules;
using AgentLedger.Core.Vendors;

namespace AgentLedger.Core.Tests.Invoices;

public class InvoiceDiscountTests
{
    private static readonly DateOnly InvoiceDate = new(2026, 12, 18);
    private static readonly DateOnly LastDay = new(2026, 12, 28);
    private static readonly PaymentTerms Acme = new(30, new EarlyPaymentDiscount(2m, 10));

    private static Money Eur(decimal amount) => new(amount, "EUR");
    private static DateTimeOffset Noon(DateOnly day) => new(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    /// <summary>The Acme invoice of Step 14: 1,661.70 EUR, 2% within 10 days.</summary>
    private static Invoice PlannedInvoice()
    {
        var invoice = new Invoice(Guid.NewGuid(), "INV-1001", "PO-1001", InvoiceDate, Eur(1_661.70m));
        invoice.MarkMatched();
        invoice.UseDiscountOf(PaymentPlanner.Plan(invoice.Total, InvoiceDate, Acme, InvoiceDate));
        return invoice;
    }

    private static PaymentProposal ProposalFor(Invoice invoice, decimal amount, DateOnly day) => new(
        invoice.Id, invoice.VendorId, Eur(amount), "DE00123456789012345678", day, "agent:test", "Matched invoice", Noon(day));

    [Theory]
    [InlineData(27, 1_628.47)]
    [InlineData(28, 1_628.47)] // the last day still counts
    [InlineData(29, 1_661.70)]
    public void The_discount_ends_with_its_last_day(int day, decimal expected) =>
        Assert.Equal(Eur(expected), PlannedInvoice().AmountDueOn(new DateOnly(2026, 12, day)));

    [Fact]
    public void Without_a_plan_the_whole_total_is_due() =>
        Assert.Equal(Eur(500m), new Invoice(Guid.NewGuid(), "INV-1", "PO-1", InvoiceDate, Eur(500m)).AmountDueOn(InvoiceDate));

    [Fact]
    public void The_newest_plan_counts()
    {
        var invoice = PlannedInvoice();

        invoice.UseDiscountOf(null); // this time a person has to read the contract

        Assert.Equal(invoice.Total, invoice.AmountDueOn(InvoiceDate));
    }

    [Fact]
    public void A_plan_for_another_total_is_refused() =>
        Assert.Throws<InvalidOperationException>(() =>
            PlannedInvoice().UseDiscountOf(PaymentPlanner.Plan(Eur(9_999m), InvoiceDate, Acme, InvoiceDate)));

    [Theory]
    [InlineData(28, 1_628.47, Decision.AutoApprove)]
    [InlineData(28, 1_661.70, Decision.Reject)] // too much
    [InlineData(29, 1_628.47, Decision.Reject)] // too late
    [InlineData(29, 1_661.70, Decision.AutoApprove)]
    public void The_policy_accepts_only_what_is_due_today(int day, decimal amount, Decision expected)
    {
        var invoice = PlannedInvoice();
        var today = new DateOnly(2026, 12, day);
        var vendor = new Vendor("Acme Office Supplies", "DE00123456789012345678", createdAt: Noon(InvoiceDate));
        var context = new PolicyContext(invoice, vendor, AgentPolicy: null, Eur(0m), [], Noon(today));

        Assert.Equal(expected, new InvoiceMustBePayableRule().Evaluate(ProposalFor(invoice, amount, today), context).Decision);
    }

    [Fact]
    public void The_whole_debt_is_settled_with_less_money()
    {
        var invoice = PlannedInvoice();
        var proposal = ProposalFor(invoice, 1_628.47m, LastDay);
        proposal.AutoApprove("Test");

        var lines = LedgerPostings.Payment(proposal, invoice, Noon(LastDay)).Lines.ToDictionary(l => l.AccountCode, l => l.Amount.Amount);

        Assert.Equal(1_661.70m, lines[ChartOfAccounts.AccountsPayable]);
        Assert.Equal(-1_628.47m, lines[ChartOfAccounts.Bank]);
        Assert.Equal(-33.23m, lines[ChartOfAccounts.DiscountsReceived]);
    }

    [Fact]
    public void An_approval_that_comes_too_late_is_not_paid()
    {
        var invoice = PlannedInvoice();
        var proposal = ProposalFor(invoice, 1_628.47m, LastDay);
        proposal.SendToHuman("Test");
        proposal.ApproveByHuman("One day late");

        Assert.Throws<InvalidOperationException>(() => LedgerPostings.Payment(proposal, invoice, Noon(LastDay.AddDays(1))));
    }
}