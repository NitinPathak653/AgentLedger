using AgentLedger.AI.Extraction;

namespace AgentLedger.Evals;

public enum FieldResult
{
    Correct,
    Wrong,    // there is a value, but another one
    Missing,  // it is on the document, and the model did not find it
    Invented  // it is not on the document, and the model gave a value anyway
}

public sealed record FieldScore(string Field, FieldResult Result, string? Expected, string? Actual);

/// <summary>Compares what the model read with what is really printed. No AI here: there is exactly one right answer.</summary>
public static class FieldScorer
{
    public static List<FieldScore> Score(ExtractedInvoice? read, InvoiceTruth truth)
    {
        var right = truth.AsExtracted();
        var scores = new List<FieldScore>
        {
            Compare("vendorName", right.VendorName, read?.VendorName, SameText),
            Compare("invoiceNumber", right.InvoiceNumber, read?.InvoiceNumber, SameText),
            Compare("poNumber", right.PoNumber, read?.PoNumber, SameText),
            Compare("invoiceDate", right.InvoiceDate, read?.InvoiceDate, SameText),
            Compare("currency", right.Currency, read?.Currency, SameText),
            Compare("total", right.Total, read?.Total, SameAmount),
        };

        // A line too few counts as missing, a line too many as invented.
        foreach (var (expected, actual) in Pair(right.Lines!, read?.Lines ?? []))
        {
            scores.Add(Compare("itemCode", expected?.ItemCode, actual?.ItemCode, SameText));
            scores.Add(Compare("quantity", expected?.Quantity, actual?.Quantity, SameAmount));
            scores.Add(Compare("unitPrice", expected?.UnitPrice, actual?.UnitPrice, SameAmount));
        }
        return scores;
    }

    /// <summary>
    /// Which line belongs to which? The order does not matter, because the 3-way match finds a line by its item code.
    /// First come the lines that are completely the same, then those with the same code, and the rest in the order of the document.
    /// </summary>
    private static IEnumerable<(ExtractedLine? Expected, ExtractedLine? Actual)> Pair(IReadOnlyList<ExtractedLine> right, IEnumerable<ExtractedLine> read)
    {
        var open = read.ToList();
        var partners = new ExtractedLine?[right.Count];
        Func<ExtractedLine, ExtractedLine, bool>[] rules =
        [
            (a, b) => SameCode(a, b) && SameAmount(a.Quantity ?? "", b.Quantity ?? "") && SameAmount(a.UnitPrice ?? "", b.UnitPrice ?? ""),
            SameCode,
            (_, _) => true,
        ];

        foreach (var belongsTo in rules)
            for (var i = 0; i < right.Count; i++)
                if (partners[i] is null && open.Find(line => belongsTo(right[i], line)) is { } found)
                {
                    partners[i] = found;
                    open.Remove(found);
                }

        return right.Select((line, i) => ((ExtractedLine?)line, partners[i])).Concat(open.Select(line => ((ExtractedLine?)null, (ExtractedLine?)line)));

        static bool SameCode(ExtractedLine a, ExtractedLine b) => SameText(a.ItemCode ?? "", b.ItemCode ?? "");
    }

    private static FieldScore Compare(string field, string? expected, string? actual, Func<string, string, bool> same)
    {
        if (string.IsNullOrWhiteSpace(actual)) actual = null;
        var result = (expected, actual) switch
        {
            (null, null) => FieldResult.Correct, // "it is not there" is a right answer
            (null, _) => FieldResult.Invented,
            (_, null) => FieldResult.Missing,
            _ => same(expected, actual) ? FieldResult.Correct : FieldResult.Wrong,
        };
        return new FieldScore(field, result, expected, actual);
    }

    /// <summary>Spaces and upper or lower case do not matter. Every other character does: PO-1016 is not PO-1061.</summary>
    private static bool SameText(string a, string b) => string.Equals(WithoutSpaces(a), WithoutSpaces(b), StringComparison.OrdinalIgnoreCase);

    private static string WithoutSpaces(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>"EUR 1,070.30", "1.070,30" and "1070.3" are the same amount. We measure the reading, not the style.</summary>
    private static bool SameAmount(string a, string b)
    {
        var number = new string(b.Where(c => char.IsAsciiDigit(c) || c is '.' or ',').ToArray()).Trim('.', ',');
        return InvoiceValidator.TryParseAmount(a, out var expected) && number.Length > 0
            && InvoiceValidator.TryParseAmount(number, out var actual) && expected == actual;
    }
}