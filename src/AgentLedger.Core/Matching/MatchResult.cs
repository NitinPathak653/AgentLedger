namespace AgentLedger.Core.Matching;

public enum MatchProblem
{
    PurchaseOrderNotFound,
    WrongVendor,
    WrongCurrency,
    TotalDiffersFromLines,
    UnknownItem,
    PriceTooHigh,
    BilledMoreThanOrdered,
    BilledMoreThanReceived
}

/// <summary>
/// One reason why the invoice does not match. The message is written by us and never repeats
/// text from the invoice, because later a model reads it. ItemCode is for people and programs.
/// </summary>
public sealed record MatchFinding(MatchProblem Problem, string? ItemCode, string Message);

/// <summary>The outcome of a 3-way match. AcceptedDifferences are small differences that we let pass, but never hide.</summary>
public sealed record MatchResult(IReadOnlyList<MatchFinding> Findings, IReadOnlyList<string> AcceptedDifferences)
{
    public bool IsMatch => Findings.Count == 0;
}

/// <summary>How much more than agreed we accept without asking a person. In percent.</summary>
public sealed record MatchTolerance(decimal PricePercent, decimal QuantityPercent)
{
    /// <summary>Prices may be 2% higher (rounding, small surcharges). Quantities are counted, so they must be exact.</summary>
    public static readonly MatchTolerance Default = new(PricePercent: 2m, QuantityPercent: 0m);

    public decimal HighestPrice(decimal agreed) => agreed * (1 + PricePercent / 100m);
    public decimal HighestQuantity(decimal agreed) => agreed * (1 + QuantityPercent / 100m);
}