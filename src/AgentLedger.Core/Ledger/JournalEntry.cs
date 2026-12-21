using AgentLedger.Core.Common;

namespace AgentLedger.Core.Ledger;

public enum JournalEntryKind
{
    InvoiceRecorded, // we accepted an invoice: we now owe the vendor
    Payment,         // we paid the vendor: we owe less, the bank has less
    Reversal         // cancels an earlier entry (the ledger is never edited)
}

/// <summary>One line of a journal entry, before it is posted. Positive = debit, negative = credit.</summary>
public sealed record JournalLine(string AccountCode, Money Amount)
{
    public static JournalLine Debit(string accountCode, Money amount) => new(accountCode, EnsurePositive(amount));
    public static JournalLine Credit(string accountCode, Money amount) => new(accountCode, EnsurePositive(amount) * -1m);

    private static Money EnsurePositive(Money amount) =>
        amount.IsPositive ? amount : throw new ArgumentOutOfRangeException(nameof(amount), "Debit and credit amounts must be positive.");
}

/// <summary>
/// One business event in the ledger, written as two or more lines that sum to zero.
/// Once created it never changes: mistakes are fixed with a reversal.
/// </summary>
public class JournalEntry
{
    private readonly List<LedgerEntry> _lines = [];

    public Guid Id { get; private set; }
    public JournalEntryKind Kind { get; private set; }
    public Guid SourceId { get; private set; }   // the invoice (or, for a reversal, the entry) this is about
    public string Description { get; private set; } = null!;
    public DateTimeOffset PostedAt { get; private set; }
    public IReadOnlyList<LedgerEntry> Lines => _lines;

    private JournalEntry() { } // for EF Core

    public JournalEntry(JournalEntryKind kind, Guid sourceId, string description, DateTimeOffset postedAt,
        IReadOnlyList<JournalLine> lines)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("A journal entry needs a description.", nameof(description));
        if (lines.Count < 2)
            throw new ArgumentException("A journal entry needs at least two lines.", nameof(lines));

        foreach (var line in lines)
        {
            if (!ChartOfAccounts.Exists(line.AccountCode))
                throw new ArgumentException($"Unknown account {line.AccountCode}.", nameof(lines));
            if (line.Amount.Amount == 0m)
                throw new ArgumentException("A ledger line cannot be zero.", nameof(lines));
        }

        var currency = lines[0].Amount.Currency;
        if (lines.Any(l => l.Amount.Currency != currency))
            throw new ArgumentException("All lines of a journal entry must be in the same currency.", nameof(lines));

        // The golden rule of double entry: debits and credits cancel out exactly.
        var sum = lines.Aggregate(Money.Zero(currency), (total, l) => total + l.Amount);
        if (sum.Amount != 0m)
            throw new InvalidOperationException($"Debits and credits must balance; this entry is off by {sum}.");

        Id = Guid.CreateVersion7();
        Kind = kind;
        SourceId = sourceId;
        Description = description.Trim();
        PostedAt = postedAt;
        _lines.AddRange(lines.Select(l => new LedgerEntry(l.AccountCode, l.Amount)));
    }

    public Money TotalDebits =>
        _lines.Where(l => l.IsDebit).Aggregate(Money.Zero(_lines[0].Amount.Currency), (sum, l) => sum + l.Amount);

    /// <summary>A new entry with every line flipped. Posting it cancels this one.</summary>
    public JournalEntry Reverse(string reason, DateTimeOffset postedAt) =>
        new(JournalEntryKind.Reversal, Id, $"Reversal of '{Description}': {reason}", postedAt,
            _lines.Select(l => new JournalLine(l.AccountCode, l.Amount * -1m)).ToList());
}

/// <summary>One stored line of the ledger: an amount on one account. Positive = debit, negative = credit.</summary>
public class LedgerEntry
{
    public Guid Id { get; private set; }
    public string AccountCode { get; private set; } = null!;
    public Money Amount { get; private set; } = null!;

    public bool IsDebit => Amount.Amount > 0m;

    private LedgerEntry() { } // for EF Core

    internal LedgerEntry(string accountCode, Money amount)
    {
        Id = Guid.CreateVersion7();
        AccountCode = accountCode;
        Amount = amount;
    }
}