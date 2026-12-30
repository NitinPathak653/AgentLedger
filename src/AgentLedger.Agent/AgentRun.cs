namespace AgentLedger.Agent;

public enum RunStatus
{
    Running,  // still at work, or the program died before it could write the end
    Finished, // the model ended by itself
    Stopped,  // a limit or a person ended it
    Failed    // something broke, for example Ollama is not running
}

/// <summary>One question to the model and its answer.</summary>
public sealed record ModelCall(long InputTokens, long OutputTokens, double Seconds);

/// <summary>Everything we know about one run. Report is the text of the model; everything else we know ourselves.</summary>
public sealed class AgentRun
{
    public required string Id { get; init; }
    public required string Task { get; init; }
    public required string Model { get; init; }
    public required DateTimeOffset StartedAt { get; init; }

    public RunStatus Status { get; set; } = RunStatus.Running; // how the run ended
    public Outcome Outcome { get; set; }                       // what happened to the invoice
    public string? Problem { get; set; }                       // why it was stopped, or what broke
    public string Report { get; set; } = "";
    public string? TraceId { get; set; } // Step 18: finds this run in the dashboard

    public double Seconds { get; set; }
    public decimal CostUsd { get; set; } // with the price of that day, so a new price does not change old runs
    public long InputTokens => ModelCalls.Sum(c => c.InputTokens);
    public long OutputTokens => ModelCalls.Sum(c => c.OutputTokens);

    public List<ModelCall> ModelCalls { get; init; } = [];
    public List<Step> Steps { get; init; } = [];
}