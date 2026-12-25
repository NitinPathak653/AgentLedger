using AgentLedger.Api.Audit;
using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Core.Payments;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Payments;

public static class PaymentProposalEndpoints
{
    public static void MapPaymentProposalEndpoints(this WebApplication app)
    {
        var proposals = app.MapGroup("/payment-proposals").WithTags("Payment proposals");

        proposals.MapPost("", ProposeAsync)
            .Produces<ProposalDecisionDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // The newest 50, for example ?status=NeedsHuman for everything waiting for a person.
        proposals.MapGet("", async (ProposalStatus? status, AgentLedgerDbContext db, CancellationToken ct) =>
            await Dtos(db, db.PaymentProposals.Where(p => status == null || p.Status == status)
                    .OrderByDescending(p => p.CreatedAt).Take(50))
                .ToListAsync(ct));

        proposals.MapGet("/{id:guid}", async (Guid id, AgentLedgerDbContext db, CancellationToken ct) =>
            await Dtos(db, db.PaymentProposals.Where(p => p.Id == id)).SingleOrDefaultAsync(ct) is { } proposal
                ? Results.Ok(proposal)
                : Results.NotFound());

        // The whole story of one proposal, oldest first.
        proposals.MapGet("/{id:guid}/audit", async (Guid id, AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var entries = await db.AuditLog.Where(a => a.EntityId == id).OrderBy(a => a.Id).ToListAsync(ct);
            return entries.Count == 0 ? Results.NotFound() : Results.Ok(entries.Select(AuditEntryDto.From));
        });

        if (!app.Environment.IsDevelopment()) return;

        // DEV ONLY. A person decides a waiting proposal. These stay under /dev until we can prove
        // who is calling (Step 13) and have an approval inbox (Step 19).
        app.MapPost("/dev/proposals/{id:guid}/approve", (Guid id, PaymentProposalService service, CancellationToken ct) =>
            HumanDecisionAsync(async () =>
                await service.ApproveAsync(id, "human:dev", "Approved from the dev endpoint", ct) is { } payment
                    ? Results.Ok(JournalEntryDto.From(payment))
                    : Results.NotFound()));

        app.MapPost("/dev/proposals/{id:guid}/reject", (Guid id, PaymentProposalService service, CancellationToken ct) =>
            HumanDecisionAsync(async () =>
                await service.RejectAsync(id, "human:dev", "Rejected from the dev endpoint", ct) is { } proposal
                    ? Results.Ok(new { proposal.Id, Status = proposal.Status.ToString(), proposal.DecisionReason })
                    : Results.NotFound()));
    }

    private static async Task<IResult> ProposeAsync(
        ProposePaymentRequest request,
        [FromHeader(Name = RequestHeaders.RequestedBy)] string? requestedBy,
        [FromHeader(Name = RequestHeaders.IdempotencyKey)] string? idempotencyKey,
        PaymentProposalService service, HttpResponse response, CancellationToken ct)
    {
        idempotencyKey = idempotencyKey?.Trim('"'); // some clients send "key" in quotes
        if (RequestHeaders.Validate(requestedBy, idempotencyKey) is { } errors)
            return Results.ValidationProblem(errors);

        var result = await service.ProposeAsync(request, requestedBy!, idempotencyKey!, ct);

        switch (result.Outcome)
        {
            case ProposeOutcome.InvoiceNotFound:
                return Results.Problem($"There is no invoice {request.InvoiceId}.", statusCode: StatusCodes.Status404NotFound);
            case ProposeOutcome.KeyReused:
                return Results.Problem("This Idempotency-Key was already used for a different request. Use a new key for a new payment.",
                    statusCode: StatusCodes.Status422UnprocessableEntity);
            case ProposeOutcome.Replayed:
                response.Headers[RequestHeaders.IdempotencyReplayed] = "true";
                break;
        }

        response.Headers.Location = $"/payment-proposals/{result.ProposalId}";
        return Results.Text(result.ResponseJson, "application/json", statusCode: StatusCodes.Status201Created);
    }

    /// <summary>Turns "the state machine said no" (for example, already approved) into a 409.</summary>
    private static async Task<IResult> HumanDecisionAsync(Func<Task<IResult>> decide)
    {
        try
        {
            return await decide();
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static IQueryable<PaymentProposalDto> Dtos(AgentLedgerDbContext db, IQueryable<PaymentProposal> proposals) =>
        from p in proposals
        join i in db.Invoices on p.InvoiceId equals i.Id
        join v in db.Vendors on p.VendorId equals v.Id
        orderby p.CreatedAt descending
        select new PaymentProposalDto(p.Id, p.Status.ToString(), i.InvoiceNumber, v.Name, p.Amount.Amount, p.Amount.Currency,
            p.RequestedBy, p.Justification, p.DecisionReason, p.CreatedAt);
}