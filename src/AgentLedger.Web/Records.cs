using System.Globalization;

namespace AgentLedger.Web;

// What we read from the API. The names must be the same as in src/AgentLedger.Api/Approvals/ReviewDtos.cs.

public sealed record Inbox(int Total, List<InboxItem> Oldest);
public sealed record InboxItem(Guid ProposalId, string Vendor, string InvoiceNumber, decimal Amount, string Currency,
    string RequestedBy, string WhyItWaits, DateTimeOffset CreatedAt);

public sealed record Review(Guid ProposalId, string Status, decimal Amount, string Currency, string RequestedBy, DateTimeOffset CreatedAt,
    string WhyItWaits, VendorFacts Vendor, InvoiceFacts Invoice, List<ReviewLine> Lines, List<RuleVerdict> RulesNow,
    string? WhyNotApprove, OtherTexts WrittenByOthers, List<StoryEntry> Story);
public sealed record VendorFacts(string Name, bool IsActive, string BankAccount, DateTimeOffset BankAccountChangedAt,
    int EarlierPayments, decimal? LargestEarlierPayment);
public sealed record InvoiceFacts(string Number, string PoNumber, DateOnly Date, decimal Total, decimal DueToday, DateOnly? DiscountUntil, string Status);
public sealed record ReviewLine(string ItemCode, string? OurDescription, decimal Ordered, decimal Received, decimal Invoiced,
    decimal? OrderedPrice, decimal? InvoicedPrice)
{
    public bool Agrees => Ordered == Received && Received == Invoiced && OrderedPrice == InvoicedPrice;
}
public sealed record RuleVerdict(string Rule, string Decision, string Reason);
public sealed record OtherTexts(string Justification, List<string> VendorDescriptions);
public sealed record StoryEntry(DateTimeOffset OccurredAt, string Actor, string Action, string Reason);

public sealed record HumanDecision(Guid ProposalId, DateTimeOffset At, string Person, string Decision, string Reason,
    string Vendor, string InvoiceNumber, decimal Amount, string Currency);
public sealed record AgentPolicy(string RequestedBy, string Currency, decimal HumanReviewThreshold,
    decimal MaxSinglePayment, decimal DailyBudget, bool IsEnabled);

/// <summary>The same way to write money and time on every page.</summary>
public static class Show
{
    public static string Money(decimal amount, string currency) => string.Create(CultureInfo.InvariantCulture, $"{amount:#,##0.00} {currency}");
    public static string Number(decimal number) => number.ToString("0.##", CultureInfo.InvariantCulture);
    public static string Time(DateTimeOffset time) => string.Create(CultureInfo.InvariantCulture, $"{time.UtcDateTime:yyyy-MM-dd HH:mm} UTC");
    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}