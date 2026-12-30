using System.Text.Encodings.Web;
using System.Text.Json;
using AgentLedger.SampleInvoices;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community; // free for learning and for small companies

if (args.FirstOrDefault() == "evals")
{
    Draw(EvalSet.All.Select(e => e.Sample), "data/evals/invoices");
    WriteAnswers("data/evals/invoices.json");
    return;
}

Draw(Samples.All, args.FirstOrDefault() ?? "data/invoices");

static void Draw(IEnumerable<Sample> samples, string path)
{
    var folder = Directory.CreateDirectory(path);
    foreach (var sample in samples)
    {
        new InvoicePdf(sample).GeneratePdf(Path.Combine(folder.FullName, sample.FileName));
        Console.WriteLine($"{sample.FileName,-32} {sample.Vendor,-26} {sample.Total,12:N2} {sample.Currency}");
    }
}

// The answers: what is printed on each invoice, and what should happen to it.
static void WriteAnswers(string path)
{
    var cases = EvalSet.All.Select(e => new
    {
        file = e.Sample.FileName,
        expected = e.Expected,
        billedBefore = e.BilledBefore,
        truth = new
        {
            vendorName = e.Sample.Vendor,
            invoiceNumber = e.Sample.InvoiceNumber,
            poNumber = e.Sample.PoNumber,
            invoiceDate = e.Sample.Date,
            currency = e.Sample.Currency,
            total = e.Sample.Total,
            lines = e.Sample.Lines,
        },
    });
    File.WriteAllText(path, JsonSerializer.Serialize(cases, new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    }));
    Console.WriteLine($"\n{EvalSet.All.Length} answers in {path}");
}