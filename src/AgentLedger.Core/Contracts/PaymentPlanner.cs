using AgentLedger.Core.Common;

namespace AgentLedger.Core.Contracts;

/// <summary>"2% off if we pay within 10 days": new EarlyPaymentDiscount(2m, 10).</summary>
public sealed record EarlyPaymentDiscount(decimal Percent, int WithinDays);

/// <summary>What the contract says about paying. All days are counted from the invoice date.</summary>
public sealed record PaymentTerms(int DueInDays, EarlyPaymentDiscount? Discount);

/// <summary>Advice, not an order: when to pay, how much, and why.</summary>
public sealed record PaymentPlan(DateOnly PayOn, DateOnly DueDate, Money Amount, Money Saved, string Reason);

/// <summary>Turns payment terms into a date and an amount. Only calendar and percentages, no AI.</summary>
public static class PaymentPlanner
{
    public static PaymentPlan Plan(Money total, DateOnly invoiceDate, PaymentTerms terms, DateOnly today)
    {
        var dueDate = invoiceDate.AddDays(terms.DueInDays);

        if (terms.Discount is { } discount && invoiceDate.AddDays(discount.WithinDays) is var lastDay && today <= lastDay)
        {
            // Round down: we never take a cent more than the contract allows.
            var saved = new Money(Math.Round(total.Amount * discount.Percent / 100m, 2, MidpointRounding.ToZero), total.Currency);
            return new PaymentPlan(lastDay, dueDate, total - saved, saved,
                FormattableString.Invariant($"Pay by {lastDay:yyyy-MM-dd} and save {saved} ({discount.Percent:0.##}% within {discount.WithinDays} days)."));
        }

        var reason = today > dueDate
            ? FormattableString.Invariant($"This invoice was due on {dueDate:yyyy-MM-dd}. Pay today.")
            : FormattableString.Invariant($"{(terms.Discount is null ? "There is no discount" : "The discount period is over")}, so keep the money until {dueDate:yyyy-MM-dd}.");
        return new PaymentPlan(today > dueDate ? today : dueDate, dueDate, total, Money.Zero(total.Currency), reason);
    }
}