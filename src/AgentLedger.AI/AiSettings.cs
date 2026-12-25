namespace AgentLedger.AI;

/// <summary>Which model we talk to, and where it runs. Not secret: a local model needs no API key.</summary>
public record AiSettings(Uri Endpoint, string Model)
{
    /// <summary>Reads two optional environment variables, and falls back to a model on this machine.</summary>
    public static AiSettings FromEnvironment() => new(
        new Uri(Environment.GetEnvironmentVariable("AGENTLEDGER_AI_ENDPOINT") ?? "http://localhost:11434"),
        Environment.GetEnvironmentVariable("AGENTLEDGER_AI_MODEL") ?? "llama3.2:3b");
}