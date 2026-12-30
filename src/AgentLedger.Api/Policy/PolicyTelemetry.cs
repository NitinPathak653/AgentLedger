using System.Diagnostics;
using System.Diagnostics.Metrics;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;

namespace AgentLedger.Api.Policy;

/// <summary>Step 18: the decision about the money, as a span and as a number. It only watches. The proof is still the audit log.</summary>
public static class PolicyTelemetry
{
    public const string Name = "AgentLedger.Api";

    private static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    private static readonly Counter<long> Decisions = Meter.CreateCounter<long>("agentledger.policy.decisions", "{decision}", "Answers of the policy engine");

    public static Activity? Start() => Source.StartActivity("policy_decision");

    public static void End(Activity? span, PaymentProposal proposal, PolicyDecision decision)
    {
        span?.SetTag("agentledger.requested_by", proposal.RequestedBy);
        span?.SetTag("agentledger.proposal_id", proposal.Id);
        span?.SetTag("agentledger.decision", decision.Outcome.ToString());
        foreach (var verdict in decision.Verdicts.Where(v => v.Decision != Decision.AutoApprove))
            span?.AddEvent(new ActivityEvent(verdict.Rule, tags: new() { ["decision"] = verdict.Decision.ToString() })); // the rules that did not say yes

        Decisions.Add(1, new("decision", decision.Outcome.ToString()), new("requested_by", proposal.RequestedBy));
    }
}