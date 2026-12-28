namespace AgentLedger.McpServer;

/// <summary>What a key can allow. Every tool names exactly one of them.</summary>
public static class Scopes
{
    public const string Read = "invoices:read";
    public const string Match = "invoices:match";
    public const string Propose = "payments:propose";

    public static readonly string[] All = [Read, Match, Propose];
}