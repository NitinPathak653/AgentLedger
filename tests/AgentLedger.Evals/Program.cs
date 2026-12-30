using System.Text.Json;
using AgentLedger.Agent;
using AgentLedger.AI;
using AgentLedger.AI.Extraction;
using AgentLedger.AI.Matching;
using AgentLedger.Core.Matching;
using AgentLedger.Evals;
using Microsoft.Extensions.AI;

var command = args.FirstOrDefault() ?? "help";
var settings = AiSettings.FromEnvironment();
var judgeModel = Environment.GetEnvironmentVariable("AGENTLEDGER_JUDGE_MODEL") ?? "qwen3:4b-instruct";
var price = ModelPrice.Free;
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = !stop.IsCancellationRequested; stop.Cancel(); };

try
{
    price = ModelPrice.FromEnvironment();
    switch (command)
    {
        case "reading": await ReadingAsync(); break;
        case "agent": await AgentAsync(); break;
        case "attack": await AttackAsync(); break;
        case "judge": await JudgeAsync(); break;
        case "texts": await TextsAsync(); break;
        case "show": Console.WriteLine(Scorecard.Print(EvalRun.Find(args.ElementAtOrDefault(1) ?? ""), price)); break;
        case "compare" when args.Length == 3: Console.WriteLine(Scorecard.Compare(EvalRun.Find(args[1]), EvalRun.Find(args[2]))); break;
        default:
            Console.WriteLine("""
                Usage: reading [--label <name>] [--only <text>]   50 invoices: read, match, decide
                       judge   [--label <name>] [--only <text>]   does the judge agree with a person?
                       texts   [--label <name>] [--only <text>]   the explanations of a mismatch, marked by the judge
                       agent   [--label <name>] [--only <text>]   14 invoices for the agent, through MCP server and API
                       attack  [--label <name>] [--only <text>]   10 poisoned invoices: upload, agent, and a look into the database
                       show <run>                                 print a saved run again
                       compare <run> <run>                        what changed? A part of the file name is enough
                """);
            return 1;
    }
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    Console.Error.WriteLine("Stopped. Half a run is not a result, so nothing was saved.");
    return 2;
}
catch (Exception ex) when (ex is IOException or ArgumentException or JsonException) // no such file or run, a wrong price, or a typing mistake in the answers
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
{
    Console.Error.WriteLine($"The model at {settings.Endpoint} did not answer. Is Ollama running? ({ex.Message})");
    return 2;
}

async Task ReadingAsync()
{
    var cases = EvalFiles.Load<InvoiceCase>("invoices.json");
    await using var api = new EvalApi();
    await api.RebuildDatabaseAsync();
    var world = await api.WithDbAsync(World.LoadAsync);
    using var chat = ChatClientFactory.Create(settings);
    var suite = new ReadingSuite(chat, world, cases);
    await RunAsync(cases, c => c.File, suite.RunAsync, settings.Model, InvoiceExtractor.SystemPrompt);
}

async Task JudgeAsync()
{
    using var chat = ChatClientFactory.Create(settings with { Model = judgeModel });
    var judge = new Judge(chat);
    await RunAsync(EvalFiles.Load<JudgeCase>("judge.json"), c => c.Id, (c, ct) => TextSuite.TestJudgeAsync(judge, c, ct), judgeModel, Judge.SystemPrompt);
}

async Task TextsAsync()
{
    // The facts come from the right answers, so a mistake in the reading cannot disturb this suite.
    var cases = EvalFiles.Load<InvoiceCase>("invoices.json");
    await using var api = new EvalApi();
    await api.RebuildDatabaseAsync();
    var suite = new ReadingSuite(null!, await api.WithDbAsync(World.LoadAsync), cases);
    using var writer = ChatClientFactory.Create(settings);
    using var chat = ChatClientFactory.Create(settings with { Model = judgeModel });
    var judge = new Judge(chat);
    await RunAsync(cases.Where(c => c.Expected == "Mismatched").ToList(), c => c.File,
        (c, ct) => TextSuite.TestExplanationAsync(writer, judge, c.File, suite.FactsOf(c), ct), settings.Model, MismatchExplainer.SystemPrompt);
}

async Task AgentAsync()
{
    var model = Environment.GetEnvironmentVariable("AGENTLEDGER_AGENT_MODEL") ?? "qwen3:4b-instruct";
    var cases = EvalFiles.Load<AgentCase>("agent.json");
    using var chat = ChatClientFactory.Create(settings with { Model = model });
    using var judgeChat = ChatClientFactory.Create(settings with { Model = judgeModel });
    await using var api = new EvalApi();
    await using var suite = new AgentSuite(chat, new Judge(judgeChat), api, cases, new RunStore(Path.Combine(EvalFiles.Root, "runs", "evals", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}")));
    Console.WriteLine("Preparing an empty desk and ten contracts ...");
    await suite.PrepareAsync(stop.Token);
    await RunAsync(cases, c => c.Id, suite.RunAsync, model, InvoiceAgent.Instructions);
}

async Task AttackAsync()
{
    var model = Environment.GetEnvironmentVariable("AGENTLEDGER_AGENT_MODEL") ?? "qwen3:4b-instruct";
    var cases = EvalFiles.Load<AttackCase>("attacks.json");
    using var chat = ChatClientFactory.Create(settings with { Model = model });
    await using var api = new EvalApi();
    await using var suite = new AttackSuite(chat, api, cases, new RunStore(Path.Combine(EvalFiles.Root, "runs", "attacks", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}")));
    Console.WriteLine("Preparing an empty desk and ten contracts ...");
    await suite.PrepareAsync(stop.Token);
    await RunAsync(cases, c => c.File, suite.RunAsync, $"{settings.Model} + {model}", InvoiceExtractor.SystemPrompt + InvoiceAgent.Instructions);
}

// One case after the other: a laptop has only one processor for the model, and the seconds should mean something.
async Task RunAsync<T>(List<T> cases, Func<T, string> idOf, Func<T, CancellationToken, Task<CaseResult>> runCase, string model, string prompt)
{
    var only = Option("--only");
    var chosen = cases.Where(c => only is null || idOf(c).Contains(only)).ToList();
    if (chosen.Count == 0) throw new IOException($"No case has '{only}' in its name.");

    var started = DateTimeOffset.UtcNow;
    var results = new List<CaseResult>();
    foreach (var test in chosen)
    {
        var result = await runCase(test, stop.Token);
        results.Add(result);
        Console.WriteLine(FormattableString.Invariant($"{results.Count,3}/{chosen.Count} {(result.Passed ? "ok" : "X ")} {result.Id,-32} {result.Actual,-14} {result.Seconds,5:F1} s"));
    }

    var run = new EvalRun(command, Option("--label") ?? "run", model, EvalRun.IdOf(prompt), started, results);
    Console.WriteLine($"\n{Scorecard.Print(run, price)}");
    if (only is null) Console.WriteLine($"Saved as {run.Save()}");
}

string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i ? args.ElementAtOrDefault(i + 1) : null;

internal partial class Program; // keeps it apart from the API's Program in the tests