namespace AgentLedger.McpServer;

public static class Text
{
    /// <summary>"1070.30 EUR": number and currency in one text, so that a model cannot separate them.</summary>
    public static string Money(decimal amount, string currency) => FormattableString.Invariant($"{amount:0.00} {currency}");

    public static string? Money(decimal? amount, string currency) => amount is null ? null : Money(amount.Value, currency);
}