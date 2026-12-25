using AgentLedger.Api.Data;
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
    }
}

record PurchaseOrderLineDto(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);
record GoodsReceiptDto(DateOnly ReceivedOn, Dictionary<string, decimal> QuantityReceivedByItem);
record PurchaseOrderDto(string PoNumber, Guid VendorId, DateOnly OrderDate, string Total,
List<PurchaseOrderLineDto> Lines, List<GoodsReceiptDto> GoodsReceipts);