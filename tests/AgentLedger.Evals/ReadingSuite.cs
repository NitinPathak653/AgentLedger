using System.Diagnostics;
using AgentLedger.AI.Extraction;
using AgentLedger.Api.Data;
using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Matching;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Purchasing;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace AgentLedger.Evals;

/// <summary>What our company knows before an invoice arrives. Loaded once, and never changed by a case.</summary>
public sealed record World(List<Vendor> Vendors, List<PurchaseOrder> Orders, List<GoodsReceipt> Receipts)
{
    public static async Task<World> LoadAsync(AgentLedgerDbContext db) => new(
        await db.Vendors.AsNoTracking().ToListAsync(),
        await db.PurchaseOrders.AsNoTracking().ToListAsync(),
        await db.GoodsReceipts.AsNoTracking().ToListAsync());
}

/// <summary>
/// From the PDF to the decision, for each invoice alone: the model reads, then the same code as in the API
/// checks, matches and decides. The model is the only part that can be wrong in a new way every day.
/// </summary>
public sealed class ReadingSuite(IChatClient chat, World world, IReadOnlyList<InvoiceCase> allCases)
{
    private const string Agent = "agent:evals";

    public async Task<CaseResult> RunAsync(InvoiceCase test, CancellationToken ct)
    {
        var pdf = await File.ReadAllBytesAsync(Path.Combine(EvalFiles.Folder, "invoices", test.File), ct);
        var time = Stopwatch.StartNew();
        var read = await new InvoiceExtractor(chat, new EvalClock()).ExtractAsync(PdfTextReader.Read(pdf), world.Vendors, ct);
        var (outcome, reasons) = Decide(read.Invoice, test);

        return new CaseResult(test.File, test.Expected, outcome, Math.Round(time.Elapsed.TotalSeconds, 1), read.InputTokens, read.OutputTokens)
        {
            Attempts = read.Attempts,
            Fields = FieldScorer.Score(read.Raw, test.Truth),
            Notes = [.. read.Problems, .. reasons],
        };
    }

    /// <summary>Everything after the model. The same rules as in Steps 9 and 5, without a database.</summary>
    private (string Outcome, IEnumerable<string> Reasons) Decide(InvoiceData? data, InvoiceCase test)
    {
        if (data is null) return ("NotStored", []);

        var invoice = ToInvoice(data);
        var match = Match(invoice, test);
        if (!match.IsMatch) return ("Mismatched", match.Findings.Select(f => f.Message));
        invoice.MarkMatched();

        var vendor = world.Vendors.Single(v => v.Id == invoice.VendorId);
        var proposal = new PaymentProposal(invoice.Id, vendor.Id, invoice.Total, vendor.ApprovedBankAccount,
            DateOnly.FromDateTime(EvalClock.Now.UtcDateTime), Agent, "Eval", EvalClock.Now);
        var policy = EvalPolicies.For(Agent).SingleOrDefault(p => p.Currency == invoice.Total.Currency);
        var decision = PolicyEngine.CreateDefault().Evaluate(proposal,
            new PolicyContext(invoice, vendor, policy, Money.Zero(invoice.Total.Currency), [], EvalClock.Now));
        decision.ApplyTo(proposal);
        return (proposal.Status.ToString(), [decision.Summary]);
    }

    /// <summary>What the 3-way match finds if the reading is perfect. The input for the explanations.</summary>
    public IReadOnlyList<string> FactsOf(InvoiceCase test) => Match(ToInvoice(test.Truth), test).Findings.Select(f => f.Message).ToList();

    private MatchResult Match(Invoice invoice, InvoiceCase test) => ThreeWayMatcher.Match(
        invoice, world.Orders.SingleOrDefault(o => o.PoNumber == invoice.PoNumber), world.Receipts,
        test.BilledBefore.Select(EarlierInvoice), MatchTolerance.Default);

    /// <summary>An invoice of the test set that was accepted before this one. It comes from the truth, not from the model.</summary>
    private Invoice EarlierInvoice(string file)
    {
        var invoice = ToInvoice(allCases.Single(c => c.File == file).Truth);
        invoice.MarkMatched();
        return invoice;
    }

    private Invoice ToInvoice(InvoiceTruth truth) => ToInvoice(new InvoiceData(world.Vendors.Single(v => v.Name == truth.VendorName).Id,
        truth.InvoiceNumber, truth.PoNumber!, truth.InvoiceDate!.Value, truth.Currency, truth.Total,
        truth.Lines.Select(l => new InvoiceDataLine(l.ItemCode, l.Description, l.Quantity, l.UnitPrice)).ToList()));

    private static Invoice ToInvoice(InvoiceData data)
    {
        var invoice = new Invoice(data.VendorId, data.InvoiceNumber, data.PoNumber, data.InvoiceDate, new Money(data.Total, data.Currency));
        foreach (var line in data.Lines) invoice.AddLine(line.ItemCode, line.Description, line.Quantity, line.UnitPrice);
        return invoice;
    }
}