namespace AgentLedger.Core.Policy;

/// <summary>
/// What a rule (or the whole engine) says about a payment proposal.
/// The numbers are the strictness: a higher number always wins.
/// </summary>
public enum Decision
{
    AutoApprove = 0, // nothing wrong found: money may move without a person
    NeedsHuman = 1,  // not wrong, but risky: a person must look first
    Reject = 2       // wrong: this payment must never happen
}

/// <summary>One rule's answer, with the reason a person (or an auditor) can read.</summary>
public sealed record RuleResult(Decision Decision, string Reason)
{
    public static RuleResult Pass(string reason) => new(Decision.AutoApprove, reason);
    public static RuleResult NeedsHuman(string reason) => new(Decision.NeedsHuman, reason);
    public static RuleResult Reject(string reason) => new(Decision.Reject, reason);
}
