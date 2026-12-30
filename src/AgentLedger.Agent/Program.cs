using System.Globalization;
using AgentLedger.Agent;
using AgentLedger.AI;
using AgentLedger.ServiceDefaults;

if (args.Length == 0)
{
    Console.WriteLine("Usage: <invoice number> ...   process these invoices\n       all                    process every invoice that is Received or Matched\n       chat                   talk to the agent\n       runs [2026-12-27]      show the runs of today, or of another day\n       costs [7]              show tokens and cost per day and model");
    return 1;
}

var server = new Uri(Environment.GetEnvironmentVariable("AGENTLEDGER_MCP") ?? "http://localhost:5100/mcp");
var settings = AiSettings.FromEnvironment() with { Model = Environment.GetEnvironmentVariable("AGENTLEDGER_AGENT_MODEL") ?? "qwen3:4b-instruct" };
var store = RunStore.FromEnvironment();
var results = new List<AgentRun>();

// The first Ctrl+C ends the run in order. A second one ends the program at once.
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = !stop.IsCancellationRequested;
    stop.Cancel();
};

try
{
    if (args[0] == "runs") // needs no server and no model
    {
        var day = args.Length > 1 ? DateOnly.ParseExact(args[1], "yyyy-MM-dd", CultureInfo.InvariantCulture) : DateOnly.FromDateTime(DateTime.UtcNow);
        PrintTable($"Runs of {day:yyyy-MM-dd} (UTC)", store.Load(day));
        return 0;
    }

    if (args[0] == "costs")
    {
        PrintCosts(store, args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 7);
        return 0;
    }

    using var telemetry = Telemetry.Start("agent"); // its end sends the last spans
    var limits = RunLimits.FromEnvironment();
    await using var mcp = await LedgerTools.ConnectAsync(server, Environment.GetEnvironmentVariable("AGENTLEDGER_KEY"));
    using var chat = ChatClientFactory.Create(settings);
    var agent = new InvoiceAgent(chat, await mcp.ListToolsAsync(), TimeProvider.System, limits, ModelPrice.FromEnvironment(), store);
    Console.WriteLine($"[{settings.Model}, {mcp.ServerInfo?.Name}]");
    Console.WriteLine($"[limits per run: {limits.ToolCalls} tool calls, {limits.ModelCalls} model calls, {limits.Tokens} tokens, {limits.Time.TotalSeconds:F0} s]");

    if (args[0] == "chat")
    {
        await ChatAsync(agent, stop.Token);
        return 0;
    }

    var invoices = args[0] == "all" ? await LedgerTools.OpenInvoicesAsync(mcp) : args.ToList();
    foreach (var number in invoices) // this loop is ours; the loop inside ProcessAsync belongs to the model
    {
        if (stop.IsCancellationRequested) break;
        Console.WriteLine($"\n=== {number}");
        var run = await agent.ProcessAsync(number, PrintStep, stop.Token);
        results.Add(run);
        Console.WriteLine($"\n{(run.Problem is null ? run.Report : $"STOPPED: {run.Problem}\n{run.Report}")}\n");
        if (run.TraceId is not null) Console.WriteLine($"[trace {run.TraceId}]");
    }
    return 0;
}
catch (Exception ex) when (ex is LimitReachedException or IOException or ArgumentException or FormatException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
{
    Console.Error.WriteLine($"The model at {settings.Endpoint} did not answer. Is Ollama running, and did you pull {settings.Model}? ({ex.Message})");
    return 2;
}
finally // also after an error: what was done before it is done
{
    if (results.Count > 0) PrintTable("Summary", results);
}

static void PrintStep(Step step)
{
    var result = step.Result.Length > 300 ? step.Result[..300] + "..." : step.Result;
    Console.WriteLine($"-> {step.Tool} {step.Arguments}\n   {(step.Refused ? "REFUSED by our code: " : "")}{result}");
}

static void PrintTable(string title, List<AgentRun> runs)
{
    Console.WriteLine($"=== {title}");
    foreach (var r in runs)
    {
        var task = r.Task.Length > 24 ? r.Task[..21] + "..." : r.Task;
        Console.WriteLine(FormattableString.Invariant(
            $"{r.StartedAt.ToLocalTime():HH:mm} {task,-24} {r.Status,-8} {r.Outcome,-12} {r.Steps.Count,2} calls {r.InputTokens + r.OutputTokens,6} tokens {r.Seconds,4:F0} s  ${r.CostUsd:F4}  {r.Problem}").TrimEnd());
    }
    Console.WriteLine(FormattableString.Invariant(
        $"{runs.Count} runs, {runs.Sum(r => r.InputTokens)} tokens in, {runs.Sum(r => r.OutputTokens)} tokens out, ${runs.Sum(r => r.CostUsd):F4}"));
}

static void PrintCosts(RunStore store, int days)
{
    Console.WriteLine($"=== Cost of the last {days} days (UTC)");
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    for (var day = today.AddDays(1 - days); day <= today; day = day.AddDays(1))
        foreach (var g in store.Load(day).GroupBy(r => r.Model).OrderBy(g => g.Key))
            Console.WriteLine(FormattableString.Invariant(
                $"{day:yyyy-MM-dd} {g.Key,-20} {g.Count(),3} runs {g.Sum(r => r.InputTokens + r.OutputTokens),8} tokens {g.Sum(r => r.Seconds),6:F0} s  ${g.Sum(r => r.CostUsd):F4}  ${g.Average(r => r.CostUsd):F4} per run"));
}

static async Task ChatAsync(InvoiceAgent agent, CancellationToken ct)
{
    var session = await agent.StartConversationAsync(); // the memory of this conversation
    Console.WriteLine("Ask something. An empty line ends the conversation.");
    while (!ct.IsCancellationRequested)
    {
        Console.Write("\n> ");
        if (Console.ReadLine() is not { Length: > 0 } question) return;
        var run = await agent.AskAsync(question, session, PrintStep, ct);
        Console.WriteLine($"\n{(run.Problem is null ? run.Report : $"STOPPED: {run.Problem}\n{run.Report}")}");
        Console.WriteLine($"[{run.InputTokens + run.OutputTokens} tokens, {run.Seconds:F0} s]");
    }
}

internal partial class Program; // Step 18: keeps it apart from the API's Program in the tests