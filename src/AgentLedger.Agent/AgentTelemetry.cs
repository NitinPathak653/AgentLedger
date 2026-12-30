using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AgentLedger.Agent;

/// <summary>Step 18: one span for a whole run, and two numbers that we want to see as a chart.</summary>
public static class AgentTelemetry
{
    public const string Name = "AgentLedger.Agent";

    private static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    private static readonly Counter<long> Runs = Meter.CreateCounter<long>("agentledger.agent.runs", "{run}", "Finished, stopped and failed runs");
    private static readonly Counter<double> Cost = Meter.CreateCounter<double>("agentledger.agent.cost", "USD", "What the model calls cost");

    /// <summary>Null if nobody listens. The invoice is null in a chat: a question of a person does not belong into a trace.</summary>
    public static Activity? StartRun(string? invoice)
    {
        var span = Source.StartActivity(invoice is null ? "answer_question" : "process_invoice");
        span?.SetTag("agentledger.invoice", invoice);
        return span;
    }

    public static void EndRun(Activity? span, AgentRun run)
    {
        span?.SetTag("agentledger.status", run.Status.ToString());
        span?.SetTag("agentledger.outcome", run.Outcome.ToString());
        span?.SetTag("agentledger.input_tokens", run.InputTokens);
        span?.SetTag("agentledger.output_tokens", run.OutputTokens);
        span?.SetTag("agentledger.cost_usd", (double)run.CostUsd);
        if (run.Status != RunStatus.Finished) span?.SetStatus(ActivityStatusCode.Error, run.Problem); // red in the dashboard

        Runs.Add(1, new("status", run.Status.ToString()), new("outcome", run.Outcome.ToString()));
        Cost.Add((double)run.CostUsd, new KeyValuePair<string, object?>("model", run.Model));
    }
}