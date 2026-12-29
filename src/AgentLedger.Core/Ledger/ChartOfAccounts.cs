namespace AgentLedger.Core.Ledger;

/// <summary>
/// The accounts our ledger knows about. Real companies have hundreds;
/// accounts payable needs only four.
/// </summary>
public static class ChartOfAccounts
{
    public const string Bank = "1000";            // asset: money we have
    public const string AccountsPayable = "2000"; // liability: money we owe vendors
    public const string DiscountsReceived = "4000"; // income: what we saved by paying early
    public const string Expenses = "5000";        // expense: what we spent it on

    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        [Bank] = "Bank",
        [AccountsPayable] = "Accounts payable",
        [DiscountsReceived] = "Discounts received",
        [Expenses] = "Expenses",
    };

    public static bool Exists(string accountCode) => Names.ContainsKey(accountCode);
}