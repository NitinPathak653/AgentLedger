using AgentLedger.Api.Data;
using AgentLedger.Core.Common;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Policy;

/// <summary>
/// Loads what the rules need, asks the engine, and applies the decision to the proposal.
/// It does not save: the caller saves the proposal (and, if approved, the payment) in one transaction.
/// </summary>
public class PaymentPolicyService(AgentLedgerDbContext db, PolicyEngine engine, TimeProvider clock)
{
    public async Task<PolicyDecision> DecideAsync(PaymentProposal proposal, CancellationToken ct)
    {
        using var span = PolicyTelemetry.Start();
        var context = await LoadContextAsync(proposal, ct);
        var decision = engine.Evaluate(proposal, context);
        decision.ApplyTo(proposal);
        PolicyTelemetry.End(span, proposal, decision);
        return decision;
    }

    /// <summary>
    /// Step 19: runs all rules on a waiting proposal once more, with the facts of this moment. It changes nothing.
    /// A person may overrule NeedsHuman, because that is what the person is for. Nobody may overrule Reject.
    /// </summary>
    public async Task<PolicyDecision> CheckAgainAsync(PaymentProposal proposal, CancellationToken ct) =>
        engine.Evaluate(proposal, await LoadContextAsync(proposal, ct));

    private async Task<PolicyContext> LoadContextAsync(PaymentProposal proposal, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var currency = proposal.Amount.Currency;

        var invoice = (await db.Invoices.FindAsync([proposal.InvoiceId], ct))!; // no question to the database if it is already loaded

        // The vendor comes from the invoice, not from the proposal: the allowlist rule compares the two.
        var vendor = (await db.Vendors.FindAsync([invoice.VendorId], ct))!;

        var policy = await db.AgentPolicies.SingleOrDefaultAsync(
            a => a.RequestedBy == proposal.RequestedBy && a.Currency == currency, ct);

        // Today = the current UTC day.
        var startOfDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var autoApprovedToday = await db.PaymentProposals
            .Where(p => p.RequestedBy == proposal.RequestedBy
                        && p.Amount.Currency == currency
                        && p.Status == ProposalStatus.AutoApproved
                        && p.CreatedAt >= startOfDay)
            .SumAsync(p => p.Amount.Amount, ct);

        var priorProposals = await db.PaymentProposals
            .Where(p => p.VendorId == invoice.VendorId && p.Id != proposal.Id)
            .Join(db.Invoices, p => p.InvoiceId, i => i.Id,
                (p, i) => new PriorProposal(p.Id, p.InvoiceId, i.InvoiceNumber, p.Status))
            .ToListAsync(ct);

        return new PolicyContext(invoice, vendor, policy, new Money(autoApprovedToday, currency), priorProposals, now);
    }
}
