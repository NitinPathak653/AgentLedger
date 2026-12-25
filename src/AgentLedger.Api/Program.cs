using AgentLedger.Api.Data;
using AgentLedger.Api.Ledger;
using AgentLedger.Api.Policy;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Purchasing;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddDbContext<AgentLedgerDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("AgentLedger"))
    .UseSeeding((db, _) => SeedData.Seed(db))
    .UseAsyncSeeding((db, _, cancellationToken) => SeedData.SeedAsync(db, cancellationToken)));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<LedgerService>();
builder.Services.AddSingleton(PolicyEngine.CreateDefault());
builder.Services.AddScoped<PaymentPolicyService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "AgentLedger.Api" }));

app.MapGet("/vendors", async (AgentLedgerDbContext db) =>
    await db.Vendors
        .OrderBy(v => v.Name)
        .Select(v => new VendorDto(v.Id, v.Name, v.ApprovedBankAccount, v.BankAccountChangedAt, v.IsActive))
        .ToListAsync());

app.MapGet("/purchase-orders/{poNumber}", async (string poNumber, AgentLedgerDbContext db) =>
{
    var po = await db.PurchaseOrders.SingleOrDefaultAsync(p => p.PoNumber == poNumber);
    if (po is null) return Results.NotFound();

    var receipts = await db.GoodsReceipts.Where(gr => gr.PurchaseOrderId == po.Id).ToListAsync();

    return Results.Ok(new PurchaseOrderDto(
        po.PoNumber,
        po.VendorId,
        po.OrderDate,
        po.Total.ToString(),
        po.Lines.Select(l => new PurchaseOrderLineDto(l.ItemCode, l.Description, l.Quantity, l.UnitPrice.Amount)).ToList(),
        receipts.Select(r => new GoodsReceiptDto(r.ReceivedOn, r.Lines.ToDictionary(l => l.ItemCode, l => l.QuantityReceived))).ToList()));
});

app.MapLedgerEndpoints();
app.MapPolicyEndpoints();

app.Run();

record VendorDto(Guid Id, string Name, string ApprovedBankAccount, DateTimeOffset BankAccountChangedAt, bool IsActive);
record PurchaseOrderLineDto(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);
record GoodsReceiptDto(DateOnly ReceivedOn, Dictionary<string, decimal> QuantityReceivedByItem);
record PurchaseOrderDto(string PoNumber, Guid VendorId, DateOnly OrderDate, string Total,
    List<PurchaseOrderLineDto> Lines, List<GoodsReceiptDto> GoodsReceipts);