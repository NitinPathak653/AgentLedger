using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Only a matched invoice is paid, and only for exactly what it says.</summary>
public sealed class InvoiceMustBePayableRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        var invoice = ctx.Invoice;

        if (p.InvoiceId != invoice.Id)
            return RuleResult.Reject("The proposal is for a different invoice");
        if (invoice.Status != InvoiceStatus.Matched)
            return RuleResult.Reject($"Invoice {invoice.InvoiceNumber} is {invoice.Status}; only a matched invoice can be paid");
        if (p.Amount != invoice.Total)
            return RuleResult.Reject($"Proposed amount {p.Amount} differs from the invoice total {invoice.Total}");

        return RuleResult.Pass($"Invoice {invoice.InvoiceNumber} is matched and the amount agrees");
    }
}
