using System.Diagnostics;
using AgentLedger.Agent;
using AgentLedger.AI;

var server = new Uri(Environment.GetEnvironmentVariable("AGENTLEDGER_MCP") ?? "http://localhost:5100/mcp");
var settings = AiSettings.FromEnvironment() with { Model = Environment.GetEnvironmentVariable("AGENTLEDGER_AGENT_MODEL") ?? "qwen3:4b-instruct" };

if (args.Length == 0)
{
    Console.WriteLine("Usage: <invoice number> ...   process these invoices\n       all                    process every invoice that is Received or Matched\n       chat                   talk to the agent");
    return 1;
}

try
{
    await using var mcp = await LedgerTools.ConnectAsync(server, Environment.GetEnvironmentVariable("AGENTLEDGER_KEY"));
    using var chat = ChatClientFactory.Create(settings);
    var agent = new InvoiceAgent(chat, await mcp.ListToolsAsync(), TimeProvider.System);
    Console.WriteLine($"[{settings.Model}, {mcp.ServerInfo?.Name}]");

    if (args[0] == "chat")
    {
        await ChatAsync(agent);
        return 0;
    }

    var invoices = args[0] == "all" ? await LedgerTools.OpenInvoicesAsync(mcp) : args.ToList();
    var summary = new List<string>();
    foreach (var number in invoices) // this loop is ours; the loop inside ProcessAsync belongs to the model
    {
        Console.WriteLine($"\n=== {number}");
        var time = Stopwatch.StartNew();
        var result = await agent.ProcessAsync(number, Print);
        Console.WriteLine($"\n{result.Report}\n");
        summary.Add($"{number,-16} {result.Outcome,-13} {result.Steps.Count} calls, {result.InputTokens + result.OutputTokens,6} tokens, {time.Elapsed.TotalSeconds,4:F0} s");
    }

    Console.WriteLine($"=== Summary\n{string.Join('\n', summary)}");
    return 0;
}
catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException)
{
    Console.Error.WriteLine(ex is not IOException ? $"The model at {settings.Endpoint} did not answer. Is Ollama running, and did you pull {settings.Model}? ({ex.Message})" : ex.Message);
    return 2;
}

static void Print(Step step)
{
    var result = step.Result.Length > 300 ? step.Result[..300] + "..." : step.Result;
    Console.WriteLine($"-> {step.Tool} {step.Arguments}\n   {(step.Refused ? "REFUSED by our code: " : "")}{result}");
}

static async Task ChatAsync(InvoiceAgent invoices)
{
    var agent = invoices.Create(new InvoiceRun(invoices.Today, Print));
    var session = await agent.CreateSessionAsync(); // the memory of this conversation
    Console.WriteLine("Ask something. An empty line ends the conversation.");
    while (true)
    {
        Console.Write("\n> ");
        if (Console.ReadLine() is not { Length: > 0 } question) return;
        Console.WriteLine($"\n{(await agent.RunAsync(question, session)).Text}");
    }
}