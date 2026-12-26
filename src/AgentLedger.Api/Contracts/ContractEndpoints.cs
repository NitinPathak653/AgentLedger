using System.Text;
using AgentLedger.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Contracts;

public static class ContractEndpoints
{
    private const long MaxFileSize = 200 * 1024; // 200 KB of plain text is about 100 pages

    /// <summary>Throws on bytes that are not UTF-8 text, instead of quietly replacing them.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static void MapContractEndpoints(this WebApplication app)
    {
        var contracts = app.MapGroup("/contracts").WithTags("Contracts");

        contracts.MapPost("", IngestAsync)
            .DisableAntiforgery() // as in Step 8: no cookies, so nothing to protect
            .Produces<IngestionDto>()
            .Produces<IngestionDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        contracts.MapGet("", async (AgentLedgerDbContext db, CancellationToken ct) => await (
            from d in db.ContractDocuments
            join v in db.Vendors on d.VendorId equals v.Id
            orderby v.Name, d.FileName
            select new ContractDto(d.Id, v.Name, d.FileName, db.ContractChunks.Count(c => c.DocumentId == d.Id), d.Recipe, d.IngestedAt))
            .ToListAsync(ct));

        // The text of every chunk, without its 768 numbers.
        contracts.MapGet("/{id:guid}/chunks", async (Guid id, AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var chunks = await db.ContractChunks.Where(c => c.DocumentId == id).OrderBy(c => c.Number)
                .Select(c => new ContractChunkDto(c.Number, c.Heading, c.Text)).ToListAsync(ct);
            return chunks.Count == 0 ? Results.NotFound() : Results.Ok(chunks);
        });

        if (!app.Environment.IsDevelopment()) return;

        // DEV ONLY. Ingests data/contracts/<vendor-name>.md for every vendor.
        app.MapPost("/dev/contracts/ingest-samples", async (AgentLedgerDbContext db, ContractIngestionService service, CancellationToken ct) =>
        {
            var folder = Path.Combine(app.Environment.ContentRootPath, "..", "..", "data", "contracts");
            var results = new List<IngestionDto>();
            foreach (var vendorName in await db.Vendors.OrderBy(v => v.Name).Select(v => v.Name).ToListAsync(ct))
            {
                var file = new FileInfo(Path.Combine(folder, vendorName.ToLowerInvariant().Replace(' ', '-') + ".md"));
                if (!file.Exists) continue;
                var result = await service.IngestAsync(vendorName, file.Name, await File.ReadAllTextAsync(file.FullName, ct), ct);
                results.Add(IngestionDto.From(result!));
            }
            return results.Count == 0 ? Results.NotFound() : Results.Ok(results);
        });
    }

    private static async Task<IResult> IngestAsync([FromForm] string vendorName, IFormFile file, ContractIngestionService service, CancellationToken ct)
    {
        if (file.Length is 0 or > MaxFileSize || file.FileName.Length > 200)
            return Results.Problem("Send one text file of at most 200 KB.", statusCode: StatusCodes.Status400BadRequest);

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory, ct);

        try
        {
            var text = StrictUtf8.GetString(memory.ToArray());
            if (text.Contains('\0')) throw new InvalidDataException("The file is not a text file.");

            var result = await service.IngestAsync(vendorName, file.FileName, text, ct);
            if (result is null)
                return Results.Problem($"There is no vendor named '{vendorName}'.", statusCode: StatusCodes.Status404NotFound);
            var dto = IngestionDto.From(result);
            return result.Outcome == IngestionOutcome.Created
                ? Results.Created($"/contracts/{dto.Id}/chunks", dto)
                : Results.Ok(dto);
        }
        catch (Exception ex) when (ex is DecoderFallbackException or InvalidDataException)
        {
            return Results.Problem("The file is empty or not a text file. Only Markdown and plain text (UTF-8) are supported.",
                statusCode: StatusCodes.Status400BadRequest);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return Results.Problem("The embedding model is not available. Nothing was changed; try again later.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}

record IngestionDto(Guid Id, string FileName, string Outcome, int Chunks)
{
    public static IngestionDto From(IngestionResult result) =>
        new(result.Document.Id, result.Document.FileName, result.Outcome.ToString(), result.Chunks);
}
record ContractDto(Guid Id, string Vendor, string FileName, int Chunks, string Recipe, DateTimeOffset IngestedAt);
record ContractChunkDto(int Number, string Heading, string Text);