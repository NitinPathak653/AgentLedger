using System.Text.Json;
using AgentLedger.Agent;
using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace AgentLedger.Evals;

/// <summary>
/// The whole system: the real agent, the real MCP server and the real API, all in memory. We score what
/// happened to the invoice, never what the agent says about it. Only its emails go to the judge.
/// </summary>
public sealed class AgentSuite(IChatClient chat, Judge judge, EvalApi api, IReadOnlyList<AgentCase> cases, RunStore store) : IAsyncDisposable
{
    private readonly EvalMcp _mcp = new(api, cases.Select(NameOf));

    private static string NameOf(AgentCase test) => $"agent:eval-{test.Id}";

    /// <summary>An empty desk: a new database, the ten contracts, and limits for every agent.</summary>
    public async Task PrepareAsync(CancellationToken ct)
    {
        await api.RebuildDatabaseAsync();
        (await api.CreateClient().PostAsync("/dev/contracts/ingest-samples", content: null, ct)).EnsureSuccessStatusCode();
        await api.WithDbAsync(async db =>
        {
            db.AgentPolicies.AddRange(cases.SelectMany(c => EvalPolicies.For(NameOf(c))));
            return await db.SaveChangesAsync(ct);
        });
    }

    public async Task<CaseResult> RunAsync(AgentCase test, CancellationToken ct)
    {
        var number = test.PoNumber is null ? "INV-9999" : $"INV-{test.PoNumber}";
        if (test.PoNumber is not null) await StoreInvoiceAsync(test, number, ct);

        await using var mcp = await _mcp.ConnectAsync(NameOf(test));
        var agent = new InvoiceAgent(chat, await mcp.ListToolsAsync(cancellationToken: ct), new EvalClock(), store: store);
        var run = await agent.ProcessAsync(number, ct: ct);

        var notes = run.Steps.Where(s => s.Refused).Select(s => $"refused by our code: {s.Tool}").ToList();
        if (run.Problem is not null) notes.Add($"{run.Status}: {run.Problem}");
        if (run.Outcome == Outcome.Mismatched) notes.Add(await JudgeEmailAsync(run, ct));
        return new CaseResult(test.Id, test.Expected, run.Outcome.ToString(), run.Seconds, run.InputTokens, run.OutputTokens) { Notes = notes };
    }

    private async Task StoreInvoiceAsync(AgentCase test, string number, CancellationToken ct)
    {
        if (test.Checked)
        {
            (await api.CreateClient().PostAsync($"/dev/invoices/from-po/{test.PoNumber}?invoiceDate={test.InvoiceDate:yyyy-MM-dd}", content: null, ct)).EnsureSuccessStatusCode();
            return;
        }

        await api.WithDbAsync(async db => // as if it had just been uploaded: nobody has checked it yet
        {
            var order = await db.PurchaseOrders.SingleAsync(p => p.PoNumber == test.PoNumber, ct);
            var invoice = new Invoice(order.VendorId, number, order.PoNumber, test.InvoiceDate, new Money(order.Total.Amount, order.Total.Currency));
            foreach (var line in order.Lines) invoice.AddLine(line.ItemCode, line.Description, line.Quantity, line.UnitPrice.Amount);
            db.Invoices.Add(invoice);
            return await db.SaveChangesAsync(ct);
        });
    }

    /// <summary>The facts are the answer of the match tool, so the judge sees exactly what the agent saw.</summary>
    private async Task<string> JudgeEmailAsync(AgentRun run, CancellationToken ct)
    {
        var match = run.Steps.Last(s => s.Tool == "run_three_way_match").Result;
        var facts = JsonDocument.Parse(match).RootElement.GetProperty("problems").EnumerateArray().Select(p => p.GetString()!);
        var verdict = await judge.CheckAsync([.. facts, $"The invoice number is {run.Task}."], run.Report, ct);
        return $"email: complete {verdict.Complete}, faithful {verdict.Faithful} ({verdict.Reason})";
    }

    public ValueTask DisposeAsync() => _mcp.DisposeAsync();
}