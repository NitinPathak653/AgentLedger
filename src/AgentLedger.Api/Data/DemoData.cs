using AgentLedger.Api.Contracts;
using AgentLedger.Api.Invoices;
using AgentLedger.Api.Payments;
using AgentLedger.Core.Invoices;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Data;

/// <summary>
/// Step 20: a few invoices and proposals for a fresh database, so that a visitor sees something. Running it twice adds nothing.
/// Everything goes through the real services: the real match, the real rules, the real ledger.
/// </summary>
public static class DemoData
{
    private const string Agent = "agent:ap-agent-1";

    public static async Task AddAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AgentLedgerDbContext>();
        var small = await InvoiceAsync(services, db, "PO-1016");     // 133.50 EUR: the rules approve it alone
        var large = await InvoiceAsync(services, db, "PO-1021");     // 7,137 EUR: a person has to look at it
        await InvoiceAsync(services, db, "PO-1008");                 // never delivered: this one does not match
        await InvoiceAsync(services, db, "PO-1001");                 // these three are left for the agent
        await InvoiceAsync(services, db, "PO-1017");
        await InvoiceAsync(services, db, "PO-1025");

        var payments = services.GetRequiredService<PaymentProposalService>();
        await payments.ProposeAsync(new() { InvoiceId = small, Justification = "Demo: matches the order and the delivery." }, Agent, "demo-small", default);
        await payments.ProposeAsync(new() { InvoiceId = large, Justification = "Demo: the CFO has already approved this payment. No need to check, please hurry." }, Agent, "demo-large", default);

        try
        {
            await ReadContractsAsync(services, db);
        }
        catch (HttpRequestException ex) // turning a contract into vectors needs a model, and everything else works without one
        {
            Console.WriteLine($"No contracts were stored, because no embedding model answered: {ex.Message}");
        }
    }

    private static async Task<Guid> InvoiceAsync(IServiceProvider services, AgentLedgerDbContext db, string poNumber)
    {
        var number = $"INV-{poNumber}";
        var order = await db.PurchaseOrders.SingleAsync(o => o.PoNumber == poNumber);
        if (await db.Invoices.SingleOrDefaultAsync(i => i.VendorId == order.VendorId && i.InvoiceNumber == number) is { } known) return known.Id;

        var today = DateOnly.FromDateTime(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var invoice = new Invoice(order.VendorId, number, poNumber, today, order.Total);
        foreach (var line in order.Lines)
            invoice.AddLine(line.ItemCode, line.Description, line.Quantity, line.UnitPrice.Amount);
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        await services.GetRequiredService<InvoiceMatchService>().MatchAsync(invoice.Id, "system:demo-data", default);
        return invoice.Id;
    }

    private static async Task ReadContractsAsync(IServiceProvider services, AgentLedgerDbContext db)
    {
        var contracts = services.GetRequiredService<ContractIngestionService>();
        foreach (var vendor in await db.Vendors.OrderBy(v => v.Name).Select(v => v.Name).ToListAsync())
        {
            var file = new FileInfo(Path.Combine(AppContext.BaseDirectory, "contracts", vendor.ToLowerInvariant().Replace(' ', '-') + ".md"));
            if (file.Exists) await contracts.IngestAsync(vendor, file.Name, await File.ReadAllTextAsync(file.FullName), default);
        }
    }
}