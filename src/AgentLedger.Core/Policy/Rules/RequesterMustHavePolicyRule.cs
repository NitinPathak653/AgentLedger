
using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Only requesters with an active policy for this currency may propose payments. Also the kill switch.</summary>
public sealed class RequesterMustHavePolicyRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx) => ctx.AgentPolicy switch
    {
        null => RuleResult.Reject(PolicyContext.NoPolicyReason(p)),
        { IsEnabled: false } => RuleResult.Reject($"{p.RequestedBy} is switched off for {p.Amount.Currency} payments"),
        _ when ctx.ActivePolicyFor(p) is null => RuleResult.Reject(PolicyContext.NoPolicyReason(p)),
        _ => RuleResult.Pass($"{p.RequestedBy} has an active policy for {p.Amount.Currency}"),
    };
}
