namespace AgentLedger.AI;

/// <summary>Which models we talk to, and where they run. Not secret: a local model needs no API key.</summary>
public record AiSettings(Uri Endpoint, string Model, string EmbeddingModel)
{
    /// <summary>Reads three optional environment variables, and falls back to models on this machine.</summary>
    public static AiSettings FromEnvironment() => new(
        new Uri(Environment.GetEnvironmentVariable("AGENTLEDGER_AI_ENDPOINT") ?? "http://localhost:11434"),
        Environment.GetEnvironmentVariable("AGENTLEDGER_AI_MODEL") ?? "llama3.2:3b",
        Environment.GetEnvironmentVariable("AGENTLEDGER_AI_EMBEDDING_MODEL") ?? "nomic-embed-text");
}