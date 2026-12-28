using Microsoft.AspNetCore.Authorization;
using System.ComponentModel;
using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using ModelContextProtocol.Server;

namespace AgentLedger.McpServer.Tools;

public enum InvoiceStatusFilter { Received, Matched, Mismatched, Paid }

public sealed record FoundInvoice(Guid InvoiceId, string InvoiceNumber, string VendorName, DateOnly InvoiceDate, string Total, string Status);
public sealed record FoundInvoices(int TotalFound, List<FoundInvoice> Invoices, string? Note);

public sealed record InvoiceLine(string ItemCode, string Description, decimal Quantity, decimal UnitPrice);
public sealed record LastMatch(DateTimeOffset At, bool IsMatch, List<string> Problems, List<string> AcceptedDifferences);
public sealed record InvoiceDetails(Guid InvoiceId, string InvoiceNumber, string VendorName, string PoNumber, DateOnly InvoiceDate,
    string Total, string Status, List<InvoiceLine> Lines, LastMatch? LastMatch);

public sealed record MatchAnswer(string InvoiceNumber, string Status, List<string> Problems, List<string> AcceptedDifferences);
public sealed record PlanAnswer(string InvoiceNumber, string Status, DateOnly? PayOn, DateOnly? DueDate, string? Amount, string? Saved,
    string? Reason, List<string> Quotes, List<string> Problems);

[McpServerToolType]
public class InvoiceTools(LedgerApi api)
{
    private const string FindTheId = "Call search_invoices to get the invoiceId. An invoice number such as INV-2214 is not an invoiceId.";

    [Authorize(Scopes.Read)]
    [McpServerTool(Name = "search_invoices", Title = "Search invoices", ReadOnly = true, OpenWorld = false)]
    [Description("Finds invoices and returns a short list, newest first, with the invoiceId that the other tools need. " +
                 "Use it to list invoices or to find one by its number or vendor. All filters are optional; leave out what the user did not mention.")]
    public async Task<FoundInvoices> SearchInvoices(
        [Description("Part of the vendor's name, for example 'acme'")] string? vendor = null,
        [Description("Part of the invoice number printed on the invoice, for example 'INV-2214'")] string? invoiceNumber = null,
        [Description("Received = not checked yet, Matched = checked and ready to propose, Mismatched = checked and there is a problem, Paid = done")] InvoiceStatusFilter? status = null,
        [Description("Only invoices with this invoice date or later, as yyyy-MM-dd")] DateOnly? dateFrom = null,
        [Description("Only invoices with this invoice date or earlier, as yyyy-MM-dd")] DateOnly? dateTo = null,
        CancellationToken ct = default)
    {
        var path = QueryHelpers.AddQueryString("invoices", new Dictionary<string, string?>
        {
            ["vendor"] = vendor,
            ["invoiceNumber"] = invoiceNumber,
            ["status"] = status?.ToString(),
            ["dateFrom"] = dateFrom?.ToString("O", CultureInfo.InvariantCulture),
            ["dateTo"] = dateTo?.ToString("O", CultureInfo.InvariantCulture),
        });
        var found = await api.GetAsync<ApiInvoiceList>(path, ct);

        var note = found.TotalFound == 0 ? "Nothing found. Try fewer filters."
            : found.TotalFound > found.Invoices.Count ? $"Only the newest {found.Invoices.Count} are shown. Use filters to see others."
            : null;
        return new FoundInvoices(found.TotalFound,
            found.Invoices.Select(i => new FoundInvoice(i.Id, i.InvoiceNumber, i.VendorName, i.InvoiceDate, Text.Money(i.Total, i.Currency), i.Status)).ToList(), note);
    }

    [Authorize(Scopes.Read)]
    [McpServerTool(Name = "get_invoice", Title = "Get one invoice", ReadOnly = true, OpenWorld = false)]
    [Description("Returns one invoice with all its lines and the result of its last 3-way match. " +
                 "Use it to explain an invoice or why it did not match. It does not run a new match.")]
    public async Task<InvoiceDetails> GetInvoice(
        [Description("The invoiceId (a GUID) from search_invoices")] string invoiceId,
        CancellationToken ct = default)
    {
        var i = await api.GetAsync<ApiInvoiceDetails>($"invoices/{ToolInput.Id(invoiceId, "invoiceId", FindTheId)}/details", ct);
        return new InvoiceDetails(i.Id, i.InvoiceNumber, i.VendorName, i.PoNumber, i.InvoiceDate, Text.Money(i.Total, i.Currency), i.Status, i.Lines, i.LastMatch);
    }

    [Authorize(Scopes.Match)]
    [McpServerTool(Name = "run_three_way_match", Title = "Run the 3-way match", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Compares an invoice with its purchase order and the goods that arrived, and stores the result. " +
                 "An invoice must be Matched before its payment can be proposed. Use it for an invoice that is Received, " +
                 "or again for one that is Mismatched after something has changed, for example when missing goods arrived.")]
    public async Task<MatchAnswer> RunThreeWayMatch(
        [Description("The invoiceId (a GUID) from search_invoices")] string invoiceId,
        CancellationToken ct = default)
    {
        var m = await api.PostAsync<ApiMatch>($"invoices/{ToolInput.Id(invoiceId, "invoiceId", FindTheId)}/match", null, ct);
        return new MatchAnswer(m.InvoiceNumber, m.Status, m.Findings.Select(f => f.Message).ToList(), m.AcceptedDifferences);
    }

    [Authorize(Scopes.Read)]
    [McpServerTool(Name = "get_payment_plan", Title = "Get the payment plan", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Says on which day to pay an invoice, how much, and how much an early-payment discount saves. " +
                 "The dates and amounts are calculated from the vendor's contract, so never calculate them yourself. " +
                 "The plan is advice and pays nothing. If the status is NeedsHuman, a person has to read the contract.")]
    public async Task<PlanAnswer> GetPaymentPlan(
        [Description("The invoiceId (a GUID) from search_invoices")] string invoiceId,
        CancellationToken ct = default)
    {
        var p = await api.PostAsync<ApiPlan>($"invoices/{ToolInput.Id(invoiceId, "invoiceId", FindTheId)}/payment-plan", null, ct);
        return new PlanAnswer(p.InvoiceNumber, p.Status, p.PayOn, p.DueDate, Text.Money(p.Amount, p.Currency), Text.Money(p.Saved, p.Currency), p.Reason,
            new[] { p.PaymentQuote, p.DiscountQuote }.OfType<string>().ToList(), p.Problems);
    }

    // What the API sends. We name only the fields that we use.
    private sealed record ApiInvoice(Guid Id, string InvoiceNumber, string VendorName, DateOnly InvoiceDate, decimal Total, string Currency, string Status);
    private sealed record ApiInvoiceList(int TotalFound, List<ApiInvoice> Invoices);
    private sealed record ApiInvoiceDetails(Guid Id, string InvoiceNumber, string VendorName, string PoNumber, DateOnly InvoiceDate,
        decimal Total, string Currency, string Status, List<InvoiceLine> Lines, LastMatch? LastMatch);
    private sealed record ApiFinding(string Message);
    private sealed record ApiMatch(string InvoiceNumber, string Status, List<ApiFinding> Findings, List<string> AcceptedDifferences);
    private sealed record ApiPlan(string InvoiceNumber, string Status, DateOnly? PayOn, DateOnly? DueDate, decimal? Amount, decimal? Saved,
        string Currency, string? Reason, string? PaymentQuote, string? DiscountQuote, List<string> Problems);
}