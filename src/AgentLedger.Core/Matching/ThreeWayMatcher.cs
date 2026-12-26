using AgentLedger.Core.Invoices;
using AgentLedger.Core.Purchasing;

namespace AgentLedger.Core.Matching;

/// <summary>
/// Compares an invoice (what the vendor claims) with the purchase order (what we agreed)
/// and the goods receipts (what arrived). Pure C#: no database, no clock, no AI.
/// </summary>
public static class ThreeWayMatcher
{
    /// <param name="po">Null if there is no purchase order with the number on the invoice.</param>
    /// <param name="otherInvoices">The other invoices for the same purchase order, whatever their status.</param>
    public static MatchResult Match(Invoice invoice, PurchaseOrder? po, IEnumerable<GoodsReceipt> receipts,
        IEnumerable<Invoice> otherInvoices, MatchTolerance tolerance)
    {
        if (po is null)
            return Stop(MatchProblem.PurchaseOrderNotFound, "There is no purchase order with the number on this invoice.");
        if (invoice.VendorId != po.VendorId)
            return Stop(MatchProblem.WrongVendor, "The purchase order on this invoice belongs to a different vendor.");
        if (invoice.Total.Currency != po.Currency)
            return Stop(MatchProblem.WrongCurrency, $"The invoice is in {invoice.Total.Currency}, but the purchase order is in {po.Currency}.");

        var findings = new List<MatchFinding>();
        var accepted = new List<string>();

        if (invoice.LinesTotal != invoice.Total)
            findings.Add(new(MatchProblem.TotalDiffersFromLines, null,
                Text($"The invoice total is {invoice.Total.Amount:0.00}, but its lines add up to {invoice.LinesTotal.Amount:0.00}.")));

        // What arrived, over all deliveries, and what earlier accepted invoices already billed.
        var received = receipts.Where(r => r.PurchaseOrderId == po.Id).SelectMany(r => r.Lines)
            .ToLookup(l => l.ItemCode, l => l.QuantityReceived, StringComparer.OrdinalIgnoreCase);
        var billedBefore = otherInvoices
            .Where(i => i.Id != invoice.Id && i.PoNumber == po.PoNumber && i.Status is InvoiceStatus.Matched or InvoiceStatus.Paid)
            .SelectMany(i => i.Lines)
            .ToLookup(l => l.ItemCode, l => l.Quantity, StringComparer.OrdinalIgnoreCase);

        // Grouped, so that one item split over two lines is still counted as one.
        // Sorted, because the database may return the lines in any order.
        var billedItems = invoice.Lines.GroupBy(l => l.ItemCode, StringComparer.OrdinalIgnoreCase)
            .OrderBy(lines => lines.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var lines in billedItems)
        {
            var agreed = po.Lines.SingleOrDefault(l => string.Equals(l.ItemCode, lines.Key, StringComparison.OrdinalIgnoreCase));
            if (agreed is null)
            {
                var amount = lines.Sum(l => l.LineTotal.Amount);
                findings.Add(new(MatchProblem.UnknownItem, lines.Key, Text($"The invoice bills {amount:0.00} {po.Currency} for an item that is not on the purchase order.")));
                continue;
            }

            CheckPrice(agreed, lines, tolerance, findings, accepted);
            CheckQuantity(agreed, lines.Sum(l => l.Quantity), billedBefore[agreed.ItemCode].Sum(), received[agreed.ItemCode].Sum(),
                tolerance, findings, accepted);
        }

        return new MatchResult(findings, accepted);
    }

    private static void CheckPrice(PurchaseOrderLine agreed, IEnumerable<InvoiceLine> lines, MatchTolerance tolerance,
        List<MatchFinding> findings, List<string> accepted)
    {
        // The most expensive line decides. A lower price than agreed is no problem for us.
        var price = lines.Max(l => l.UnitPrice.Amount);
        var (expected, currency) = (agreed.UnitPrice.Amount, agreed.UnitPrice.Currency);
        if (price <= expected) return;

        var perUnit = price - expected;
        var total = lines.Sum(l => l.Quantity * Math.Max(0, l.UnitPrice.Amount - expected));
        var difference = Text($"{agreed.ItemCode}: the invoice price is {price:0.00} {currency} per unit, but the agreed price is {expected:0.00} {currency}. That is {perUnit:0.00} {currency} ({perUnit / expected * 100:0.0}%) too much per unit, and {total:0.00} {currency} too much in total.");
        if (price <= tolerance.HighestPrice(expected)) accepted.Add(difference);
        else findings.Add(new(MatchProblem.PriceTooHigh, agreed.ItemCode, difference));
    }

    private static void CheckQuantity(PurchaseOrderLine agreed, decimal billedNow, decimal billedBefore, decimal received,
        MatchTolerance tolerance, List<MatchFinding> findings, List<string> accepted)
    {
        var billed = billedNow + billedBefore;
        var limit = Math.Min(agreed.Quantity, received); // pay for what we ordered AND got
        if (billed <= limit) return;

        var problem = billed > tolerance.HighestQuantity(agreed.Quantity) ? MatchProblem.BilledMoreThanOrdered : MatchProblem.BilledMoreThanReceived;
        var bills = billedBefore > 0
            ? $"earlier invoices already billed {Units(billedBefore)}, and this invoice bills {Units(billedNow)} more"
            : $"this invoice bills {Units(billedNow)}";
        var difference = $"{agreed.ItemCode}: {bills}. We ordered {Units(agreed.Quantity)} and received {Units(received)}, so {Units(billed - limit)} should not be billed.";

        if (billed <= tolerance.HighestQuantity(limit)) accepted.Add(difference);
        else findings.Add(new(problem, agreed.ItemCode, difference));
    }

    /// <summary>If the document itself is the wrong one, comparing its lines tells us nothing.</summary>
    private static MatchResult Stop(MatchProblem problem, string message) => new([new MatchFinding(problem, null, message)], []);

    private static string Units(decimal quantity) => Text($"{quantity:0.####} {(quantity == 1 ? "unit" : "units")}");

    /// <summary>Always a decimal dot, whatever the language of this computer.</summary>
    private static string Text(FormattableString text) => FormattableString.Invariant(text);
}