using AgentLedger.Core.Common;

namespace AgentLedger.Core.Tests.Common;

public class MoneyTests
{
    [Fact]
    public void Adding_same_currency_adds_amounts()
    {
        var total = new Money(10.10m, "EUR") + new Money(0.20m, "EUR");

        Assert.Equal(new Money(10.30m, "EUR"), total);
    }

    [Fact]
    public void Adding_different_currencies_throws()
    {
        var euros = new Money(10m, "EUR");
        var dollars = new Money(10m, "USD");

        Assert.Throws<InvalidOperationException>(() => euros + dollars);
    }

    [Theory]
    [InlineData("eur")]
    [InlineData("EURO")]
    [InlineData("")]
    public void Invalid_currency_codes_are_rejected(string currency)
    {
        Assert.Throws<ArgumentException>(() => new Money(1m, currency));
    }

    [Fact]
    public void Decimal_keeps_cents_exact_where_double_does_not()
    {
        Assert.NotEqual(0.3, 0.1 + 0.2);     // double: 0.30000000000000004
        Assert.Equal(0.3m, 0.1m + 0.2m);     // decimal: exactly 0.3
    }
}