using System.Security.Claims;
using AgentLedger.Api.Ledger;
using AgentLedger.Api.Payments;

namespace AgentLedger.Api.Approvals;

/// <summary>
/// Step 19: the approval inbox. None of these endpoints has ForTools(), so only a person can use them,
/// and the name in the audit log is the name on the person's key.
/// </summary>
public static class ApprovalEndpoints
{
    public static void MapApprovalEndpoints(this WebApplication app)
    {
        // The web page asks this at sign-in: is this the key of a person, and of whom?
        app.MapGet("/me", (ClaimsPrincipal caller) => new MeDto(caller.Identity!.Name!)).WithTags("Approvals");

        var approvals = app.MapGroup("/approvals").WithTags("Approvals");

        approvals.MapGet("", (ReviewService reviews, CancellationToken ct) => reviews.InboxAsync(ct));
        approvals.MapGet("/history", (ReviewService reviews, CancellationToken ct) => reviews.HistoryAsync(ct));

        approvals.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal caller, ReviewService reviews, CancellationToken ct) =>
            await reviews.ReviewAsync(id, caller.Identity!.Name!, ct) is { } review ? Results.Ok(review) : Results.NotFound())
            .Produces<ReviewDto>();

        approvals.MapPost("/{id:guid}/approve", (Guid id, DecideRequest request, ClaimsPrincipal caller, PaymentProposalService service, CancellationToken ct) =>
            DecideAsync(async () => await service.ApproveAsync(id, caller.Identity!.Name!, request.Reason, ct) is { } payment
                ? Results.Ok(JournalEntryDto.From(payment))
                : Results.NotFound()));

        approvals.MapPost("/{id:guid}/reject", (Guid id, DecideRequest request, ClaimsPrincipal caller, PaymentProposalService service, CancellationToken ct) =>
            DecideAsync(async () => await service.RejectAsync(id, caller.Identity!.Name!, request.Reason, ct) is { } proposal
                ? Results.Ok(new { proposal.Id, Status = proposal.Status.ToString(), proposal.DecisionReason })
                : Results.NotFound()));
    }

    /// <summary>Turns "no" (already decided, not allowed any more, your own proposal) into a 409 with the reason.</summary>
    private static async Task<IResult> DecideAsync(Func<Task<IResult>> decide)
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
}

record MeDto(string Name);