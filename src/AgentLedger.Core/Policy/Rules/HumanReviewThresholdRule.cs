using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Large payments are allowed, but a person must look at them first.</summary>
public sealed class HumanReviewThresholdRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        if (ctx.ActivePolicyFor(p) is not { } policy)
            return RuleResult.Reject(PolicyContext.NoPolicyReason(p));

        return p.Amount.Amount > policy.HumanReviewThreshold
            ? RuleResult.NeedsHuman($"{p.Amount} is above the human review threshold of {policy.HumanReviewThreshold:0.00} {policy.Currency}")
            : RuleResult.Pass($"{p.Amount} is below the human review threshold");
    }
}
