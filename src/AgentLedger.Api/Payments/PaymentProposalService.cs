using System.Text.Json;
using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Api.Policy;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Payments;

public enum ProposeOutcome { Created, Replayed, KeyReused, InvoiceNotFound }

public sealed record ProposeResult(ProposeOutcome Outcome, Guid ProposalId = default, string ResponseJson = "");

/// <summary>
/// The one way a payment proposal is created, approved or rejected. Each method is one
/// database transaction: the proposal, the payment, the audit log and the idempotency
/// record are stored together, or not at all.
/// </summary>
public class PaymentProposalService(AgentLedgerDbContext db, PaymentPolicyService policy, LedgerService ledger, TimeProvider clock)
{
    public async Task<ProposeResult> ProposeAsync(ProposePaymentRequest request, string requestedBy,
        string idempotencyKey, CancellationToken ct)
    {
        var requestHash = IdempotencyRecord.Hash(request);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"requester:{requestedBy}", ct); // one request at a time per requester

        // 1. Have we answered this request before?
        var earlier = await db.IdempotencyRecords
            .SingleOrDefaultAsync(r => r.RequestedBy == requestedBy && r.Key == idempotencyKey, ct);
        if (earlier is not null)
            return earlier.RequestHash == requestHash
                ? new ProposeResult(ProposeOutcome.Replayed, earlier.ProposalId, earlier.ResponseJson)
                : new ProposeResult(ProposeOutcome.KeyReused);

        // 2. Read only the vendor id, lock that vendor, and only then load the invoice itself.
        var vendorId = await db.Invoices.Where(i => i.Id == request.InvoiceId)
            .Select(i => (Guid?)i.VendorId).SingleOrDefaultAsync(ct);
        if (vendorId is null) return new ProposeResult(ProposeOutcome.InvoiceNotFound);
        await db.LockAsync($"vendor:{vendorId}", ct); // one decision at a time per vendor

        var invoice = await db.Invoices.SingleAsync(i => i.Id == request.InvoiceId, ct);
        var vendor = await db.Vendors.SingleAsync(v => v.Id == invoice.VendorId, ct);

        // 3. Build the proposal. The amount and the bank account are ours, never the requester's.
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var proposal = new PaymentProposal(invoice.Id, vendor.Id, invoice.AmountDueOn(today), vendor.ApprovedBankAccount,
            today, requestedBy, request.Justification, createdAt: now);
        db.PaymentProposals.Add(proposal);
        db.AuditLog.Add(AuditTrail.Proposed(proposal, idempotencyKey));

        // 4. The code decides.
        var decision = await policy.DecideAsync(proposal, ct);
        db.AuditLog.Add(AuditTrail.Decided(proposal, decision, now));

        // 5. Pay at once if, and only if, every rule said yes.
        var payment = proposal.Status == ProposalStatus.AutoApproved ? await PayAsync(proposal, ct) : null;

        // 6. Remember the answer for a retry, and store everything.
        var responseJson = JsonSerializer.Serialize(ProposalDecisionDto.From(proposal, decision, payment), JsonSerializerOptions.Web);
        db.IdempotencyRecords.Add(new IdempotencyRecord(requestedBy, idempotencyKey, requestHash, proposal.Id, responseJson, now));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new ProposeResult(ProposeOutcome.Created, proposal.Id, responseJson);
    }

    /// <summary>A person approves a waiting proposal and it is paid. Returns null if there is no such proposal.</summary>
    public async Task<JournalEntry?> ApproveAsync(Guid proposalId, string person, string reason, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var proposal = await LockAndLoadAsync(proposalId, ct);
        if (proposal is null) return null;

        if (proposal.Status == ProposalStatus.NeedsHuman // Step 19: hours can lie between the proposal and this moment
            && WhyNotApprove(proposal, person, await policy.CheckAgainAsync(proposal, ct)) is { } refusal)
            throw new InvalidOperationException(refusal);

        proposal.ApproveByHuman(reason); // throws unless NeedsHuman
        db.AuditLog.Add(AuditTrail.HumanDecided(proposal, person, clock.GetUtcNow()));
        var payment = await PayAsync(proposal, ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return payment;
    }

    /// <summary>
    /// Step 19: null if this person may approve this waiting proposal, otherwise the reason. The page uses it to switch
    /// off its button. ApproveAsync uses it again under the lock, and only that one protects the money.
    /// </summary>
    public static string? WhyNotApprove(PaymentProposal proposal, string person, PolicyDecision rulesNow)
    {
        if (proposal.RequestedBy == person)
            return "You asked for this payment yourself, so somebody else has to approve it.";

        return rulesNow.Outcome == Decision.Reject
            ? $"The rules do not allow this payment any more: {rulesNow.Summary}. Reject it. If the invoice is still right, it can be proposed again."
            : null;
    }

    /// <summary>A person rejects a waiting proposal. Returns null if there is no such proposal.</summary>
    public async Task<PaymentProposal?> RejectAsync(Guid proposalId, string person, string reason, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var proposal = await LockAndLoadAsync(proposalId, ct);
        if (proposal is null) return null;

        proposal.Reject(reason); // throws if it is already decided
        db.AuditLog.Add(AuditTrail.HumanDecided(proposal, person, clock.GetUtcNow()));

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return proposal;
    }

    private async Task<JournalEntry> PayAsync(PaymentProposal proposal, CancellationToken ct)
    {
        var payment = await ledger.PayAsync(proposal, ct); // saves, inside our open transaction
        db.AuditLog.Add(AuditTrail.PaymentPosted(proposal, payment));
        return payment;
    }

    /// <summary>Locks the proposal's vendor first and loads the proposal second, so we never decide on stale data.</summary>
    private async Task<PaymentProposal?> LockAndLoadAsync(Guid proposalId, CancellationToken ct)
    {
        var vendorId = await db.PaymentProposals.Where(p => p.Id == proposalId)
            .Select(p => (Guid?)p.VendorId).SingleOrDefaultAsync(ct);
        if (vendorId is null) return null;

        await db.LockAsync($"vendor:{vendorId}", ct);
        return await db.PaymentProposals.SingleAsync(p => p.Id == proposalId, ct);
    }
}