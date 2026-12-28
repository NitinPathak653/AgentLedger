using AgentLedger.AI.Extraction;
using AgentLedger.Api.Data;
using AgentLedger.Core.Invoices;
using AgentLedger.AI.Matching;
using AgentLedger.Api.Audit;
using AgentLedger.Core.Matching;
using Microsoft.EntityFrameworkCore;
using AgentLedger.Api.Security;
using System.Security.Claims;
using AgentLedger.Api.Payments;
using Microsoft.AspNetCore.Mvc;

namespace AgentLedger.Api.Invoices;

public static class InvoiceEndpoints
{
    private const long MaxFileSize = 5 * 1024 * 1024; // 5 MB

    public static void MapInvoiceEndpoints(this WebApplication app)
    {
        var invoices = app.MapGroup("/invoices").WithTags("Invoices");

        invoices.MapPost("", UploadAsync)
            .DisableAntiforgery() // see the explanation below
            .Produces<InvoiceDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        invoices.MapGet("/{id:guid}", async (Guid id, AgentLedgerDbContext db, CancellationToken ct) =>
            await db.Invoices.SingleOrDefaultAsync(i => i.Id == id, ct) is { } invoice
                ? Results.Ok(InvoiceDto.From(invoice))
                : Results.NotFound()).ForTools();
        invoices.MapPost("/{id:guid}/match", MatchAsync)
            .ForTools()
            .Produces<InvoiceMatchDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // The whole story of one invoice, oldest first.
        invoices.MapGet("/{id:guid}/audit", async (Guid id, AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var entries = await db.AuditLog.Where(a => a.EntityId == id).OrderBy(a => a.Id).ToListAsync(ct);
            return entries.Count == 0 ? Results.NotFound() : Results.Ok(entries.Select(AuditEntryDto.From));
        });
    }

    /// <summary>200 for both answers: "it does not match" is a result of the check, not an error.</summary>
    private static async Task<IResult> MatchAsync(Guid id, ClaimsPrincipal caller,
    [FromHeader(Name = RequestHeaders.RequestedBy)] string? requestedBy, InvoiceMatchService service, CancellationToken ct)
    {
        var (requester, refusal) = Access.RequesterOf(caller, requestedBy);
        if (refusal is not null) return Results.Problem(refusal, statusCode: StatusCodes.Status403Forbidden);

        (Invoice Invoice, MatchResult Result)? match;
        try
        {
            match = await service.MatchAsync(id, requester ?? caller.Identity!.Name!, ct);
        }
        catch (InvalidOperationException ex) // the state machine said no: already matched, or paid
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        if (match is not var (invoice, result)) return Results.NotFound();

        var explanation = result.IsMatch ? null : await service.ExplainAsync(invoice, result, ct);
        return Results.Ok(InvoiceMatchDto.From(invoice, result, explanation));
    }

    private static async Task<IResult> UploadAsync(IFormFile file, InvoiceUploadService service, CancellationToken ct)
    {
        if (file.Length is 0 or > MaxFileSize)
            return Results.Problem("Send one PDF file of at most 5 MB.", statusCode: StatusCodes.Status400BadRequest);

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory, ct);

        UploadResult result;
        try
        {
            result = await service.UploadAsync(memory.ToArray(), file.FileName, ct);
        }
        catch (UnreadablePdfException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) // not running, or too slow
        {
            return Results.Problem("The AI model is not available. Nothing was stored; try again later.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return result.Outcome switch
        {
            UploadOutcome.Stored => Results.Created($"/invoices/{result.Invoice!.Id}", InvoiceDto.From(result.Invoice)),
            UploadOutcome.AlreadyExists => Results.Problem(
                $"We already have invoice {result.Extraction.Raw!.InvoiceNumber} from {result.Extraction.Raw.VendorName}.",
                statusCode: StatusCodes.Status409Conflict),
            _ => Results.Problem("The invoice was not stored. A person has to look at it.",
                statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?>
                {
                    ["problems"] = result.Extraction.Problems,
                    ["extracted"] = result.Extraction.Raw,
                    ["attempts"] = result.Extraction.Attempts,
                }),
        };
    }
}

record InvoiceLineDto(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);
record InvoiceDto(Guid Id, Guid VendorId, string InvoiceNumber, string PoNumber, DateOnly InvoiceDate,
    decimal Total, string Currency, string Status, List<InvoiceLineDto> Lines)
{
    public static InvoiceDto From(Invoice i) => new(i.Id, i.VendorId, i.InvoiceNumber, i.PoNumber, i.InvoiceDate,
        i.Total.Amount, i.Total.Currency, i.Status.ToString(),
        i.Lines.Select(l => new InvoiceLineDto(l.ItemCode, l.Description, l.Quantity, l.UnitPrice.Amount)).ToList());
}
record MatchFindingDto(string Problem, string? ItemCode, string Message);
record InvoiceMatchDto(Guid InvoiceId, string InvoiceNumber, string Status, List<MatchFindingDto> Findings,
    IReadOnlyList<string> AcceptedDifferences, string? Explanation, bool ExplanationWrittenByModel)
{
    public static InvoiceMatchDto From(Invoice invoice, MatchResult result, MismatchExplanation? explanation) => new(
        invoice.Id, invoice.InvoiceNumber, invoice.Status.ToString(),
        result.Findings.Select(f => new MatchFindingDto(f.Problem.ToString(), f.ItemCode, f.Message)).ToList(),
        result.AcceptedDifferences, explanation?.Text, explanation?.WrittenByModel ?? false);
}