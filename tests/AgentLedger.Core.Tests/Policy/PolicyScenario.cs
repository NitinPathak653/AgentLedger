using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Vendors;

namespace AgentLedger.Core.Tests.Policy;

/// <summary>
/// A payment that passes every rule by default. Each test changes one thing
/// with an object initializer, so it states only what is special about it.
/// </summary>
internal sealed class PolicyScenario
{
    public static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    public const string Agent = "agent:ap-agent-1";
    public const string VendorAccount = "DE00111122223333444455";

    public static AgentPolicy EurPolicy() =>
        new(Agent, "EUR", humanReviewThreshold: 5_000m, maxSinglePayment: 25_000m, dailyBudget: 10_000m);

    public decimal InvoiceTotal { get; init; } = 1_000m;
    public bool InvoiceMatched { get; init; } = true;
    public bool VendorActive { get; init; } = true;
    public int DaysSinceBankChange { get; init; } = 365;
    public decimal? ProposedAmount { get; init; }        // null: the invoice total
    public string? ProposedBankAccount { get; init; }    // null: the vendor's approved account
    public bool ProposalNamesAnotherVendor { get; init; }
    public string RequestedBy { get; init; } = Agent;
    public string Justification { get; init; } = "Matched invoice, Net 30 terms";
    public AgentPolicy? Policy { get; init; } = EurPolicy();
    public decimal AutoApprovedToday { get; init; }
    public ProposalStatus? EarlierProposalForThisInvoice { get; init; }
    public (string InvoiceNumber, ProposalStatus Status)? EarlierProposalForOtherInvoice { get; init; }

    public (PaymentProposal Proposal, PolicyContext Context) Build()
    {
        var vendor = new Vendor("Acme Office Supplies", VendorAccount, createdAt: Now.AddDays(-DaysSinceBankChange));
        if (!VendorActive) vendor.Deactivate();

        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var invoice = new Invoice(vendor.Id, "INV-1001", "PO-1001", today, new Money(InvoiceTotal, "EUR"));
        if (InvoiceMatched) invoice.MarkMatched();

        var proposal = new PaymentProposal(
            invoice.Id,
            ProposalNamesAnotherVendor ? Guid.NewGuid() : vendor.Id,
            new Money(ProposedAmount ?? InvoiceTotal, "EUR"),
            ProposedBankAccount ?? VendorAccount,
            today, RequestedBy, Justification, Now);

        var prior = new List<PriorProposal>();
        if (EarlierProposalForThisInvoice is { } status)
            prior.Add(new PriorProposal(Guid.NewGuid(), invoice.Id, invoice.InvoiceNumber, status));
        if (EarlierProposalForOtherInvoice is { } other)
            prior.Add(new PriorProposal(Guid.NewGuid(), Guid.NewGuid(), other.InvoiceNumber, other.Status));

        var context = new PolicyContext(invoice, vendor, Policy, new Money(AutoApprovedToday, "EUR"), prior, Now);
        return (proposal, context);
    }

    public RuleResult Run(IPaymentRule rule)
    {
        var (proposal, context) = Build();
        return rule.Evaluate(proposal, context);
    }
}
