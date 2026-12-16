using AgentLedger.Core.Common;

namespace AgentLedger.Core.Payments;

public enum ProposalStatus
{
    Pending,       // created, policy engine not run yet
    AutoApproved,  // every rule said yes
    NeedsHuman,    // waiting in the approval inbox
    Approved,      // a human said yes
    Rejected       // a rule or a human said no
}

/// <summary>
/// A request to pay an invoice. Creating one never moves money: it only asks.
/// </summary>
public class PaymentProposal
{
    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid VendorId { get; private set; }
    public Money Amount { get; private set; } = null!;
    public string BankAccount { get; private set; } = null!;
    public DateOnly PaymentDate { get; private set; }
    public string RequestedBy { get; private set; } = null!;   // e.g. "agent:ap-agent-1" or "human:nitin"
    public string Justification { get; private set; } = null!;
    public ProposalStatus Status { get; private set; }
    public string? DecisionReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private PaymentProposal() { } // for EF Core

    public PaymentProposal(Guid invoiceId, Guid vendorId, Money amount, string bankAccount,
        DateOnly paymentDate, string requestedBy, string justification, DateTimeOffset createdAt)
    {
        if (!amount.IsPositive)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be positive.");
        if (string.IsNullOrWhiteSpace(requestedBy))
            throw new ArgumentException("We must always know who asked for a payment.", nameof(requestedBy));

        Id = Guid.CreateVersion7();
        InvoiceId = invoiceId;
        VendorId = vendorId;
        Amount = amount;
        BankAccount = bankAccount.Replace(" ", "").ToUpperInvariant();
        PaymentDate = paymentDate;
        RequestedBy = requestedBy;
        Justification = justification;
        Status = ProposalStatus.Pending;
        CreatedAt = createdAt;
    }

    public void AutoApprove(string reason) => Decide(ProposalStatus.AutoApproved, reason, ProposalStatus.Pending);
    public void SendToHuman(string reason) => Decide(ProposalStatus.NeedsHuman, reason, ProposalStatus.Pending);
    public void Reject(string reason) => Decide(ProposalStatus.Rejected, reason, ProposalStatus.Pending, ProposalStatus.NeedsHuman);
    public void ApproveByHuman(string reason) => Decide(ProposalStatus.Approved, reason, ProposalStatus.NeedsHuman);

    private void Decide(ProposalStatus next, string reason, params ProposalStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status))
            throw new InvalidOperationException($"A proposal that is {Status} cannot become {next}.");
        Status = next;
        DecisionReason = reason;
    }
}