using AgentLedger.Core.Common;
using AgentLedger.Core.Ledger;
using static AgentLedger.Core.Ledger.JournalLine;

namespace AgentLedger.Core.Tests.Ledger;

public class JournalEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private static Money Eur(decimal amount) => new(amount, "EUR");

    private static JournalEntry Entry(params JournalLine[] lines) =>
        new(JournalEntryKind.InvoiceRecorded, Guid.NewGuid(), "Test entry", Now, lines);

    [Fact]
    public void A_balanced_entry_is_accepted()
    {
        var entry = Entry(Debit(ChartOfAccounts.Expenses, Eur(500m)), Credit(ChartOfAccounts.AccountsPayable, Eur(500m)));

        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(Eur(500m), entry.TotalDebits);
    }

    [Fact]
    public void A_credit_is_stored_as_a_negative_amount()
    {
        var entry = Entry(Debit(ChartOfAccounts.Expenses, Eur(500m)), Credit(ChartOfAccounts.AccountsPayable, Eur(500m)));

        Assert.Equal(Eur(-500m), entry.Lines.Single(l => l.AccountCode == ChartOfAccounts.AccountsPayable).Amount);
    }

    [Fact]
    public void An_unbalanced_entry_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Entry(Debit(ChartOfAccounts.Expenses, Eur(500m)), Credit(ChartOfAccounts.AccountsPayable, Eur(499.99m))));
    }

    [Fact]
    public void A_single_line_entry_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Entry(Debit(ChartOfAccounts.Expenses, Eur(500m))));
    }

    [Fact]
    public void Mixed_currencies_are_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            Entry(Debit(ChartOfAccounts.Expenses, Eur(500m)), Credit(ChartOfAccounts.AccountsPayable, new Money(500m, "USD"))));
    }

    [Fact]
    public void An_unknown_account_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            Entry(Debit("9999", Eur(500m)), Credit(ChartOfAccounts.AccountsPayable, Eur(500m))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Debits_and_credits_must_be_positive(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Debit(ChartOfAccounts.Bank, Eur(amount)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Credit(ChartOfAccounts.Bank, Eur(amount)));
    }

    [Fact]
    public void A_reversal_cancels_the_original_entry()
    {
        var original = Entry(Debit(ChartOfAccounts.Expenses, Eur(500m)), Credit(ChartOfAccounts.AccountsPayable, Eur(500m)));

        var reversal = original.Reverse("Recorded twice by mistake", Now.AddHours(1));

        Assert.Equal(JournalEntryKind.Reversal, reversal.Kind);
        Assert.Equal(original.Id, reversal.SourceId);
        var allLines = original.Lines.Concat(reversal.Lines);
        Assert.All(allLines.GroupBy(l => l.AccountCode), account => Assert.Equal(0m, account.Sum(l => l.Amount.Amount)));
    }
}