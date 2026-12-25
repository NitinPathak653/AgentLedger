using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>We only pay active vendors from master data, and only the vendor the invoice is from.</summary>
public sealed class VendorAllowlistRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        if (p.VendorId != ctx.Vendor.Id)
            return RuleResult.Reject("The proposal names a different vendor from the invoice");
        if (!ctx.Vendor.IsActive)
            return RuleResult.Reject($"Vendor {ctx.Vendor.Name} is not an active supplier");

        return RuleResult.Pass($"Vendor {ctx.Vendor.Name} is active");
    }
}
