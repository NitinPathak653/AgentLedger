using System.Security.Cryptography;
using System.Text.Json;
using AgentLedger.AI;
using AgentLedger.AI.Extraction;
using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Invoices;

public enum UploadOutcome { Stored, NeedsHuman, AlreadyExists }

public sealed record UploadResult(UploadOutcome Outcome, ExtractionResult Extraction, Invoice? Invoice = null);

/// <summary>PDF in, stored invoice out. If anything is doubtful, no invoice is stored and a person has to look.</summary>
public class InvoiceUploadService(AgentLedgerDbContext db, InvoiceExtractor extractor, AiSettings ai, TimeProvider clock)
{
    public const string ExtractorActor = "system:invoice-extractor";

    /// <exception cref="UnreadablePdfException">The file is not a PDF that we can read.</exception>
    public async Task<UploadResult> UploadAsync(byte[] pdf, string fileName, CancellationToken ct)
    {
        string text;
        try
        {
            text = PdfTextReader.Read(pdf);
        }
        catch (HiddenTextException ex) // Step 17: this may be an attack, so it must leave a trace
        {
            db.AuditLog.Add(new AuditEntry(clock.GetUtcNow(), ExtractorActor, AuditAction.ExtractionFailed, "InvoiceDocument", Guid.CreateVersion7(),
                ex.Message, JsonSerializer.Serialize(new { fileName, sha256 = Convert.ToHexStringLower(SHA256.HashData(pdf)), ex.HiddenText }, JsonSerializerOptions.Web)));
            await db.SaveChangesAsync(ct);
            throw;
        }
        var vendors = await db.Vendors.AsNoTracking().ToListAsync(ct);
        var extraction = await extractor.ExtractAsync(text, vendors, ct); // slow: no transaction is open while we wait

        var details = JsonSerializer.Serialize(new
        {
            fileName,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(pdf)),
            model = ai.Model,
            extraction.Attempts,
            extraction.InputTokens,
            extraction.OutputTokens,
            extraction.RetryReasons,
            extraction.Problems,
            extraction.Raw,
        }, JsonSerializerOptions.Web);

        if (extraction.Invoice is not { } data)
        {
            // There is no invoice, so this event gets an id of its own.
            db.AuditLog.Add(new AuditEntry(clock.GetUtcNow(), ExtractorActor, AuditAction.ExtractionFailed,
                "InvoiceDocument", Guid.CreateVersion7(), Shorten(string.Join(" ", extraction.Problems)), details));
            await db.SaveChangesAsync(ct);
            return new UploadResult(UploadOutcome.NeedsHuman, extraction);
        }

        var invoice = ToInvoice(data);
        db.Invoices.Add(invoice);
        db.AuditLog.Add(new AuditEntry(clock.GetUtcNow(), ExtractorActor, AuditAction.InvoiceExtracted,
            nameof(Invoice), invoice.Id, $"Read from {Shorten(fileName)}; every check passed", details));
        try
        {
            await db.SaveChangesAsync(ct); // the invoice and its audit entry, or neither
        }
        catch (DbUpdateException ex) when (LedgerEndpoints.IsUniqueViolation(ex))
        {
            return new UploadResult(UploadOutcome.AlreadyExists, extraction);
        }
        return new UploadResult(UploadOutcome.Stored, extraction, invoice);
    }

    private static Invoice ToInvoice(InvoiceData data)
    {
        var invoice = new Invoice(data.VendorId, data.InvoiceNumber, data.PoNumber, data.InvoiceDate, new Money(data.Total, data.Currency));
        foreach (var line in data.Lines)
            invoice.AddLine(line.ItemCode, line.Description, line.Quantity, line.UnitPrice);
        return invoice;
    }

    private static string Shorten(string text) => text.Length <= 1_000 ? text : text[..1_000];
}