using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models;

namespace AgentLedger.AI;

/// <summary>The only place in the solution that knows which AI provider we use.</summary>
public static class ChatClientFactory
{
    public static IChatClient Create(AiSettings settings) => Connect(settings, settings.Model);

    public static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiSettings settings) =>
        Connect(settings, settings.EmbeddingModel);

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