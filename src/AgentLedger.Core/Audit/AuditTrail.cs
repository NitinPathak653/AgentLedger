using System.Text.Json;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Matching;

namespace AgentLedger.Core.Audit;

/// <summary>What we write in the audit log for each event in a payment proposal's life.</summary>
public static class AuditTrail
{
    public const string PolicyEngineActor = "system:policy-engine";
    public const string LedgerActor = "system:ledger";
    public const string MatcherActor = "system:three-way-match";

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
        RequirePerson(person, "decide a waiting proposal");

        var action = proposal.Status switch
        {
            ProposalStatus.Approved => AuditAction.HumanApproved,
            ProposalStatus.Rejected => AuditAction.HumanRejected,
            _ => throw new InvalidOperationException($"The proposal is {proposal.Status}; no person has decided it yet."),
        };

        return About(proposal, now, person, action, proposal.DecisionReason!, new { status = proposal.Status.ToString() });
    }

    /// <summary>a person used the kill switch. One entry per currency, because the limits are per currency.</summary>
    public static AuditEntry Switched(AgentPolicy policy, string person, string reason, DateTimeOffset now)
    {
        RequirePerson(person, "switch an agent on or off");
        return new(now, person, policy.IsEnabled ? AuditAction.AgentSwitchedOn : AuditAction.AgentSwitchedOff,
            nameof(AgentPolicy), policy.Id, reason, JsonSerializer.Serialize(new { agent = policy.RequestedBy, currency = policy.Currency }));
    }

    private static void RequirePerson(string name, string action)
    {
        if (!name.StartsWith("human:", StringComparison.Ordinal))
            throw new InvalidOperationException($"{name} is not a person; only a person can {action}.");
    }

    /// <summary>The payment was written to the ledger.</summary>
    public static AuditEntry PaymentPosted(PaymentProposal proposal, JournalEntry payment) =>
        About(proposal, payment.PostedAt, LedgerActor, AuditAction.PaymentPosted, payment.Description, new
        {
            journalEntryId = payment.Id,
            amount = proposal.Amount.ToString(), // what left the bank; the debt can be higher (discount)
            bankAccount = proposal.BankAccount,
        });

    /// <summary>The 3-way match gave its answer. The details keep every finding and every difference we let pass.</summary>
    public static AuditEntry Matched(Invoice invoice, MatchResult result, string requestedBy, DateTimeOffset now) =>
        new(now, MatcherActor, result.IsMatch ? AuditAction.InvoiceMatched : AuditAction.InvoiceMismatched,
            nameof(Invoice), invoice.Id,
            result.IsMatch
                ? $"Agrees with purchase order {invoice.PoNumber} and its goods receipts"
                : $"{result.Findings.Count} problem(s): {string.Join(", ", result.Findings.Select(f => f.Problem).Distinct())}",
            JsonSerializer.Serialize(new
            {
                requestedBy,
                findings = result.Findings.Select(f => new { problem = f.Problem.ToString(), itemCode = f.ItemCode, message = f.Message }),
                acceptedDifferences = result.AcceptedDifferences,
            }));

    private static AuditEntry About(PaymentProposal proposal, DateTimeOffset at, string actor,
        AuditAction action, string reason, object details) =>
        new(at, actor, action, nameof(PaymentProposal), proposal.Id, reason, JsonSerializer.Serialize(details));
}