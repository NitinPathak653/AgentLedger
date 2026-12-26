using System.Diagnostics;
using System.Net;
using AgentLedger.AI;
using AgentLedger.Playground;
using AgentLedger.AI.Extraction;

var settings = AiSettings.FromEnvironment();
using var chat = ChatClientFactory.Create(settings);
var experiments = new Experiments(chat);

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
        case "read": Console.WriteLine(PdfTextReader.Read(File.ReadAllBytes(text))); break;
        case "extract": await new ExtractionExperiment(chat).RunAsync(text); break;
        default:
            Console.WriteLine("Experiments: hello, stream, system, tokens, temperature, memory, window, invent, sum, chat, ask <question>");
            return 1;
    }
}
catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
{
    Console.Error.WriteLine($"Ollama is running, but it does not have this model. Run: ollama pull {settings.Model}");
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