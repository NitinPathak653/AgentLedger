using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy;

/// <summary>
/// One small, deterministic check on a payment proposal.
/// The same proposal and context must always give the same result.
/// </summary>
public interface IPaymentRule
{
    RuleResult Evaluate(PaymentProposal proposal, PolicyContext ctx);
}
