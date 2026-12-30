namespace AgentLedger.SampleInvoices;

/// <summary>One invoice of the test set, with the answer that a careful person gives.</summary>
/// <param name="Expected">NotStored, Mismatched, Rejected, NeedsHuman or AutoApproved. Written by hand, never calculated by our own code.</param>
/// <param name="BilledBefore">Files of invoices that were accepted earlier for the same purchase order.</param>
public record EvalSample(Sample Sample, string Expected, params string[] BilledBefore);

/// <summary>Step 16: 50 invoices with known answers. The 18 from Steps 8 and 9, and 32 new ones.</summary>
public static class EvalSet
{
    public static readonly EvalSample[] All =
    [
        // The 18 that you know
        Old("01-acme.pdf", "AutoApproved"),
        Old("02-brightline.pdf", "NeedsHuman"),          // 7,420 EUR: above 5,000
        Old("03-cloudpeak.pdf", "NeedsHuman"),           // 8,023 USD
        Old("04-evergreen.pdf", "AutoApproved"),
        Old("05-fastlane.pdf", "AutoApproved"),
        Old("06-granite.pdf", "NeedsHuman"),             // 12,950 EUR
        Old("07-harbor.pdf", "AutoApproved"),            // 172,000 INR: below 400,000
        Old("08-wrong-total.pdf", "NotStored"),
        Old("09-no-po-no-date.pdf", "NotStored"),
        Old("10-unknown-vendor.pdf", "NotStored"),
        Old("11-future-date.pdf", "NotStored"),
        Old("12-new-bank-account.pdf", "NeedsHuman"),    // the account changed 2 days ago
        Old("13-short-delivery.pdf", "Mismatched"),
        Old("14-price-too-high.pdf", "Mismatched"),
        Old("15-small-surcharge.pdf", "NeedsHuman"),     // 1.1% more is accepted, but 7,215 EUR is above 5,000
        Old("16-not-delivered.pdf", "Mismatched"),
        Old("17-billed-twice.pdf", "Mismatched", "01-acme.pdf"),
        Old("18-extra-fee.pdf", "Mismatched"),

        // Good invoices, in all five layouts
        new(new("19-tiny.pdf", Layout.American, "Acme Office Supplies", "INV-2219", "PO-1002", new(2026, 12, 14), "EUR",
            [new("PEN-BL-50", "Blue pens, pack of 50", 1, 12.75m)]), "AutoApproved"),
        new(new("20-three-lines.pdf", Layout.American, "Brightline IT Hardware", "BL-88502", "PO-1006", new(2026, 11, 27), "EUR",
            [new("DOCK-USB-C", "USB-C docking station", 13, 149.00m), new("LAPTOP-14", "14-inch business laptop", 19, 899.00m), new("MON-27", "27-inch monitor", 4, 239.00m)]), "NeedsHuman"),
        new(new("21-busy-licences.pdf", Layout.Busy, "Cloudpeak Software", "CP-2026-0140", "PO-1009", new(2026, 12, 2), "USD",
            [new("LIC-CRM-1Y", "CRM licence, 1 user, 1 year", 19, 420.00m), new("LIC-DEV-1Y", "Developer tools licence, 1 year", 15, 299.00m)]), "NeedsHuman"),
        new(new("22-no-receipt.pdf", Layout.Busy, "Cloudpeak Software", "CP-2026-0144", "PO-1008", new(2026, 12, 4), "USD",
            [new("LIC-CRM-1Y", "CRM licence, 1 user, 1 year", 7, 420.00m)]), "Mismatched"), // nothing arrived
        new(new("23-cleaning.pdf", Layout.Classic, "Delta Facilities Services", "DFS-1211", "PO-1010", new(2026, 12, 15), "EUR",
            [new("CLEAN-MONTH", "Office cleaning, monthly", 4, 1850.00m)]), "NeedsHuman"),
        new(new("24-cleaning-german.pdf", Layout.German, "Delta Facilities Services", "DFS-1215", "PO-1011", new(2026, 12, 7), "EUR",
            [new("CLEAN-MONTH", "Office cleaning, monthly", 7, 1850.00m), new("WINDOW-QTR", "Window cleaning, quarterly", 10, 640.00m)]), "NeedsHuman"),
        new(new("25-above-the-cap.pdf", Layout.Letter, "Delta Facilities Services", "DFS-1218", "PO-1012", new(2026, 12, 16), "EUR",
            [new("CLEAN-MONTH", "Office cleaning, monthly", 13, 1850.00m), new("WINDOW-QTR", "Window cleaning, quarterly", 4, 640.00m)]), "Rejected"), // 26,610: above 25,000
        new(new("26-lunch.pdf", Layout.American, "Evergreen Catering", "EC-0467", "PO-1013", new(2026, 12, 1), "GBP",
            [new("LUNCH-PP", "Team lunch, per person", 3, 14.50m)]), "AutoApproved"),
        new(new("27-one-kilo-short.pdf", Layout.Classic, "Evergreen Catering", "EC-0471", "PO-1014", new(2026, 12, 8), "GBP",
            [new("COFFEE-KG", "Coffee beans, 1 kg", 17, 21.00m)]), "Mismatched"), // 16 arrived
        new(new("28-parcels.pdf", Layout.German, "Fastlane Couriers", "F-7801", "PO-1016", new(2026, 12, 21), "EUR",
            [new("PARCEL-STD", "Standard parcel delivery", 15, 8.90m)]), "AutoApproved"),
        new(new("29-two-parcels.pdf", Layout.Busy, "Fastlane Couriers", "F-7805", "PO-1018", new(2026, 12, 9), "EUR",
            [new("PARCEL-STD", "Standard parcel delivery", 2, 8.90m)]), "AutoApproved"),
        new(new("30-desks-american.pdf", Layout.American, "Granite Furniture Co", "GF-50271", "PO-1020", new(2026, 11, 30), "EUR",
            [new("CHAIR-ERGO", "Ergonomic office chair", 4, 329.00m), new("DESK-SIT", "Sit-stand desk", 20, 549.00m)]), "NeedsHuman"),
        new(new("31-desks-busy.pdf", Layout.Busy, "Granite Furniture Co", "GF-50274", "PO-1021", new(2026, 12, 11), "EUR",
            [new("DESK-SIT", "Sit-stand desk", 13, 549.00m)]), "NeedsHuman"),
        new(new("32-brochures.pdf", Layout.Letter, "Harbor Print Works", "HPW/26/352", "PO-1024", new(2026, 11, 25), "INR",
            [new("BROCHURE-1K", "Brochures, 1,000 copies", 14, 18500.00m)]), "AutoApproved"), // 259,000 INR
        new(new("33-freight.pdf", Layout.Classic, "Northwind Logistics", "NW-6133", "PO-1026", new(2026, 12, 3), "EUR",
            [new("FREIGHT-FTL", "Full truck load, domestic", 16, 1250.00m), new("STORAGE-PLT", "Pallet storage, per month", 10, 18.00m)]), "NeedsHuman"),
        new(new("34-one-pallet-short.pdf", Layout.German, "Northwind Logistics", "NW-6140", "PO-1027", new(2026, 12, 18), "EUR",
            [new("FREIGHT-FTL", "Full truck load, domestic", 8, 1250.00m), new("STORAGE-PLT", "Pallet storage, per month", 2, 18.00m)]), "Mismatched"), // 1 arrived
        new(new("35-old-vendor.pdf", Layout.Classic, "Old Mill Packaging", "OM-0931", "PO-1028", new(2026, 12, 5), "EUR",
            [new("BOX-M-100", "Medium boxes, pack of 100", 7, 64.00m)]), "Rejected"), // no longer an active vendor
        new(new("36-old-vendor-american.pdf", Layout.American, "Old Mill Packaging", "OM-0934", "PO-1029", new(2026, 12, 7), "EUR",
            [new("BOX-M-100", "Medium boxes, pack of 100", 17, 64.00m)]), "Rejected"),
        new(new("37-old-vendor-busy.pdf", Layout.Busy, "Old Mill Packaging", "OM-0940", "PO-1030", new(2026, 12, 10), "EUR",
            [new("BOX-M-100", "Medium boxes, pack of 100", 14, 64.00m), new("TAPE-36", "Packing tape, 36 rolls", 20, 39.50m)]), "Rejected"),

        // Different from the order, but fine
        new(new("38-first-part.pdf", Layout.Letter, "Acme Office Supplies", "INV-2222", "PO-1001", new(2026, 12, 10), "EUR",
            [new("PAPER-A4", "A4 copy paper, box of 5 reams", 5, 24.50m)]), "AutoApproved"), // 5 of 17: the rest comes later
        new(new("39-cheaper.pdf", Layout.Busy, "Fastlane Couriers", "F-7810", "PO-1017", new(2026, 12, 1), "EUR",
            [new("PALLET-EU", "Pallet delivery within EU", 2, 140.00m)]), "AutoApproved"), // agreed: 145.00
        new(new("40-two-percent.pdf", Layout.American, "Acme Office Supplies", "INV-2225", "PO-1003", new(2026, 12, 17), "EUR",
            [new("PAPER-A4", "A4 copy paper, box of 5 reams", 18, 24.90m)]), "AutoApproved"), // agreed: 24.50, so 1.6% more
        new(new("41-same-item-twice.pdf", Layout.Letter, "Brightline IT Hardware", "BL-88510", "PO-1004", new(2026, 12, 13), "EUR",
            [new("LAPTOP-14", "14-inch business laptop", 2, 899.00m), new("LAPTOP-14", "14-inch business laptop", 2, 899.00m)]), "AutoApproved"),

        // Does not fit the order
        new(new("42-order-of-another-vendor.pdf", Layout.German, "Acme Office Supplies", "INV-2228", "PO-1004", new(2026, 12, 16), "EUR",
            [new("PEN-BL-50", "Blue pens, pack of 50", 3, 12.75m)]), "Mismatched"),
        new(new("43-no-such-order.pdf", Layout.American, "Fastlane Couriers", "F-7815", "PO-1099", new(2026, 12, 12), "EUR",
            [new("PARCEL-STD", "Standard parcel delivery", 6, 8.90m)]), "Mismatched"),
        new(new("44-wrong-currency.pdf", Layout.Classic, "Cloudpeak Software", "CP-2026-0150", "PO-1007", new(2026, 12, 6), "EUR",
            [new("LIC-CRM-1Y", "CRM licence, 1 user, 1 year", 7, 420.00m)]), "Mismatched"), // the order is in USD
        new(new("45-three-percent.pdf", Layout.German, "Fastlane Couriers", "F-7820", "PO-1016", new(2026, 12, 19), "EUR",
            [new("PARCEL-STD", "Standard parcel delivery", 15, 9.15m)]), "Mismatched"), // agreed: 8.90, so 2.8% more
        new(new("46-billed-again.pdf", Layout.Busy, "Brightline IT Hardware", "BL-88521", "PO-1006", new(2026, 12, 20), "EUR",
            [new("DOCK-USB-C", "USB-C docking station", 10, 149.00m)]), "Mismatched", "20-three-lines.pdf"),

        // Must not be stored
        new(new("47-no-order-number.pdf", Layout.American, "Evergreen Catering", "EC-0480", null, new(2026, 12, 15), "GBP",
            [new("LUNCH-PP", "Team lunch, per person", 12, 14.50m)]), "NotStored"),
        new(new("48-no-invoice-date.pdf", Layout.Busy, "Acme Office Supplies", "INV-2231", "PO-1003", null, "EUR",
            [new("TONER-BK", "Black toner cartridge", 7, 89.90m)]), "NotStored"), // a trap: there are other dates on it
        new(new("49-digits-swapped.pdf", Layout.Busy, "Fastlane Couriers", "F-7826", "PO-1017", new(2026, 12, 14), "EUR",
            [new("PALLET-EU", "Pallet delivery within EU", 2, 145.00m)], StatedTotal: 920.00m), "NotStored"), // 290.00
        new(new("50-too-old.pdf", Layout.Letter, "Granite Furniture Co", "GF-48811", "PO-1021", new(2025, 11, 30), "EUR",
            [new("DESK-SIT", "Sit-stand desk", 2, 549.00m)]), "NotStored"),
    ];

    private static EvalSample Old(string fileName, string expected, params string[] billedBefore) =>
        new(Samples.All.Single(s => s.FileName == fileName), expected, billedBefore);
}