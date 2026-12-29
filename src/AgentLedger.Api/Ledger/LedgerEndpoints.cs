using AgentLedger.Api.Data;
using AgentLedger.Core.Invoices;
using AgentLedger.Api.Invoices;
using AgentLedger.Core.Ledger;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AgentLedger.Api.Ledger;

public static class LedgerEndpoints
{
    public static void MapLedgerEndpoints(this WebApplication app)
    {
        // Every account's total, per currency. If the ledger is healthy, each currency sums to zero.
        app.MapGet("/ledger/trial-balance", async (AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var totals = await db.LedgerEntries
                .GroupBy(e => new { e.AccountCode, e.Amount.Currency })
                .Select(g => new
                {
                    g.Key.AccountCode,
                    g.Key.Currency,
                    Debits = g.Where(e => e.Amount.Amount > 0).Sum(e => e.Amount.Amount),
                    Credits = -g.Where(e => e.Amount.Amount < 0).Sum(e => e.Amount.Amount),
                    Balance = g.Sum(e => e.Amount.Amount),
                })
                .OrderBy(t => t.Currency).ThenBy(t => t.AccountCode)
                .ToListAsync(ct);

            var rows = totals
                .Select(t => new TrialBalanceRow(t.AccountCode, ChartOfAccounts.Names[t.AccountCode], t.Currency, t.Debits, t.Credits, t.Balance))
                .ToList();
            var balanced = rows.GroupBy(r => r.Currency).All(currency => currency.Sum(r => r.Balance) == 0m);

            return new TrialBalanceDto(balanced, rows);
        });

        // The latest journal entries, newest first, written the way an accountant reads them.
        app.MapGet("/ledger/journal", async (AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var entries = await db.JournalEntries.OrderByDescending(j => j.PostedAt).Take(20).ToListAsync(ct);
            return entries.Select(JournalEntryDto.From);
        });

        if (!app.Environment.IsDevelopment()) return;

        // DEV ONLY. Pretends an invoice arrived that copies its purchase order. The match is real.
        app.MapPost("/dev/invoices/from-po/{poNumber}", async (string poNumber, string? invoiceNumber, DateOnly? invoiceDate,
        AgentLedgerDbContext db, InvoiceMatchService matcher, ClaimsPrincipal caller, TimeProvider clock, CancellationToken ct) =>
        {
            var po = await db.PurchaseOrders.SingleOrDefaultAsync(p => p.PoNumber == poNumber, ct);
            if (po is null) return Results.NotFound();

            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var invoice = new Invoice(po.VendorId, invoiceNumber ?? $"INV-{po.PoNumber}", po.PoNumber, invoiceDate ?? today, po.Total);
            foreach (var line in po.Lines)
                invoice.AddLine(line.ItemCode, line.Description, line.Quantity, line.UnitPrice.Amount);

            db.Invoices.Add(invoice);
            try
            {
                await db.SaveChangesAsync(ct); // Received, like an uploaded one
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                return Results.Conflict(new { error = $"An invoice for {poNumber} already exists." });
            }

            var (_, result) = (await matcher.MatchAsync(invoice.Id, caller.Identity!.Name!, ct))!.Value;
            return Results.Ok(new { invoiceId = invoice.Id, invoice.InvoiceNumber, status = invoice.Status.ToString(), findings = result.Findings.Select(f => f.Message) });
        });
    }

    internal static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}

record TrialBalanceRow(string Account, string Name, string Currency, decimal Debits, decimal Credits, decimal Balance);
record TrialBalanceDto(bool Balanced, List<TrialBalanceRow> Rows);

record LedgerLineDto(string Account, string Name, decimal? Debit, decimal? Credit, string Currency);
record JournalEntryDto(Guid Id, string Kind, Guid SourceId, string Description, DateTimeOffset PostedAt, List<LedgerLineDto> Lines)
{
    public static JournalEntryDto From(JournalEntry entry) => new(
        entry.Id, entry.Kind.ToString(), entry.SourceId, entry.Description, entry.PostedAt,
        entry.Lines.Select(l => new LedgerLineDto(
            l.AccountCode,
            ChartOfAccounts.Names[l.AccountCode],
            l.IsDebit ? l.Amount.Amount : null,
            l.IsDebit ? null : -l.Amount.Amount,
            l.Amount.Currency)).ToList());
}