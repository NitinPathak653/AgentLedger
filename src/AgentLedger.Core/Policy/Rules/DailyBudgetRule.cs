using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Limits how much a requester can auto-approve in one (UTC) day: the blast radius of a runaway agent.</summary>
public sealed class DailyBudgetRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        if (ctx.ActivePolicyFor(p) is not { } policy)
            return RuleResult.Reject(PolicyContext.NoPolicyReason(p));

        var afterThis = ctx.AutoApprovedToday + p.Amount; // Money: throws if the currencies differ

        return afterThis.Amount > policy.DailyBudget
            ? RuleResult.NeedsHuman($"Auto-approved today would reach {afterThis}, above the daily budget of {policy.DailyBudget:0.00} {policy.Currency}")
            : RuleResult.Pass($"Auto-approved today would be {afterThis}, within the daily budget");
    }
}
