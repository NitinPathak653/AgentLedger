using Microsoft.AspNetCore.Authorization;
using System.ComponentModel;
using ModelContextProtocol.Server;

namespace AgentLedger.McpServer.Tools;

public sealed record ContractAnswer(string Outcome, string? Answer, string? Quote, string? Source, string? Problem);

[McpServerToolType]
public class ContractTools(LedgerApi api)
{
    [Authorize(Scopes.Read)]
    [McpServerTool(Name = "search_vendor_contract", Title = "Ask a vendor's contract", ReadOnly = true, OpenWorld = false)]
    [Description("Answers one question from the signed contract with a vendor, for example about payment terms, late fees, prices or how to cancel. " +
                 "Returns the answer with the exact sentence and its source; always show both. NotFound means that the contract does not say it: " +
                 "tell the user so and do not guess.")]
    public async Task<ContractAnswer> SearchVendorContract(
        [Description("The full vendor name exactly as search_invoices returns it, for example 'Acme Office Supplies'")] string vendorName,
        [Description("One complete question in English, for example 'What happens if we pay too late?'")] string question,
        CancellationToken ct = default)
    {
        var a = await api.PostAsync<ApiAnswer>("contracts/ask", new { vendorName, question }, ct);
        return new ContractAnswer(a.Outcome, a.Answer, a.Quote, a.Source is null ? null : $"{a.Source.FileName}, {a.Source.Heading}", a.Problem);
    }

    private sealed record ApiSource(string FileName, string Heading);
    private sealed record ApiAnswer(string Outcome, string? Answer, string? Quote, ApiSource? Source, string? Problem);
}