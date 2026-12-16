namespace AgentLedger.Core.Purchasing;

/// <summary>What actually arrived at the warehouse for a purchase order.</summary>
public class GoodsReceipt
{
    private readonly List<GoodsReceiptLine> _lines = [];

    public Guid Id { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public DateOnly ReceivedOn { get; private set; }
    public IReadOnlyList<GoodsReceiptLine> Lines => _lines;

    private GoodsReceipt() { } // for EF Core

    public GoodsReceipt(Guid purchaseOrderId, DateOnly receivedOn)
    {
        Id = Guid.CreateVersion7();
        PurchaseOrderId = purchaseOrderId;
        ReceivedOn = receivedOn;
    }

    public void AddLine(string itemCode, decimal quantityReceived)
    {
        if (string.IsNullOrWhiteSpace(itemCode))
            throw new ArgumentException("Item code is required.", nameof(itemCode));
        if (quantityReceived <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantityReceived), "Quantity must be positive.");

        _lines.Add(new GoodsReceiptLine(itemCode.Trim(), quantityReceived));
    }
}

public class GoodsReceiptLine
{
    public Guid Id { get; private set; }
    public string ItemCode { get; private set; } = null!;
    public decimal QuantityReceived { get; private set; }

    private GoodsReceiptLine() { } // for EF Core

    internal GoodsReceiptLine(string itemCode, decimal quantityReceived)
    {
        Id = Guid.CreateVersion7();
        ItemCode = itemCode;
        QuantityReceived = quantityReceived;
    }
}