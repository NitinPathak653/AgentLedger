namespace AgentLedger.Core.Audit;

public enum AuditAction
{
    PaymentProposed, // someone asked for a payment
    PolicyDecided,   // the policy engine answered
    HumanApproved,   // a person said yes
    HumanRejected,   // a person said no
    PaymentPosted,   // money moved in the ledger
    InvoiceExtracted, // the AI read a document, and the code accepted the result
    ExtractionFailed, // the AI read a document, and a person has to look at it
    InvoiceMatched,    // it agrees with the purchase order and the goods receipts
    InvoiceMismatched, // it does not, and the details say why
    MismatchExplained,  // a text for people about a mismatch; it decides nothing
    ContractIngested,   // a contract was cut into chunks and stored for searching
    PaymentPlanned,    // the contract said when to pay, or a person has to read it
    AgentSwitchedOff,  // a person used the kill switch
    AgentSwitchedOn    // and switched the agent on again
}

/// <summary>
/// One line of the audit log: who did what, to what, when and why.
/// Once written it never changes and is never deleted.
/// </summary>
public class AuditEntry
{
    public long Id { get; private set; }                      // set by the database: 1, 2, 3, ...
    public DateTimeOffset OccurredAt { get; private set; }
    public string Actor { get; private set; } = null!;        // "agent:...", "human:..." or "system:..."
    public AuditAction Action { get; private set; }
    public string EntityType { get; private set; } = null!;   // e.g. "PaymentProposal"
    public Guid EntityId { get; private set; }
    public string Reason { get; private set; } = null!;
    public string Details { get; private set; } = null!;      // JSON: the facts at that moment

    private AuditEntry() { } // for EF Core

    public AuditEntry(DateTimeOffset occurredAt, string actor, AuditAction action,
        string entityType, Guid entityId, string reason, string details)
    {
        if (string.IsNullOrWhiteSpace(actor))
            throw new ArgumentException("An audit entry must say who acted.", nameof(actor));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("An audit entry must say why.", nameof(reason));

        OccurredAt = occurredAt;
        Actor = actor;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Reason = reason;
        Details = details;
    }
}