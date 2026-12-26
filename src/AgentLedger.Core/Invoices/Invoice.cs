using AgentLedger.Core.Common;

namespace AgentLedger.Core.Invoices;

public enum InvoiceStatus
{
    Received,   // stored, not checked yet
    Matched,    // agrees with the purchase order and goods receipt
    Mismatched, // something differs; a human or the vendor must sort it out
    Paid
}

/// <summary>
/// What the vendor says we owe. It is a claim, not a fact: we store what the
/// document says, and the 3-way match (step 9) decides whether to believe it.
/// </summary>
public class Invoice
{
    private readonly List<InvoiceLine> _lines = [];

    public Guid Id { get; private set; }
    public Guid VendorId { get; private set; }
    public string InvoiceNumber { get; private set; } = null!;
    public string PoNumber { get; private set; } = null!;
    public DateOnly InvoiceDate { get; private set; }
    public Money Total { get; private set; } = null!;
    public InvoiceStatus Status { get; private set; }
    public IReadOnlyList<InvoiceLine> Lines => _lines;

    /// <summary>The sum of the lines. Compare it with Total: they should agree.</summary>
    public Money LinesTotal => _lines.Aggregate(Money.Zero(Total.Currency), (sum, l) => sum + l.LineTotal);

    private Invoice() { } // for EF Core

    public Invoice(Guid vendorId, string invoiceNumber, string poNumber, DateOnly invoiceDate, Money total)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException("Invoice number is required.", nameof(invoiceNumber));
        if (!total.IsPositive)
            throw new ArgumentOutOfRangeException(nameof(total), "Invoice total must be positive.");

        Id = Guid.CreateVersion7();
        VendorId = vendorId;
        InvoiceNumber = invoiceNumber.Trim();
        PoNumber = poNumber.Trim();
        InvoiceDate = invoiceDate;
        Total = total;
        Status = InvoiceStatus.Received;
    }

    public void AddLine(string itemCode, string description, decimal quantity, decimal unitPrice) =>
        _lines.Add(new InvoiceLine(itemCode, description, quantity, new Money(unitPrice, Total.Currency)));

    // A mismatched invoice may be matched again, for example after the missing goods have arrived.
    public void MarkMatched() => MoveTo(InvoiceStatus.Matched, InvoiceStatus.Received, InvoiceStatus.Mismatched);
    public void MarkMismatched() => MoveTo(InvoiceStatus.Mismatched, InvoiceStatus.Received, InvoiceStatus.Mismatched);
    public void MarkPaid() => MoveTo(InvoiceStatus.Paid, InvoiceStatus.Matched);

    private void MoveTo(InvoiceStatus next, params InvoiceStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status))
            throw new InvalidOperationException($"Invoice {InvoiceNumber} is {Status}; it must be {string.Join(" or ", allowedFrom)} to become {next}.");
        Status = next;
    }
}

public class InvoiceLine
{
    public Guid Id { get; private set; }
    public string ItemCode { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public decimal Quantity { get; private set; }
    public Money UnitPrice { get; private set; } = null!;

    public Money LineTotal => UnitPrice * Quantity;

    private InvoiceLine() { } // for EF Core

    internal InvoiceLine(string itemCode, string description, decimal quantity, Money unitPrice)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");

        Id = Guid.CreateVersion7();
        ItemCode = itemCode.Trim();
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}