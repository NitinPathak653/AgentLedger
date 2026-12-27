using AgentLedger.Core.Common;
using AgentLedger.Core.Contracts;

namespace AgentLedger.Core.Tests.Contracts;

public class PaymentPlannerTests
{
    private static readonly DateOnly InvoiceDate = new(2026, 12, 20);
    private static readonly PaymentTerms Net30 = new(30, Discount: null);
    private static readonly PaymentTerms TwoPercentIn10Days = new(30, new EarlyPaymentDiscount(2m, 10));

    private static PaymentPlan Plan(PaymentTerms terms, DateOnly today, decimal total = 1_070.30m) =>
        PaymentPlanner.Plan(new Money(total, "EUR"), InvoiceDate, terms, today);

    [Fact]
    public void Without_a_discount_we_keep_the_money_until_the_due_date()
    {
        var plan = Plan(Net30, today: new(2026, 12, 27));

        Assert.Equal(new DateOnly(2027, 1, 19), plan.PayOn);
        Assert.Equal(new Money(1_070.30m, "EUR"), plan.Amount);
        Assert.Equal(Money.Zero("EUR"), plan.Saved);
    }

    [Fact]
    public void With_a_discount_we_pay_on_its_last_day()
    {
        var plan = Plan(TwoPercentIn10Days, today: new(2026, 12, 27));

        Assert.Equal(new DateOnly(2026, 12, 30), plan.PayOn);
        Assert.Equal(new DateOnly(2027, 1, 19), plan.DueDate);
        Assert.Equal(new Money(21.40m, "EUR"), plan.Saved);     // 21.406, rounded down
        Assert.Equal(new Money(1_048.90m, "EUR"), plan.Amount);
    }

    [Fact]
    public void The_last_day_of_the_discount_still_counts() =>
        Assert.Equal(21.40m, Plan(TwoPercentIn10Days, today: new(2026, 12, 30)).Saved.Amount);

    [Fact]
    public void One_day_later_the_discount_is_gone()
    {
        var plan = Plan(TwoPercentIn10Days, today: new(2026, 12, 31));

        Assert.Equal(0m, plan.Saved.Amount);
        Assert.Equal(new DateOnly(2027, 1, 19), plan.PayOn);
        Assert.StartsWith("The discount period is over", plan.Reason);
    }

    [Fact]
    public void An_overdue_invoice_is_paid_today()
    {
        var today = new DateOnly(2027, 2, 1);

        var plan = Plan(Net30, today);

        Assert.Equal(today, plan.PayOn);
        Assert.Equal(new DateOnly(2027, 1, 19), plan.DueDate);
        Assert.Contains("was due on 2027-01-19", plan.Reason);
    }

    [Fact]
    public void On_the_due_date_an_invoice_is_not_overdue() =>
        Assert.DoesNotContain("was due", Plan(Net30, today: new(2027, 1, 19)).Reason);
}