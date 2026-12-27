using System.Text.RegularExpressions;
using AgentLedger.AI.Extraction;

namespace AgentLedger.AI.Contracts;

/// <summary>Compares what a model says with the text it was given. Pure C#, no AI.</summary>
public static partial class Grounding
{
    /// <summary>Shorter "quotes", such as "30 days", fit almost anywhere and prove nothing.</summary>
    public const int MinQuoteWords = 4;

    /// <summary>Is this quote really in the text, word for word? Only case, white space and the form of quotation marks may differ.</summary>
    public static bool IsQuoteFrom(string quote, string text) =>
        quote.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length >= MinQuoteWords
        && Normalize(text).Contains(Normalize(quote), StringComparison.Ordinal);

    /// <summary>The value of every number in a text, also if it is written as a word: "forty-five days" gives 45.</summary>
    public static HashSet<decimal> NumbersIn(string text) => InvoiceValidator.AmountsIn(WordsToDigits(text));

    /// <summary>Does the text say this number with this unit? 14 and " days" is in "within fourteen days", but 4 and " days" is not.</summary>
    public static bool Says(string text, decimal number, string unit) =>
        Regex.IsMatch(WordsToDigits(text), FormattableString.Invariant($@"(?<![0-9.,]){Regex.Escape(FormattableString.Invariant($"{number:0.##}"))}{Regex.Escape(unit)}"));

    private static string WordsToDigits(string text) => NumberWords().Replace(text, word =>
        (Math.Max(0, Array.IndexOf(Tens, word.Groups["tens"].Value.ToLowerInvariant())) * 10
         + Math.Max(0, Array.IndexOf(Small, word.Groups["small"].Value.ToLowerInvariant()))).ToString());

    private static string Normalize(string text) =>
        string.Join(' ', text.Replace('’', '\'').Replace('“', '"').Replace('”', '"')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static readonly string[] Small = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven",
        "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>"forty-five", "thirty" or "seven". A single "one" is not a number for us: "if one party cancels" counts nothing.</summary>
    [GeneratedRegex(@"\b(?:(?<tens>twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)(?:[- ](?<small>one|two|three|four|five|six|seven|eight|nine))?|(?<small>two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen))\b", RegexOptions.IgnoreCase)]
    private static partial Regex NumberWords();
}