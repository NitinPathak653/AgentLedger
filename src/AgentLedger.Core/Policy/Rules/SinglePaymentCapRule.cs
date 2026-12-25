using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>A requester can never propose a single payment above its cap, whatever the reason.</summary>
public sealed class SinglePaymentCapRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        if (ctx.ActivePolicyFor(p) is not { } policy)
            return RuleResult.Reject(PolicyContext.NoPolicyReason(p));

        return p.Amount.Amount > policy.MaxSinglePayment
            ? RuleResult.Reject($"{p.Amount} is above {p.RequestedBy}'s single payment cap of {policy.MaxSinglePayment:0.00} {policy.Currency}")
            : RuleResult.Pass($"{p.Amount} is within the single payment cap");
    }
}
