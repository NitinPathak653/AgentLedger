namespace AgentLedger.Core.Vendors;

/// <summary>
/// A company we buy from. The approved bank account here is the only
/// account a payment may ever go to (an invoice can never change it).
/// </summary>
public class Vendor
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string ApprovedBankAccount { get; private set; } = null!;
    public DateTimeOffset BankAccountChangedAt { get; private set; }
    public bool IsActive { get; private set; }

    private Vendor() { } // for EF Core (step 3)

    public Vendor(string name, string approvedBankAccount, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Vendor name is required.", nameof(name));

        Id = Guid.CreateVersion7();
        Name = name.Trim();
        ApprovedBankAccount = NormaliseBankAccount(approvedBankAccount);
        BankAccountChangedAt = createdAt;
        IsActive = true;
    }

    /// <summary>Called only by a human updating master data, never from an invoice.</summary>
    public void ChangeBankAccount(string newBankAccount, DateTimeOffset changedAt)
    {
        ApprovedBankAccount = NormaliseBankAccount(newBankAccount);
        BankAccountChangedAt = changedAt;
    }

    public void Deactivate() => IsActive = false;

    private static string NormaliseBankAccount(string account)
    {
        if (string.IsNullOrWhiteSpace(account))
            throw new ArgumentException("Bank account is required.", nameof(account));

        // "de89 3704 0044" and "DE8937040044" are the same account.
        return account.Replace(" ", "").ToUpperInvariant();
    }
}