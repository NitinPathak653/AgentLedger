using AgentLedger.Api.Data;
using AgentLedger.Core.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Purchasing;

public static class PurchaseOrderEndpoints
{
    public static void MapPurchaseOrderEndpoints(this WebApplication app)
    {
        app.MapGet("/purchase-orders/{poNumber}", async (string poNumber, AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var po = await db.PurchaseOrders.SingleOrDefaultAsync(p => p.PoNumber == poNumber, ct);
            if (po is null) return Results.NotFound();

            var receipts = await db.GoodsReceipts.Where(gr => gr.PurchaseOrderId == po.Id).ToListAsync(ct);

            return Results.Ok(new PurchaseOrderDto(
                po.PoNumber,
                po.VendorId,
                po.OrderDate,
                po.Total.ToString(),
                po.Lines.Select(l => new PurchaseOrderLineDto(l.ItemCode, l.Description, l.Quantity, l.UnitPrice.Amount)).ToList(),
                receipts.Select(r => new GoodsReceiptDto(r.ReceivedOn, r.Lines.ToDictionary(l => l.ItemCode, l => l.QuantityReceived))).ToList()));
        }).WithTags("Purchase orders");

        if (!app.Environment.IsDevelopment()) return;

        // DEV ONLY. Everything that is still missing for this purchase order arrives today.
        app.MapPost("/dev/purchase-orders/{poNumber}/receive-rest", async (string poNumber, AgentLedgerDbContext db,
            TimeProvider clock, CancellationToken ct) =>
        {
            var po = await db.PurchaseOrders.SingleOrDefaultAsync(p => p.PoNumber == poNumber, ct);
            if (po is null) return Results.NotFound();

            var receivedLines = (await db.GoodsReceipts.Where(r => r.PurchaseOrderId == po.Id).ToListAsync(ct)).SelectMany(r => r.Lines).ToList();
            var delivery = new GoodsReceipt(po.Id, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
            foreach (var line in po.Lines)
            {
                var missing = line.Quantity - receivedLines.Where(l => l.ItemCode == line.ItemCode).Sum(l => l.QuantityReceived);
                if (missing > 0) delivery.AddLine(line.ItemCode, missing);
            }
            if (delivery.Lines.Count == 0) return Results.Conflict(new { error = $"Everything for {poNumber} has already arrived." });

            db.GoodsReceipts.Add(delivery);
            await db.SaveChangesAsync(ct);
            return Results.Ok(delivery.Lines.ToDictionary(l => l.ItemCode, l => l.QuantityReceived));
        });
    }
}

record PurchaseOrderLineDto(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);
record GoodsReceiptDto(DateOnly ReceivedOn, Dictionary<string, decimal> QuantityReceivedByItem);
record PurchaseOrderDto(string PoNumber, Guid VendorId, DateOnly OrderDate, string Total,
List<PurchaseOrderLineDto> Lines, List<GoodsReceiptDto> GoodsReceipts);