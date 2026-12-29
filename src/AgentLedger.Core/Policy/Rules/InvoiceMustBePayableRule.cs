using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Only a matched invoice is paid, and only for exactly what we owe today.</summary>
public sealed class InvoiceMustBePayableRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        var invoice = ctx.Invoice;

        if (p.InvoiceId != invoice.Id)
            return RuleResult.Reject("The proposal is for a different invoice");
        if (invoice.Status != InvoiceStatus.Matched)
            return RuleResult.Reject($"Invoice {invoice.InvoiceNumber} is {invoice.Status}; only a matched invoice can be paid");

        var due = invoice.AmountDueOn(DateOnly.FromDateTime(ctx.Now.UtcDateTime));
        if (p.Amount != due)
            return RuleResult.Reject($"Proposed amount {p.Amount} differs from the {due} that is due today");

        return RuleResult.Pass(due == invoice.Total
            ? $"Invoice {invoice.InvoiceNumber} is matched and the amount agrees"
            : FormattableString.Invariant($"Invoice {invoice.InvoiceNumber} is matched; {due} is {invoice.Total} minus the discount until {invoice.DiscountUntil:yyyy-MM-dd}"));
    }
}