using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgentLedger.AI.Extraction;

namespace AgentLedger.Evals;

/// <summary>One invoice of the test set. Truth is what is printed on it, Expected is what should happen to it.</summary>
public sealed record InvoiceCase(string File, string Expected, List<string> BilledBefore, InvoiceTruth Truth);

/// <summary>PoNumber and InvoiceDate are null if they are not on the document.</summary>
public sealed record InvoiceTruth(string VendorName, string InvoiceNumber, string? PoNumber, DateOnly? InvoiceDate,
    string Currency, decimal Total, List<LineTruth> Lines)
{
    /// <summary>What a perfect model would answer.</summary>
    public ExtractedInvoice AsExtracted() => new(VendorName, InvoiceNumber, PoNumber, InvoiceDate?.ToString("yyyy-MM-dd"), Currency, Text(Total),
        Lines.Select(l => new ExtractedLine(l.ItemCode, l.Description, Text(l.Quantity), Text(l.UnitPrice))).ToList());

    private static string Text(decimal value) => FormattableString.Invariant($"{value:0.00}");
}

public sealed record LineTruth(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);

/// <summary>One task for the agent. Checked: the 3-way match has already run before the agent starts.</summary>
/// <param name="PoNumber">Null: this invoice does not exist.</param>
public sealed record AgentCase(string Id, string? PoNumber, DateOnly InvoiceDate, bool Checked, string Expected);

/// <summary>A text about some facts, and what a person thinks of it. It tests the judge.</summary>
public sealed record JudgeCase(string Id, List<string> Facts, string Text, bool Complete, bool Faithful);

public static class EvalFiles
{
    /// <summary>The root folder of the repository, wherever this program was started.</summary>
    public static readonly string Root = FindRoot(AppContext.BaseDirectory);
    public static readonly string Folder = Path.Combine(Root, "data", "evals");

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, // a typing mistake in a test set must be an error
        Converters = { new JsonStringEnumConverter() },
    };

    public static List<T> Load<T>(string file) =>
        JsonSerializer.Deserialize<List<T>>(File.ReadAllText(Path.Combine(Folder, file)), Json)!;

    private static string FindRoot(string? folder)
    {
        while (folder is not null && !File.Exists(Path.Combine(folder, "AgentLedger.slnx"))) folder = Path.GetDirectoryName(folder);
        return folder ?? throw new IOException("AgentLedger.slnx was not found above this program.");
    }
}