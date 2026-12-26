using AgentLedger.AI.Extraction;
using AgentLedger.Core.Vendors;

namespace AgentLedger.AI.Tests.Extraction;

/// <summary>One correct invoice, as text and as the model should read it. Each test changes one thing.</summary>
internal static class SampleInvoice
{
    public static readonly DateOnly Today = new(2026, 12, 20);

    public static readonly Vendor[] Vendors =
        [new("Acme Office Supplies", "DE00", DateTimeOffset.UnixEpoch), new("Fastlane Couriers", "DE00", DateTimeOffset.UnixEpoch)];

    public const string Text = """
        Acme Office Supplies
        Invoice number: INV-2201
        Invoice date: 9 December 2026
        Your order: PO-1003
        PAPER-A4 A4 copy paper 18 24.50 441.00
        TONER-BK Black toner cartridge 7 89.90 629.30
        Total due: EUR 1,070.30
        """;

    public static readonly ExtractedInvoice Correct = new("Acme Office Supplies", "INV-2201", "PO-1003", "2026-12-09", "EUR", "1,070.30",
        [new("PAPER-A4", "A4 copy paper", "18", "24.50"), new("TONER-BK", "Black toner cartridge", "7", "89.90")]);
}