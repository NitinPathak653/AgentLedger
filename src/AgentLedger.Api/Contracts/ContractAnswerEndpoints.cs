using System.ComponentModel.DataAnnotations;
using AgentLedger.AI.Contracts;
using AgentLedger.Api.Data;
using Microsoft.EntityFrameworkCore;
using AgentLedger.Api.Security;

namespace AgentLedger.Api.Contracts;

/// <summary>Step 11: questions about a contract, and the payment plan that follows from it.</summary>
public static class ContractAnswerEndpoints
{
    public static void MapContractAnswerEndpoints(this WebApplication app)
    {
        app.MapPost("/contracts/ask", AskAsync).WithTags("Contracts")
            .ForTools()
            .Produces<AnswerDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/invoices/{id:guid}/payment-plan", PlanAsync).WithTags("Invoices")
            .ForTools()
            .Produces<PaymentPlanDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>200 for "not found" too: "the contract does not say it" is an answer.</summary>
    private static async Task<IResult> AskAsync(AskRequest request, AgentLedgerDbContext db, ContractSearch search,
        ContractAssistant assistant, CancellationToken ct)
    {
        var vendorId = await db.Vendors.Where(v => v.Name == request.VendorName).Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct);
        if (vendorId is null)
            return Results.Problem($"There is no vendor named '{request.VendorName}'.", statusCode: StatusCodes.Status404NotFound);

        try
        {
            var hits = await search.FindAsync(vendorId.Value, request.Question, ct);
            if (hits.Count == 0) // not the same as "the contract does not say it"
                return Results.Problem($"We have no contract of {request.VendorName}.", statusCode: StatusCodes.Status404NotFound);

            var answer = await assistant.AnswerAsync(request.Question, hits.Select(h => h.ToSource()).ToList(), ct);
            return Results.Ok(AnswerDto.From(answer, hits));
        }
        catch (Exception ex) when (IsModelMissing(ex, ct))
        {
            return ModelMissing();
        }
    }

    private static async Task<IResult> PlanAsync(Guid id, PaymentPlanService service, CancellationToken ct)
    {
        try
        {
            return await service.PlanAsync(id, ct) is { } plan ? Results.Ok(PaymentPlanDto.From(plan)) : Results.NotFound();
        }
        catch (Exception ex) when (IsModelMissing(ex, ct))
        {
            return ModelMissing();
        }
    }

    private static bool IsModelMissing(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested;

    private static IResult ModelMissing() =>
        Results.Problem("The AI model is not available. Try again later.", statusCode: StatusCodes.Status503ServiceUnavailable);
}

/// <summary>Public on purpose: .NET checks the validation attributes only on public types.</summary>
public sealed record AskRequest
{
    [Required, StringLength(200)]
    public required string VendorName { get; init; }

    [Required, StringLength(500, MinimumLength = 5)]
    public required string Question { get; init; }
}

record SourceDto(string FileName, string Heading)
{
    public static SourceDto From(ContractSource source) => new(source.FileName, source.Heading);
}
record SearchedDto(string Heading, double Distance);
record AnswerDto(string Outcome, string? Answer, string? Quote, SourceDto? Source, string? Problem, List<SearchedDto> Searched)
{
    public static AnswerDto From(ContractAnswer answer, IReadOnlyList<ContractHit> hits) => new(
        answer.Outcome.ToString(), answer.Answer, answer.Quote, answer.Source is null ? null : SourceDto.From(answer.Source), answer.Problem,
        hits.Select(h => new SearchedDto(h.Heading, Math.Round(h.Distance, 3))).ToList());
}

record PaymentPlanDto(string InvoiceNumber, string Status, DateOnly? PayOn, DateOnly? DueDate, decimal? Amount, decimal? Saved,
    string Currency, string? Reason, string? PaymentQuote, string? DiscountQuote, List<SourceDto> Sources, IReadOnlyList<string> Problems)
{
    public static PaymentPlanDto From(InvoicePlan p) => new(
        p.Invoice.InvoiceNumber, p.Plan is null ? "NeedsHuman" : "Planned",
        p.Plan?.PayOn, p.Plan?.DueDate, p.Plan?.Amount.Amount, p.Plan?.Saved.Amount, p.Invoice.Total.Currency, p.Plan?.Reason,
        p.Plan is null ? null : p.Terms.Raw?.PaymentQuote,
        p.Terms.Terms?.Discount is null ? null : p.Terms.Raw?.DiscountQuote,
        p.Terms.UsedSources.Select(SourceDto.From).Distinct().ToList(), p.Terms.Problems);
}