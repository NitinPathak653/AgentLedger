namespace AgentLedger.Agent;

/// <summary>How far one run may go, and how much the agent may use per day.</summary>
public sealed record RunLimits
{
    public int ToolCalls { get; init; } = 10;
    public int ModelCalls { get; init; } = 15;
    public long Tokens { get; init; } = 40_000;
    public TimeSpan Time { get; init; } = TimeSpan.FromMinutes(5);
    public long TokensPerDay { get; init; } = 500_000;

    /// <summary>Every limit can be changed with an environment variable. A value that we cannot read is an error, not "no limit".</summary>
    public static RunLimits FromEnvironment()
    {
        var normal = new RunLimits();
        return new RunLimits
        {
            ToolCalls = (int)Read("AGENTLEDGER_MAX_TOOL_CALLS", normal.ToolCalls),
            ModelCalls = (int)Read("AGENTLEDGER_MAX_MODEL_CALLS", normal.ModelCalls),
            Tokens = Read("AGENTLEDGER_MAX_TOKENS", normal.Tokens),
            Time = TimeSpan.FromSeconds(Read("AGENTLEDGER_MAX_SECONDS", (long)normal.Time.TotalSeconds)),
            TokensPerDay = Read("AGENTLEDGER_MAX_TOKENS_PER_DAY", normal.TokensPerDay),
        };
    }

    private static long Read(string name, long normal)
    {
        var text = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrEmpty(text)) return normal;
        return int.TryParse(text, out var value) && value > 0
            ? value
            : throw new ArgumentException($"{name} must be a whole number above 0, but it is '{text}'.");
    }
}

/// <summary>A run or a day has used up what it may use.</summary>
public sealed class LimitReachedException(string message) : Exception(message);