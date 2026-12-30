using System.Text.Json;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Tests.Policy;

namespace AgentLedger.Core.Tests.Audit;

public class AuditTrailTests
{
    private static readonly DateTimeOffset Now = PolicyScenario.Now;

    private static (PaymentProposal Proposal, PolicyDecision Decision) Decide(PolicyScenario scenario)
    {
        var (proposal, context) = scenario.Build();
        var decision = PolicyEngine.CreateDefault().Evaluate(proposal, context);
        decision.ApplyTo(proposal);
        return (proposal, decision);
    }

    [Fact]
    public void A_proposal_is_logged_with_who_asked_and_why()
    {
        var (proposal, _) = new PolicyScenario().Build();

        var entry = AuditTrail.Proposed(proposal, "key-1");

        Assert.Equal(PolicyScenario.Agent, entry.Actor);
        Assert.Equal(AuditAction.PaymentProposed, entry.Action);
        Assert.Equal(proposal.Id, entry.EntityId);
        Assert.Equal(proposal.Justification, entry.Reason);
        Assert.Contains("key-1", entry.Details);
    }

    [Fact]
    public void A_decision_is_logged_with_every_rule()
    {
        var (proposal, decision) = Decide(new PolicyScenario { VendorActive = false });

        var entry = AuditTrail.Decided(proposal, decision, Now);

        Assert.Equal(AuditTrail.PolicyEngineActor, entry.Actor);
        using var details = JsonDocument.Parse(entry.Details);
        Assert.Equal("Reject", details.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(9, details.RootElement.GetProperty("rules").GetArrayLength());
    }

    [Fact]
    public void A_person_approving_is_logged_as_that_person()
    {
        var (proposal, _) = Decide(new PolicyScenario { InvoiceTotal = 7_000m });
        proposal.ApproveByHuman("Checked with the buyer");

        var entry = AuditTrail.HumanDecided(proposal, "human:nitin", Now);

        Assert.Equal("human:nitin", entry.Actor);
        Assert.Equal(AuditAction.HumanApproved, entry.Action);
        Assert.Equal("Checked with the buyer", entry.Reason);
    }

    [Fact]
    public void An_agent_cannot_be_logged_as_the_approver()
    {
        var (proposal, _) = Decide(new PolicyScenario { InvoiceTotal = 7_000m });
        proposal.ApproveByHuman("I am sure it is fine");

        Assert.Throws<InvalidOperationException>(() => AuditTrail.HumanDecided(proposal, PolicyScenario.Agent, Now));
    }

    [Fact]
    public void Only_a_person_can_use_the_kill_switch()
    {
        var policy = new AgentPolicy(PolicyScenario.Agent, "EUR", 5_000m, 25_000m, 10_000m);
        policy.Disable();

        var entry = AuditTrail.Switched(policy, "human:nitin", "Strange proposals since this morning", Now);

        Assert.Equal(("human:nitin", AuditAction.AgentSwitchedOff, policy.Id), (entry.Actor, entry.Action, entry.EntityId));
        Assert.Throws<InvalidOperationException>(() => AuditTrail.Switched(policy, PolicyScenario.Agent, "I feel fine", Now));
    }

    [Theory]
    [InlineData("", "a reason")]
    [InlineData("human:nitin", " ")]
    public void An_entry_without_an_actor_or_a_reason_is_refused(string actor, string reason)
    {
        Assert.Throws<ArgumentException>(() =>
            new AuditEntry(Now, actor, AuditAction.PaymentProposed, "PaymentProposal", Guid.NewGuid(), reason, "{}"));
    }
}