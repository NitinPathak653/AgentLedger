using System.Text.Json;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;

namespace AgentLedger.Core.Audit;

/// <summary>What we write in the audit log for each event in a payment proposal's life.</summary>
public static class AuditTrail
{
    public const string PolicyEngineActor = "system:policy-engine";
    public const string LedgerActor = "system:ledger";

    /// <summary>The requester asked for a payment. The reason is the requester's own justification.</summary>
    public static AuditEntry Proposed(PaymentProposal proposal, string idempotencyKey) =>
        About(proposal, proposal.CreatedAt, proposal.RequestedBy, AuditAction.PaymentProposed, proposal.Justification, new
        {
            invoiceId = proposal.InvoiceId,
            vendorId = proposal.VendorId,
            amount = proposal.Amount.ToString(),
            bankAccount = proposal.BankAccount,
            paymentDate = proposal.PaymentDate,
            idempotencyKey,
        });

    /// <summary>The policy engine answered. The details keep every rule's verdict, passes included.</summary>
    public static AuditEntry Decided(PaymentProposal proposal, PolicyDecision decision, DateTimeOffset now) =>
        About(proposal, now, PolicyEngineActor, AuditAction.PolicyDecided, decision.Summary, new
        {
            outcome = decision.Outcome.ToString(),
            rules = decision.Verdicts.Select(v => new { rule = v.Rule, decision = v.Decision.ToString(), reason = v.Reason }),
        });

    /// <summary>A person approved or rejected a waiting proposal. An agent can never appear here.</summary>
    public static AuditEntry HumanDecided(PaymentProposal proposal, string person, DateTimeOffset now)
    {
        if (!person.StartsWith("human:", StringComparison.Ordinal))
            throw new InvalidOperationException($"{person} is not a person; only a person can decide a waiting proposal.");

        var action = proposal.Status switch
        {
            ProposalStatus.Approved => AuditAction.HumanApproved,
            ProposalStatus.Rejected => AuditAction.HumanRejected,
            _ => throw new InvalidOperationException($"The proposal is {proposal.Status}; no person has decided it yet."),
        };

        return About(proposal, now, person, action, proposal.DecisionReason!, new { status = proposal.Status.ToString() });
    }

    /// <summary>The payment was written to the ledger.</summary>
    public static AuditEntry PaymentPosted(PaymentProposal proposal, JournalEntry payment) =>
        About(proposal, payment.PostedAt, LedgerActor, AuditAction.PaymentPosted, payment.Description, new
        {
            journalEntryId = payment.Id,
            amount = payment.TotalDebits.ToString(),
            bankAccount = proposal.BankAccount,
        });

    private static AuditEntry About(PaymentProposal proposal, DateTimeOffset at, string actor,
        AuditAction action, string reason, object details) =>
        new(at, actor, action, nameof(PaymentProposal), proposal.Id, reason, JsonSerializer.Serialize(details));
}