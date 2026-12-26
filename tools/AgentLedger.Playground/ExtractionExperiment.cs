using System.Text.Encodings.Web;
using System.Text.Json;
using AgentLedger.AI.Extraction;
using AgentLedger.Core.Vendors;
using Microsoft.Extensions.AI;

namespace AgentLedger.Playground;

/// <summary>Step 8: read one PDF and show what the model made of it. No API and no database needed.</summary>
public class ExtractionExperiment(IChatClient chat)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // print é and € as they are
    };

    private static readonly Vendor[] Vendors = new[]
    {
        "Acme Office Supplies", "Brightline IT Hardware", "Cloudpeak Software", "Delta Facilities Services", "Evergreen Catering",
        "Fastlane Couriers", "Granite Furniture Co", "Harbor Print Works", "Northwind Logistics", "Old Mill Packaging",
    }.Select(name => new Vendor(name, "DE00", DateTimeOffset.UtcNow)).ToArray();

    public async Task RunAsync(string path)
    {
        var text = PdfTextReader.Read(File.ReadAllBytes(path));
        var result = await new InvoiceExtractor(chat, TimeProvider.System).ExtractAsync(text, Vendors);

        Console.WriteLine(JsonSerializer.Serialize(result.Raw, Json));
        foreach (var reason in result.RetryReasons) Console.WriteLine($"RETRY    {reason}");
        foreach (var problem in result.Problems) Console.WriteLine($"PROBLEM  {problem}");
        Console.WriteLine($"\n{(result.Invoice is null ? "NEEDS A PERSON" : "OK")} [attempts: {result.Attempts}, {result.InputTokens} tokens in, {result.OutputTokens} out]");
    }
}