using System.ComponentModel.DataAnnotations;
using AgentLedger.Api.Audit;
using AgentLedger.Api.Payments;

namespace AgentLedger.Api.Approvals;

/// <summary>What a person sends with a decision. The name comes from the key, so there is no field for it.</summary>
public sealed record DecideRequest
{
    [Required, StringLength(1000, MinimumLength = 5)]
    public required string Reason { get; init; }
}

record InboxDto(int Total, List<InboxItemDto> Oldest);
record InboxItemDto(Guid ProposalId, string Vendor, string InvoiceNumber, decimal Amount, string Currency,
    string RequestedBy, string WhyItWaits, DateTimeOffset CreatedAt);

/// <summary>Everything for one decision. First the facts from our own tables, and at the end the texts of others.</summary>
record ReviewDto(Guid ProposalId, string Status, decimal Amount, string Currency, string RequestedBy, DateTimeOffset CreatedAt,
    string WhyItWaits,
    VendorFactsDto Vendor,
    InvoiceFactsDto Invoice,
    List<ReviewLineDto> Lines,
    List<RuleVerdictDto> RulesNow,   // empty if the proposal does not wait any more
    string? WhyNotApprove,           // null: this person may approve it now
    OtherTextsDto WrittenByOthers,
    List<AuditEntryDto> Story);

record VendorFactsDto(string Name, bool IsActive, string BankAccount, DateTimeOffset BankAccountChangedAt,
    int EarlierPayments, decimal? LargestEarlierPayment);
record InvoiceFactsDto(string Number, string PoNumber, DateOnly Date, decimal Total, decimal DueToday, DateOnly? DiscountUntil, string Status);

/// <summary>One item, seen from three sides. The description is the one of our own purchase order.</summary>
record ReviewLineDto(string ItemCode, string? OurDescription, decimal Ordered, decimal Received, decimal Invoiced,
    decimal? OrderedPrice, decimal? InvoicedPrice);

/// <summary>Nobody has checked these texts. The page must show them as claims, not as facts.</summary>
record OtherTextsDto(string Justification, List<string> VendorDescriptions);

record HumanDecisionDto(Guid ProposalId, DateTimeOffset At, string Person, string Decision, string Reason,
    string Vendor, string InvoiceNumber, decimal Amount, string Currency);