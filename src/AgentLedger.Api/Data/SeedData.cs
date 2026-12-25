using AgentLedger.Core.Policy;
using AgentLedger.Core.Purchasing;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Data;

/// <summary>
/// Fills an empty database with fake but realistic data: 10 vendors,
/// 30 purchase orders and their goods receipts, including a few awkward
/// cases on purpose so later steps have something to catch.
/// </summary>
public static class SeedData
{
    private record SeedVendor(string Name, string Currency, (string Code, string Description, decimal Price)[] Catalogue);

    private static readonly SeedVendor[] Vendors =
    [
        new("Acme Office Supplies", "EUR", [("PAPER-A4", "A4 copy paper, box of 5 reams", 24.50m), ("TONER-BK", "Black toner cartridge", 89.90m), ("PEN-BL-50", "Blue pens, pack of 50", 12.75m)]),
        new("Brightline IT Hardware", "EUR", [("LAPTOP-14", "14-inch business laptop", 899.00m), ("DOCK-USB-C", "USB-C docking station", 149.00m), ("MON-27", "27-inch monitor", 239.00m)]),
        new("Cloudpeak Software", "USD", [("LIC-CRM-1Y", "CRM licence, 1 user, 1 year", 420.00m), ("LIC-DEV-1Y", "Developer tools licence, 1 year", 299.00m)]),
        new("Delta Facilities Services", "EUR", [("CLEAN-MONTH", "Office cleaning, monthly", 1850.00m), ("WINDOW-QTR", "Window cleaning, quarterly", 640.00m)]),
        new("Evergreen Catering", "GBP", [("LUNCH-PP", "Team lunch, per person", 14.50m), ("COFFEE-KG", "Coffee beans, 1 kg", 21.00m)]),
        new("Fastlane Couriers", "EUR", [("PARCEL-STD", "Standard parcel delivery", 8.90m), ("PALLET-EU", "Pallet delivery within EU", 145.00m)]),
        new("Granite Furniture Co", "EUR", [("DESK-SIT", "Sit-stand desk", 549.00m), ("CHAIR-ERGO", "Ergonomic office chair", 329.00m)]),
        new("Harbor Print Works", "INR", [("BROCHURE-1K", "Brochures, 1,000 copies", 18500.00m), ("CARDS-500", "Business cards, 500", 2400.00m)]),
        new("Northwind Logistics", "EUR", [("FREIGHT-FTL", "Full truck load, domestic", 1250.00m), ("STORAGE-PLT", "Pallet storage, per month", 18.00m)]),
        new("Old Mill Packaging", "EUR", [("BOX-M-100", "Medium boxes, pack of 100", 64.00m), ("TAPE-36", "Packing tape, 36 rolls", 39.50m)]),
    ];

    public static void Seed(DbContext db)
    {
        // Each part checks its own table, so a database seeded in Step 3 still gets the Step 5 policies.
        if (!db.Set<Vendor>().Any()) AddEverything(db);
        if (!db.Set<AgentPolicy>().Any()) AddAgentPolicies(db);
        db.SaveChanges();
    }

    public static async Task SeedAsync(DbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Set<Vendor>().AnyAsync(cancellationToken)) AddEverything(db);
        if (!await db.Set<AgentPolicy>().AnyAsync(cancellationToken)) AddAgentPolicies(db);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The limits of our one AP agent, per currency. Roughly the same value in each
    /// currency: review above about 5,000 EUR, never above about 25,000 EUR.
    /// </summary>
    private static void AddAgentPolicies(DbContext db)
    {
        const string agent = "agent:ap-agent-1";
        db.AddRange(
            new AgentPolicy(agent, "EUR", humanReviewThreshold: 5_000m, maxSinglePayment: 25_000m, dailyBudget: 10_000m),
            new AgentPolicy(agent, "USD", humanReviewThreshold: 5_000m, maxSinglePayment: 25_000m, dailyBudget: 10_000m),
            new AgentPolicy(agent, "GBP", humanReviewThreshold: 4_000m, maxSinglePayment: 20_000m, dailyBudget: 8_000m),
            new AgentPolicy(agent, "INR", humanReviewThreshold: 400_000m, maxSinglePayment: 2_000_000m, dailyBudget: 800_000m));
    }


    private static void AddEverything(DbContext db)
    {
        var random = new Random(2026); // fixed seed: the same "random" data on every machine
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var poCounter = 1000;

        for (var v = 0; v < Vendors.Length; v++)
        {
            var seed = Vendors[v];
            var vendor = new Vendor(seed.Name, FakeIban(random), createdAt: now.AddYears(-2));

            if (seed.Name == "Northwind Logistics")
                vendor.ChangeBankAccount(FakeIban(random), changedAt: now.AddDays(-2)); // recent change: a red flag in step 5
            if (seed.Name == "Old Mill Packaging")
                vendor.Deactivate(); // no longer an approved supplier

            db.Add(vendor);

            for (var p = 0; p < 3; p++)
            {
                var poIndex = v * 3 + p; // 0..29
                var po = new PurchaseOrder($"PO-{++poCounter}", vendor.Id, seed.Currency, today.AddDays(-random.Next(15, 60)));

                foreach (var item in seed.Catalogue.OrderBy(_ => random.Next()).Take(random.Next(1, seed.Catalogue.Length + 1)))
                    po.AddLine(item.Code, item.Description, quantity: random.Next(1, 21), unitPrice: item.Price);

                db.Add(po);

                if (poIndex is 7 or 22) continue; // two POs not delivered yet: no goods receipt

                var receipt = new GoodsReceipt(po.Id, po.OrderDate.AddDays(random.Next(2, 10)));
                foreach (var line in po.Lines)
                {
                    var shortDelivery = poIndex is 4 or 13 or 26 && line == po.Lines[0];
                    var quantity = shortDelivery && line.Quantity > 1 ? line.Quantity - 1 : line.Quantity;
                    receipt.AddLine(line.ItemCode, quantity);
                }
                db.Add(receipt);
            }
        }
    }

    // Looks like an IBAN but is not a real account. Never seed real bank details.
    private static string FakeIban(Random random) =>
        "DE00" + string.Concat(Enumerable.Range(0, 18).Select(_ => random.Next(0, 10)));
}