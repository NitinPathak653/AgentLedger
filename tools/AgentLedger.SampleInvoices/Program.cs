using AgentLedger.SampleInvoices;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community; // free for learning and for small companies

var folder = Directory.CreateDirectory(args.FirstOrDefault() ?? "data/invoices");
foreach (var sample in Samples.All)
{
    new InvoicePdf(sample).GeneratePdf(Path.Combine(folder.FullName, sample.FileName));
    Console.WriteLine($"{sample.FileName,-24} {sample.Vendor,-26} {sample.Total,12:N2} {sample.Currency}");
}