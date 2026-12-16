using AgentLedger.Core.Common;

namespace AgentLedger.Core.Purchasing;

/// <summary>What we agreed to buy: which items, how many, at what price.</summary>
public class PurchaseOrder
{
    private readonly List<PurchaseOrderLine> _lines = [];

    public Guid Id { get; private set; }
    public string PoNumber { get; private set; } = null!;
    public Guid VendorId { get; private set; }
    public string Currency { get; private set; } = null!;
    public DateOnly OrderDate { get; private set; }
    public IReadOnlyList<PurchaseOrderLine> Lines => _lines;

    public Money Total => _lines.Aggregate(Money.Zero(Currency), (sum, line) => sum + line.LineTotal);

    private PurchaseOrder() { } // for EF Core

    public PurchaseOrder(string poNumber, Guid vendorId, string currency, DateOnly orderDate)
    {
        if (string.IsNullOrWhiteSpace(poNumber))
            throw new ArgumentException("PO number is required.", nameof(poNumber));

        Id = Guid.CreateVersion7();
        PoNumber = poNumber.Trim();
        VendorId = vendorId;
        Currency = Money.Zero(currency).Currency; // reuses Money's currency validation
        OrderDate = orderDate;
    }

    public void AddLine(string itemCode, string description, decimal quantity, decimal unitPrice)
    {
        if (_lines.Any(l => l.ItemCode == itemCode))
            throw new InvalidOperationException($"Item {itemCode} is already on this purchase order.");

        _lines.Add(new PurchaseOrderLine(itemCode, description, quantity, new Money(unitPrice, Currency)));
    }
}

public class PurchaseOrderLine
{
    public Guid Id { get; private set; }
    public string ItemCode { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public decimal Quantity { get; private set; }
    public Money UnitPrice { get; private set; } = null!;

    public Money LineTotal => UnitPrice * Quantity;

    private PurchaseOrderLine() { } // for EF Core

    internal PurchaseOrderLine(string itemCode, string description, decimal quantity, Money unitPrice)
    {
        if (string.IsNullOrWhiteSpace(itemCode))
            throw new ArgumentException("Item code is required.", nameof(itemCode));
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");
        if (!unitPrice.IsPositive)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Unit price must be positive.");

        Id = Guid.CreateVersion7();
        ItemCode = itemCode.Trim();
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}