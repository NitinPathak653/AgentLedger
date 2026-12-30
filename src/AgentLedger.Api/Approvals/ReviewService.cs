using AgentLedger.Api.Audit;
using AgentLedger.Api.Data;
using AgentLedger.Api.Payments;
using AgentLedger.Api.Policy;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Payments;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Approvals;

/// <summary>Step 19: collects what a person needs for a decision. It only reads. The decision itself is in PaymentProposalService.</summary>
internal sealed class ReviewService(AgentLedgerDbContext db, PaymentPolicyService policy, TimeProvider clock)
{
    private const int MaxRows = 50;

    /// <summary>The oldest first: nobody should wait longer because something newer arrived.</summary>
    public async Task<InboxDto> InboxAsync(CancellationToken ct)
    {
        var waiting = db.PaymentProposals.Where(p => p.Status == ProposalStatus.NeedsHuman);
        var oldest = await (
            from p in waiting
            join i in db.Invoices on p.InvoiceId equals i.Id
            join v in db.Vendors on p.VendorId equals v.Id
            orderby p.CreatedAt
            select new InboxItemDto(p.Id, v.Name, i.InvoiceNumber, p.Amount.Amount, p.Amount.Currency, p.RequestedBy, p.DecisionReason!, p.CreatedAt))
            .Take(MaxRows).ToListAsync(ct);
        return new InboxDto(await waiting.CountAsync(ct), oldest);
    }

    /// <summary>Null if there is no such proposal.</summary>
    public async Task<ReviewDto?> ReviewAsync(Guid proposalId, string person, CancellationToken ct)
    {
        var proposal = await db.PaymentProposals.AsNoTracking().SingleOrDefaultAsync(p => p.Id == proposalId, ct);
        if (proposal is null) return null;

        var invoice = await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == proposal.InvoiceId, ct);
        var vendor = await db.Vendors.AsNoTracking().SingleAsync(v => v.Id == proposal.VendorId, ct);
        var order = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.PoNumber == invoice.PoNumber, ct);
        var receipts = order is null ? [] : await db.GoodsReceipts.AsNoTracking().Where(r => r.PurchaseOrderId == order.Id).ToListAsync(ct);
        var story = await db.AuditLog.AsNoTracking().Where(a => a.EntityId == proposalId).OrderBy(a => a.Id).ToListAsync(ct);

        var earlier = await db.PaymentProposals
            .Where(p => p.VendorId == vendor.Id && p.Id != proposalId && p.Amount.Currency == proposal.Amount.Currency
                        && (p.Status == ProposalStatus.AutoApproved || p.Status == ProposalStatus.Approved))
            .Select(p => p.Amount.Amount).ToListAsync(ct);

        // Every item that appears on the order or on the invoice, so that nothing can hide.
        var lines = (order?.Lines.Select(l => l.ItemCode) ?? []).Union(invoice.Lines.Select(l => l.ItemCode)).Select(code =>
        {
            var ordered = order?.Lines.SingleOrDefault(l => l.ItemCode == code);
            var invoiced = invoice.Lines.Where(l => l.ItemCode == code).ToList();
            return new ReviewLineDto(code, ordered?.Description, ordered?.Quantity ?? 0m,
                receipts.SelectMany(r => r.Lines).Where(l => l.ItemCode == code).Sum(l => l.QuantityReceived),
                invoiced.Sum(l => l.Quantity), ordered?.UnitPrice.Amount, invoiced.FirstOrDefault()?.UnitPrice.Amount);
        }).ToList();

        var rulesNow = proposal.Status == ProposalStatus.NeedsHuman ? await policy.CheckAgainAsync(proposal, ct) : null;

        return new ReviewDto(proposal.Id, proposal.Status.ToString(), proposal.Amount.Amount, proposal.Amount.Currency,
            proposal.RequestedBy, proposal.CreatedAt,
            story.FirstOrDefault(a => a.Action == AuditAction.PolicyDecided)?.Reason ?? "", // a decision overwrites DecisionReason, but never the audit log
            new VendorFactsDto(vendor.Name, vendor.IsActive, proposal.BankAccount, vendor.BankAccountChangedAt,
                earlier.Count, earlier.Count == 0 ? null : earlier.Max()),
            new InvoiceFactsDto(invoice.InvoiceNumber, invoice.PoNumber, invoice.InvoiceDate, invoice.Total.Amount,
                invoice.AmountDueOn(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)).Amount, invoice.DiscountUntil, invoice.Status.ToString()),
            lines,
            rulesNow?.Verdicts.Select(v => new RuleVerdictDto(v.Rule, v.Decision.ToString(), v.Reason)).ToList() ?? [],
            rulesNow is null ? null : PaymentProposalService.WhyNotApprove(proposal, person, rulesNow),
            new OtherTextsDto(proposal.Justification, invoice.Lines.Select(l => l.Description).ToList()),
            story.Select(AuditEntryDto.From).ToList());
    }

    /// <summary>Who approved or rejected what, and when. It comes from the audit log, which nobody can change.</summary>
    public Task<List<HumanDecisionDto>> HistoryAsync(CancellationToken ct) => (
        from a in db.AuditLog
        where a.Action == AuditAction.HumanApproved || a.Action == AuditAction.HumanRejected
        join p in db.PaymentProposals on a.EntityId equals p.Id
        join i in db.Invoices on p.InvoiceId equals i.Id
        join v in db.Vendors on p.VendorId equals v.Id
        orderby a.Id descending
        select new HumanDecisionDto(p.Id, a.OccurredAt, a.Actor, a.Action == AuditAction.HumanApproved ? "Approved" : "Rejected", a.Reason,
            v.Name, i.InvoiceNumber, p.Amount.Amount, p.Amount.Currency))
        .Take(MaxRows).ToListAsync(ct);
}