namespace AgentLedger.AI.Extraction;

/// <summary>
/// What the model says it read. Untrusted. Every field is text, copied from the document, because
/// turning "1.249,90" into a number is a job for our code. Every field may be null: "it is not
/// there" must be a possible answer, or the model will invent one.
/// </summary>
public record ExtractedInvoice(
    string? VendorName,
    string? InvoiceNumber,
    string? PoNumber,
    string? InvoiceDate,
    string? Currency,
    string? Total,
    List<ExtractedLine>? Lines);

public record ExtractedLine(string? ItemCode, string? Description, string? Quantity, string? UnitPrice);

/// <summary>An invoice that passed every check: real types, nothing missing. Only InvoiceValidator creates one.</summary>
public record InvoiceData(
    Guid VendorId,
    string InvoiceNumber,
    string PoNumber,
    DateOnly InvoiceDate,
    string Currency,
    decimal Total,
    List<InvoiceDataLine> Lines);

public record InvoiceDataLine(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);