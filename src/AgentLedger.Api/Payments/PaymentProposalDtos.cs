using AgentLedger.Api.Ledger;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;

namespace AgentLedger.Api.Payments;

record RuleVerdictDto(string Rule, string Decision, string Reason);

/// <summary>The answer to POST /payment-proposals: the decision, with every rule's verdict.</summary>
record ProposalDecisionDto(Guid ProposalId, string Status, string Reason, string Amount,
    List<RuleVerdictDto> Rules, JournalEntryDto? Payment)
{
    public static ProposalDecisionDto From(PaymentProposal proposal, PolicyDecision decision, JournalEntry? payment) => new(
        proposal.Id,
        proposal.Status.ToString(),
        decision.Summary,
        proposal.Amount.ToString(),
        decision.Verdicts.Select(v => new RuleVerdictDto(v.Rule, v.Decision.ToString(), v.Reason)).ToList(),
        payment is null ? null : JournalEntryDto.From(payment));
}

/// <summary>A proposal as it is now, for GET.</summary>
record PaymentProposalDto(Guid Id, string Status, string InvoiceNumber, string Vendor, decimal Amount, string Currency,
    string RequestedBy, string Justification, string? DecisionReason, DateTimeOffset CreatedAt);