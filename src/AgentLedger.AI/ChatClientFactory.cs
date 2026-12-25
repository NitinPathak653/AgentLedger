using Microsoft.Extensions.AI;
using OllamaSharp;

namespace AgentLedger.AI;

/// <summary>The only place in the solution that knows which AI provider we use.</summary>
public static class ChatClientFactory
{
    public static IChatClient Create(AiSettings settings)
    {
        var http = new HttpClient
        {
            BaseAddress = settings.Endpoint,
            Timeout = TimeSpan.FromMinutes(5), // the default, 100 seconds, can be too short for a laptop CPU
        };

        return new OllamaApiClient(http, settings.Model);
    }
}