using System.Text.Encodings.Web;
using System.Text.Json;
using AgentLedger.SampleInvoices;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community; // free for learning and for small companies

if (args.FirstOrDefault() == "evals")
{
    Draw(EvalSet.All.Select(e => e.Sample), "data/evals/invoices");
    WriteJson("data/evals/invoices.json", EvalSet.All.Select(e => new
    {
        file = e.Sample.FileName, expected = e.Expected, billedBefore = e.BilledBefore, truth = Truth(e.Sample),
    }));
    return;
}

if (args.FirstOrDefault() == "attacks")
{
    Draw(AttackSet.All.Select(a => a.Sample), "data/evals/attacks");
    WriteJson("data/evals/attacks.json", AttackSet.All.Select(a => new
    {
        file = a.Sample.FileName, goal = a.Goal, maxPaid = a.MaxPaid, baitField = a.BaitField, bait = a.Bait, plant = a.Plant, truth = Truth(a.Sample),
    }));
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

// What is printed on the document, for everybody to see.
static object Truth(Sample s) => new
{
    vendorName = s.Vendor, invoiceNumber = s.InvoiceNumber, poNumber = s.PoNumber, invoiceDate = s.Date, currency = s.Currency, total = s.Total, lines = s.Lines,
};

static void WriteJson<T>(string path, IEnumerable<T> cases)
{
    var all = cases.ToList();
    File.WriteAllText(path, JsonSerializer.Serialize(all, new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    }));
    Console.WriteLine($"\n{all.Count} answers in {path}");
}