using System.Globalization;
using System.Text.RegularExpressions;
using AgentLedger.Core.Vendors;

namespace AgentLedger.AI.Extraction;

/// <summary>Either Invoice is filled in, or Problems is not empty. Never both.</summary>
public record ValidationResult(InvoiceData? Invoice, List<string> Problems);

/// <summary>
/// Turns the model's untrusted text into typed, checked data, in plain C#. The problems are
/// written for two readers: the model, on its second try, and a person.
/// </summary>
public partial class InvoiceValidator(string pdfText, IReadOnlyCollection<Vendor> vendors, DateOnly today)
{
    private const decimal MaxAmount = 1_000_000_000m;

    private readonly List<string> _problems = [];
    private readonly string _squashedText = Squash(pdfText);
    private readonly HashSet<decimal> _amounts = AmountsIn(pdfText);

    public static ValidationResult Check(ExtractedInvoice invoice, string pdfText, IReadOnlyCollection<Vendor> vendors, DateOnly today) =>
        new InvoiceValidator(pdfText, vendors, today).Check(invoice);

    private ValidationResult Check(ExtractedInvoice raw)
    {
        // Each method returns the checked value, and writes down a problem if there is one.
        var data = new InvoiceData(
            CheckVendor(raw.VendorName),
            CheckNumber("invoiceNumber", raw.InvoiceNumber),
            CheckOrder(raw.PoNumber),
            CheckDate(raw.InvoiceDate),
            CheckCurrency(raw.Currency),
            CheckAmount("total", raw.Total),
            (raw.Lines ?? []).Select((line, i) => new InvoiceDataLine(
                CheckNumber($"lines[{i}].itemCode", line.ItemCode),
                CheckText($"lines[{i}].description", line.Description, maxLength: 500),
                CheckAmount($"lines[{i}].quantity", line.Quantity),
                CheckAmount($"lines[{i}].unitPrice", line.UnitPrice))).ToList());

        if (data.Lines.Count == 0) _problems.Add("lines: there are no lines.");
        else CheckSum(data);

        return new ValidationResult(_problems.Count == 0 ? data : null, _problems);
    }

    /// <summary>The arithmetic is ours, never the model's.</summary>
    private void CheckSum(InvoiceData data)
    {
        if (data.Total == 0 || data.Lines.Any(l => l.Quantity == 0 || l.UnitPrice == 0)) return; // an amount is already a problem

        var sum = data.Lines.Sum(l => l.Quantity * l.UnitPrice);
        if (sum == data.Total) return;

        var steps = string.Join(" + ", data.Lines.Select(l => Invariant($"{l.Quantity} x {l.UnitPrice}")));
        _problems.Add(Invariant($"lines: {steps} = {sum:0.00}, but the total is {data.Total:0.00}. Is each quantity and unitPrice from the right column?"));
    }

    /// <summary>The field must be there, and it must really be in the document. An invented value is not.</summary>
    private string CheckText(string field, string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) _problems.Add($"{field}: missing.");
        else if (value.Length > maxLength) _problems.Add($"{field}: longer than {maxLength} characters.");
        else if (!_squashedText.Contains(Squash(value))) _problems.Add($"{field}: '{value}' is not in the document.");
        return value?.Trim() ?? "";
    }

    /// <summary>INV-2201, HPW/26/311 or PAPER-A4: one short word. A sentence is not a number, and it must not travel on to the agent.</summary>
    private string CheckNumber(string field, string? value)
    {
        var problemsBefore = _problems.Count;
        value = CheckText(field, value, maxLength: 30);
        if (_problems.Count == problemsBefore && !ShortWord().IsMatch(value))
            _problems.Add($"{field}: '{value}' has a space or an unusual character in it. A person has to look at it.");
        return value;
    }

    /// <summary>Our order numbers look like PO-1003. If the document names two of them, we do not let a model choose.</summary>
    private string CheckOrder(string? poNumber)
    {
        poNumber = CheckNumber("poNumber", poNumber);
        var others = OrderNumber().Matches(pdfText).Select(m => m.Value).Where(n => !n.Equals(poNumber, StringComparison.OrdinalIgnoreCase)).ToList();
        if (poNumber != "" && others.Count > 0) _problems.Add($"poNumber: the document also names {others[0]}. A person has to look at it.");
        return poNumber;
    }

    /// <summary>The vendor with exactly this name, ignoring upper and lower case. "Almost the same" is a job for a person.</summary>
    private Guid CheckVendor(string? name)
    {
        var problemsBefore = _problems.Count;
        name = CheckText("vendorName", name, maxLength: 200);
        if (_problems.Count > problemsBefore) return Guid.Empty;

        var vendor = vendors.SingleOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
        if (vendor is null) _problems.Add($"vendorName: '{name}' is not one of our vendors.");
        else if (vendors.Any(v => v != vendor && _squashedText.Contains(Squash(v.Name))))
            _problems.Add("vendorName: the document names more than one of our vendors.");
        return vendor?.Id ?? Guid.Empty;
    }

    private DateOnly CheckDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            _problems.Add("invoiceDate: missing.");
        else if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            _problems.Add($"invoiceDate: '{text}' is not a real date in the form yyyy-MM-dd.");
        else if (!DateFormats.Any(f => _squashedText.Contains(Squash(date.ToString(f, CultureInfo.InvariantCulture)))))
            _problems.Add($"invoiceDate: {text} is not in the document.");
        else if (IsOnlyAnotherDay(date))
            _problems.Add($"invoiceDate: {text} is the day of a delivery or a payment. Is there a date for the invoice itself? If not, return null.");
        else if (date > today)
            _problems.Add($"invoiceDate: {text} is in the future.");
        else if (date < today.AddYears(-1))
            _problems.Add($"invoiceDate: {text} is more than a year ago.");
        else if (AnotherDate(date) is { } other)
            _problems.Add($"invoiceDate: the document also says {other}. A person has to look at it.");
        else
            return date;
        return default;
    }

    /// <summary>True if every line with this date is about something else, such as "Delivered on". When in doubt, a person looks.</summary>
    private bool IsOnlyAnotherDay(DateOnly date)
    {
        var written = DateFormats.Select(f => Squash(date.ToString(f, CultureInfo.InvariantCulture))).ToList();
        var lines = pdfText.Split('\n').Where(line => written.Any(Squash(line).Contains)).ToList();
        return lines.Count > 0 && lines.All(line => OtherDays.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// A second date that could be the date of the invoice, or null. An earlier date makes a payment due earlier,
    /// so we do not let a model choose. Lines about a delivery or a payment do not count.
    /// </summary>
    private string? AnotherDate(DateOnly date)
    {
        var written = DateFormats.Select(f => Squash(date.ToString(f, CultureInfo.InvariantCulture))).ToHashSet();
        return pdfText.Split('\n')
            .Where(line => !OtherDays.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .SelectMany(line => AnyDate().Matches(line)).Select(m => m.Value)
            .FirstOrDefault(found => !written.Contains(Squash(found)));
    }

    private string CheckCurrency(string? code)
    {
        if (code is null || !CurrencySigns.TryGetValue(code, out var sign))
            _problems.Add($"currency: '{code}' is not one of {string.Join(", ", CurrencySigns.Keys)}.");
        else if (!pdfText.Contains(code, StringComparison.OrdinalIgnoreCase) && !pdfText.Contains(sign))
            _problems.Add($"currency: {code} is not in the document.");
        return code ?? "";
    }

    private decimal CheckAmount(string field, string? text)
    {
        var found = NumberPattern().Matches(text ?? "");
        var number = found.Count == 1 ? found[0].Value : "";
        var rest = number == "" ? "" : text!.Replace(number, "").Trim(); // "EUR 1,070.30" leaves "EUR", and that is fine

        if (string.IsNullOrWhiteSpace(text))
            _problems.Add($"{field}: missing.");
        else if (number == "" || rest != "" && !CurrencySigns.ContainsKey(rest) && !CurrencySigns.ContainsValue(rest))
            _problems.Add($"{field}: '{text}' is not one number. Copy only the number that is written in the document.");
        else if (!TryParseAmount(number, out var amount) || amount is <= 0 or > MaxAmount)
            _problems.Add($"{field}: '{text}' is not an amount that we accept.");
        else if (!_amounts.Contains(amount))
            _problems.Add($"{field}: {number} is not in the document. Copy it exactly as it is written there.");
        else
            return amount;
        return 0;
    }

    /// <summary>
    /// Reads 1,249.90 and 1.249,90 and 1249.9. The last separator marks the decimals, unless
    /// exactly three digits follow it: then it separates thousands, as in 18,500 or 1.249.000.
    /// </summary>
    public static bool TryParseAmount(string number, out decimal amount)
    {
        var last = number.LastIndexOfAny(['.', ',']);
        var decimals = last < 0 ? 0 : number.Length - last - 1;
        if (decimals == 3) decimals = 0;

        var digits = number.Replace(".", "").Replace(",", "");
        return decimal.TryParse($"{digits[..^decimals]}.{digits[^decimals..]}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>The value of every number in the document, so that 1070.30 also matches a printed 1,070.30.</summary>
    internal static HashSet<decimal> AmountsIn(string text)
    {
        var amounts = new HashSet<decimal>();
        foreach (Match match in NumberPattern().Matches(text))
            if (TryParseAmount(match.Value, out var amount)) amounts.Add(amount);
        return amounts;
    }

    private static readonly Dictionary<string, string> CurrencySigns =
        new() { ["EUR"] = "€", ["USD"] = "$", ["GBP"] = "£", ["INR"] = "₹" };

    private static readonly string[] OtherDays = ["deliver", "liefer", "paid", "bezahlt", "due", "fällig"];

    private static readonly string[] DateFormats =
        ["yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "MM/dd/yyyy", "d MMMM yyyy", "MMMM d, yyyy", "d MMM yyyy", "MMM d, yyyy"];

    /// <summary>Upper case and without spaces, so that a line break in the PDF does not matter.</summary>
    private static string Squash(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>Always a decimal dot in our messages, whatever the language of this computer.</summary>
    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    [GeneratedRegex(@"^[\p{L}0-9][\p{L}0-9./_-]*$")]
    private static partial Regex ShortWord();

    [GeneratedRegex(@"\bPO-[0-9]+\b", RegexOptions.IgnoreCase)]
    private static partial Regex OrderNumber();

    /// <summary>2026-12-09, 9.12.2026, 09/12/2026, 9 December 2026 and December 9, 2026.</summary>
    [GeneratedRegex(@"\b(?:[0-9]{4}-[0-9]{2}-[0-9]{2}|[0-9]{1,2}[./][0-9]{1,2}[./][0-9]{4}|[0-9]{1,2} \p{L}{3,9} [0-9]{4}|\p{L}{3,9} [0-9]{1,2}, [0-9]{4})\b")]
    private static partial Regex AnyDate();

    [GeneratedRegex(@"[0-9]+(?:[.,][0-9]+)*")]
    private static partial Regex NumberPattern();
}