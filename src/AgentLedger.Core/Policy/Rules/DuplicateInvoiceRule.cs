using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Never pay the same invoice twice, even when it comes back with a differently written number.</summary>
public sealed class DuplicateInvoiceRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        var number = Normalise(ctx.Invoice.InvoiceNumber);

        foreach (var prior in ctx.PriorProposals.Where(x => x.Status != ProposalStatus.Rejected))
        {
            if (prior.InvoiceId == p.InvoiceId)
                return RuleResult.Reject($"Invoice {ctx.Invoice.InvoiceNumber} already has a proposal that is {prior.Status}");
            if (Normalise(prior.InvoiceNumber) == number)
                return RuleResult.Reject($"Invoice {ctx.Invoice.InvoiceNumber} looks like a duplicate of {prior.InvoiceNumber}, which already has a proposal that is {prior.Status}");
        }

        return RuleResult.Pass("No earlier payment for this invoice");
    }

    /// <summary>"inv-0042 ", "INV 0042" and "INV0042" are the same invoice number.</summary>
    public static string Normalise(string invoiceNumber) =>
        string.Concat(invoiceNumber.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
