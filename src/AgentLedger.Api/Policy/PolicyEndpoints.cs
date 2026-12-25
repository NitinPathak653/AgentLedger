using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Core.Common;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Policy;

public static class PolicyEndpoints
{
    public static void MapPolicyEndpoints(this WebApplication app)
    {
        // Read-only: who may propose payments, and with which limits.
        app.MapGet("/agent-policies", async (AgentLedgerDbContext db, CancellationToken ct) =>
            await db.AgentPolicies
                .OrderBy(a => a.RequestedBy).ThenBy(a => a.Currency)
                .Select(a => new AgentPolicyDto(a.RequestedBy, a.Currency, a.HumanReviewThreshold,
                    a.MaxSinglePayment, a.DailyBudget, a.IsEnabled))
                .ToListAsync(ct));

        if (!app.Environment.IsDevelopment()) return;

        // DEV ONLY. Pretends to be the agent: proposes paying an invoice, lets the policy engine
        // decide, and pays at once if the decision is AutoApprove. Step 6 replaces this with the
        // real POST /payment-proposals endpoint (idempotency key, audit log).
        app.MapPost("/dev/invoices/{invoiceId:guid}/propose", async (Guid invoiceId, DevProposeRequest? request,
            AgentLedgerDbContext db, PaymentPolicyService policy, LedgerService ledger, TimeProvider clock,
            CancellationToken ct) =>
        {
            request ??= new DevProposeRequest();

            var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
            if (invoice is null) return Results.NotFound();
            var vendor = await db.Vendors.SingleAsync(v => v.Id == invoice.VendorId, ct);

            var now = clock.GetUtcNow();
            var proposal = new PaymentProposal(
                invoice.Id,
                vendor.Id,
                request.Amount is { } amount ? new Money(amount, invoice.Total.Currency) : invoice.Total,
                request.BankAccount ?? vendor.ApprovedBankAccount, // an "attacker" may send another account
                DateOnly.FromDateTime(now.UtcDateTime),
                request.RequestedBy ?? "agent:ap-agent-1",
                request.Justification ?? "Proposed from the Step 5 dev endpoint",
                createdAt: now);

            var decision = await policy.DecideAsync(proposal, ct); // proposal is now AutoApproved, NeedsHuman or Rejected
            db.PaymentProposals.Add(proposal);                      // every proposal is kept, rejected ones too

            try
            {
                JournalEntry? payment = null;
                if (proposal.Status == ProposalStatus.AutoApproved)
                    payment = await ledger.PayAsync(proposal, ct); // saves proposal + invoice + payment together
                else
                    await db.SaveChangesAsync(ct);

                return Results.Ok(ProposalDecisionDto.From(proposal, decision, payment));
            }
            catch (DbUpdateException ex) when (LedgerEndpoints.IsUniqueViolation(ex))
            {
                return Results.Conflict(new { error = "The database refused a second payment for this invoice." });
            }
        });

        // DEV ONLY. A person approves a proposal that is waiting for them, and it is paid.
        // Step 19's approval inbox replaces this.
        app.MapPost("/dev/proposals/{proposalId:guid}/approve", async (Guid proposalId,
            AgentLedgerDbContext db, LedgerService ledger, CancellationToken ct) =>
        {
            var proposal = await db.PaymentProposals.SingleOrDefaultAsync(p => p.Id == proposalId, ct);
            if (proposal is null) return Results.NotFound();

            try
            {
                proposal.ApproveByHuman("Approved by human:dev from the Step 5 dev endpoint"); // throws unless NeedsHuman
                var payment = await ledger.PayAsync(proposal, ct);
                return Results.Ok(JournalEntryDto.From(payment));
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        });

        // DEV ONLY. A person rejects a proposal that is waiting for them.
        app.MapPost("/dev/proposals/{proposalId:guid}/reject", async (Guid proposalId,
            AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var proposal = await db.PaymentProposals.SingleOrDefaultAsync(p => p.Id == proposalId, ct);
            if (proposal is null) return Results.NotFound();

            try
            {
                proposal.Reject("Rejected by human:dev from the Step 5 dev endpoint");
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { proposal.Id, Status = proposal.Status.ToString(), proposal.DecisionReason });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        });
    }
}

record DevProposeRequest(decimal? Amount = null, string? BankAccount = null, string? RequestedBy = null, string? Justification = null);

record AgentPolicyDto(string RequestedBy, string Currency, decimal HumanReviewThreshold,
    decimal MaxSinglePayment, decimal DailyBudget, bool IsEnabled);

record RuleVerdictDto(string Rule, string Decision, string Reason);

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
