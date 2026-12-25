using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AgentLedger.Api.Payments;

/// <summary>
/// Everything a requester may say about a payment. There is deliberately no amount and
/// no bank account: those come from the invoice and from vendor master data.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProposePaymentRequest
{
    public required Guid InvoiceId { get; init; }

    [Required, StringLength(2000)]
    public required string Justification { get; init; }
}