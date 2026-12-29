using System.Diagnostics;
using System.Net;
using AgentLedger.AI;
using AgentLedger.Playground;
using AgentLedger.AI.Extraction;
using AgentLedger.AI.Contracts;

var settings = AiSettings.FromEnvironment();
using var chat = ChatClientFactory.Create(settings);
var experiments = new Experiments(chat);
var contracts = new ContractExperiments(new TextEmbedder(ChatClientFactory.CreateEmbeddingGenerator(settings)), chat);

var name = args.FirstOrDefault() ?? "help";
var text = string.Join(' ', args.Skip(1)); // everything after the experiment's name

Console.WriteLine($"[{settings.Model} at {settings.Endpoint}]");
var clock = Stopwatch.StartNew();

try
{
    switch (name)
    {
        case "hello": await experiments.HelloAsync(); break;
        case "stream": await experiments.StreamAsync(); break;
        case "system": await experiments.SystemPromptAsync(); break;
        case "tokens": await experiments.TokensAsync(); break;
        case "temperature": await experiments.TemperatureAsync(); break;
        case "memory": await experiments.MemoryAsync(); break;
        case "window": await experiments.ContextWindowAsync(); break;
        case "invent": await experiments.InventAsync(); break;
        case "sum": await experiments.SumAsync(); break;
        case "chat": await experiments.ChatAsync(); break;
        case "ask": await experiments.AskAsync(text); break;
        case "new-key": NewKey.Print(args.ElementAtOrDefault(1) ?? "agent:unknown", args.Skip(2)); break;
        case "tools": await McpExperiments.ListAsync(); break;
        case "call": await McpExperiments.CallAsync(args.ElementAtOrDefault(1) ?? "", args.Skip(2)); break;
        case "loop": await new McpExperiments(chat).LoopAsync(text); break;
        case "pick": await new McpExperiments(chat).PickAsync(text); break;
        case "ask-contract": await contracts.AskAsync(args.ElementAtOrDefault(1) ?? "", string.Join(' ', args.Skip(2))); break;
        case "terms": await contracts.TermsAsync(text); break;
        case "read": Console.WriteLine(PdfTextReader.Read(File.ReadAllBytes(text))); break;
        case "similar": await contracts.SimilarAsync(); break;
        case "chunks": ContractExperiments.Chunks(text); break;
        case "nearest": await contracts.NearestAsync(args.ElementAtOrDefault(1) ?? "", string.Join(' ', args.Skip(2))); break;
        case "extract": await new ExtractionExperiment(chat).RunAsync(text); break;
        default:
            Console.WriteLine("Experiments: hello, stream, system, tokens, temperature, memory, window, invent, sum, chat, ask <question>, read <pdf>, extract <pdf>, similar, chunks <file>, nearest <file> <question>, ask-contract <file> <question>, terms <file>, tools, call <tool> <name=value> ..., pick <question>, loop <task>, new-key <name> <scope> ...");
            return 1;
    }
}
catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
{
    Console.Error.WriteLine($"Ollama is running, but it does not have this model. Run: ollama pull {settings.Model} and ollama pull {settings.EmbeddingModel}");
    return 2;
}
catch (HttpRequestException ex)
{
    Console.Error.WriteLine($"Cannot reach the model at {settings.Endpoint}. Is Ollama running? ({ex.Message})");
    return 2;
}
catch (Exception ex) when (ex is UnreadablePdfException or IOException)
{
    Console.Error.WriteLine(ex.Message); // a scan, not a PDF, or no such file
    return 2;
}

Console.WriteLine($"\n[{clock.Elapsed.TotalSeconds:F1} s]");
return 0;