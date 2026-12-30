using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models;

namespace AgentLedger.AI;

/// <summary>The only place in the solution that knows which AI provider we use.</summary>
public static class ChatClientFactory
{
    /// <summary>Step 18: every span about a model comes from this source.</summary>
    public const string TelemetryName = "AgentLedger.AI";

    public static IChatClient Create(AiSettings settings) =>
        Watched(Connect(settings, settings.Model));

    public static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiSettings settings) =>
        ((IEmbeddingGenerator<string, Embedding<float>>)Connect(settings, settings.EmbeddingModel))
            .AsBuilder().UseOpenTelemetry(sourceName: TelemetryName).Build();

    /// <summary>Reports every question: the model, the tokens, the seconds. Not the text, unless somebody switches that on.</summary>
    public static IChatClient Watched(IChatClient model) =>
        model.AsBuilder().UseOpenTelemetry(sourceName: TelemetryName).Build();

    /// <summary>How many tokens the model can see at once. An agent needs more than the 4,096 that Ollama gives by default.</summary>
    public static ChatOptions WithContextWindow(this ChatOptions options, int tokens) => options.AddOllamaOption(OllamaOption.NumCtx, tokens);

    private static OllamaApiClient Connect(AiSettings settings, string model)
    {
        var http = new HttpClient
        {
            BaseAddress = settings.Endpoint,
            Timeout = TimeSpan.FromMinutes(5), // the default, 100 seconds, can be too short for a laptop CPU
        };

        return new OllamaApiClient(http, model);
    }
}