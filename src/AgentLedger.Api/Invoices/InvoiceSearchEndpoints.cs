using System.Text.Json;
using AgentLedger.Api.Data;
using AgentLedger.Core.Audit;
using AgentLedger.Core.Invoices;
using AgentLedger.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Invoices;

/// <summary>Step 12: finding invoices, and reading one together with its last match. Both only read.</summary>
public static class InvoiceSearchEndpoints
{
    private const int MaxResults = 20;

    public static void MapInvoiceSearchEndpoints(this WebApplication app)
    {
        app.MapGet("/invoices", SearchAsync).WithTags("Invoices").Produces<InvoiceListDto>().ForTools();
        app.MapGet("/invoices/{id:guid}/details", DetailsAsync).WithTags("Invoices")
        .ForTools()   
        .Produces<InvoiceDetailsDto>()
        .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<InvoiceListDto> SearchAsync(string? vendor, string? invoiceNumber, InvoiceStatus? status,
        DateOnly? dateFrom, DateOnly? dateTo, AgentLedgerDbContext db, CancellationToken ct)
    {
        var query =
            from i in db.Invoices
            join v in db.Vendors on i.VendorId equals v.Id
            select new { Invoice = i, VendorName = v.Name };

        // Each filter is added only if the caller sent it. Nothing runs before CountAsync and ToListAsync.
        if (!string.IsNullOrWhiteSpace(vendor)) query = query.Where(x => x.VendorName.ToLower().Contains(vendor.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(invoiceNumber)) query = query.Where(x => x.Invoice.InvoiceNumber.ToLower().Contains(invoiceNumber.Trim().ToLower()));
        if (status is not null) query = query.Where(x => x.Invoice.Status == status);
        if (dateFrom is not null) query = query.Where(x => x.Invoice.InvoiceDate >= dateFrom);
        if (dateTo is not null) query = query.Where(x => x.Invoice.InvoiceDate <= dateTo);

        var total = await query.CountAsync(ct);
        var newest = await query
            .OrderByDescending(x => x.Invoice.InvoiceDate).ThenBy(x => x.Invoice.Id)
            .Take(MaxResults)
            .Select(x => new InvoiceListItemDto(x.Invoice.Id, x.Invoice.InvoiceNumber, x.VendorName, x.Invoice.InvoiceDate,
                x.Invoice.Total.Amount, x.Invoice.Total.Currency, x.Invoice.Status.ToString()))
            .ToListAsync(ct);
        return new InvoiceListDto(total, newest);
    }

    private static async Task<IResult> DetailsAsync(Guid id, AgentLedgerDbContext db, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct);
        if (invoice is null) return Results.Problem($"There is no invoice {id}.", statusCode: StatusCodes.Status404NotFound);

        var vendorName = await db.Vendors.Where(v => v.Id == invoice.VendorId).Select(v => v.Name).SingleAsync(ct);
        var lastMatch = await db.AuditLog // since Step 9, the audit log is where the result of a match is stored
            .Where(a => a.EntityId == id && (a.Action == AuditAction.InvoiceMatched || a.Action == AuditAction.InvoiceMismatched))
            .OrderByDescending(a => a.Id).FirstOrDefaultAsync(ct);

        return Results.Ok(new InvoiceDetailsDto(invoice.Id, invoice.InvoiceNumber, vendorName, invoice.PoNumber, invoice.InvoiceDate,
            invoice.Total.Amount, invoice.Total.Currency, invoice.Status.ToString(),
            invoice.Lines.Select(l => new InvoiceLineDto(l.ItemCode, l.Description, l.Quantity, l.UnitPrice.Amount)).ToList(),
            lastMatch is null ? null : LastMatchDto.From(lastMatch)));
    }
}

record InvoiceListItemDto(Guid Id, string InvoiceNumber, string VendorName, DateOnly InvoiceDate, decimal Total, string Currency, string Status);
record InvoiceListDto(int TotalFound, List<InvoiceListItemDto> Invoices);

record InvoiceDetailsDto(Guid Id, string InvoiceNumber, string VendorName, string PoNumber, DateOnly InvoiceDate,
    decimal Total, string Currency, string Status, List<InvoiceLineDto> Lines, LastMatchDto? LastMatch);
record LastMatchDto(DateTimeOffset At, bool IsMatch, List<string> Problems, List<string> AcceptedDifferences)
{
    public static LastMatchDto From(AuditEntry entry)
    {
        var details = JsonSerializer.Deserialize<StoredMatch>(entry.Details, JsonSerializerOptions.Web)!;
        return new LastMatchDto(entry.OccurredAt, entry.Action == AuditAction.InvoiceMatched,
            details.Findings.Select(f => f.Message).ToList(), details.AcceptedDifferences);
    }

    private sealed record StoredFinding(string Message);
    private sealed record StoredMatch(List<StoredFinding> Findings, List<string> AcceptedDifferences);
}