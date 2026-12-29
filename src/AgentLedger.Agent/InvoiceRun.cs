using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AgentLedger.Agent;

/// <summary>One tool call: what the model wanted, and what it got back. Refused means that our own code said no.</summary>
public sealed record Step(string Tool, string Arguments, string Result, bool Refused);

public enum Outcome
{
    Unfinished,     // the agent stopped without a result: a person must look
    Mismatched,     // the vendor must correct something
    NotDueYet,      // correct, but it is too early to pay
    NeedsReader,    // our code did not accept the payment terms: a person must read the contract
    AutoApproved, NeedsHuman, Rejected // the three answers of the policy engine
}

/// <summary>
/// Stands between the wish of the model and the tool, for one invoice. It writes down every call, and it lets
/// a proposal through only when the payment plan allows it. The outcome comes from here, not from the model's words.
/// </summary>
public sealed class InvoiceRun(DateOnly today, Action<Step>? onStep = null)
{
    /// <summary>A person may have to approve, and there are weekends. So we ask a few days before the day of payment.</summary>
    public const int LeadDays = 3;

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Dictionary<string, DateOnly?> _plans = []; // invoiceId and the day to pay; null if the terms are not clear
    private readonly List<Step> _steps = [];

    public IReadOnlyList<Step> Steps => _steps;
    public Outcome Outcome { get; private set; } = Outcome.Unfinished;

    /// <summary>The step that must come next, in words for the model. Null: nothing is missing, or we cannot know it.</summary>
    public string? Forgotten { get; private set; }

    /// <summary>The Agent Framework calls this instead of the tool. Only next(...) really runs the tool.</summary>
    public async ValueTask<object?> CallToolAsync(AIAgent agent, FunctionInvocationContext call,
        Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next, CancellationToken ct)
    {
        var tool = call.Function.Name;
        var invoiceId = call.Arguments.TryGetValue("invoiceId", out var id) ? id?.ToString() ?? "" : "";

        var refusal = tool == "propose_payment" ? WhyNotPropose(invoiceId) : null;
        var text = refusal ?? TextOf(await next(call, ct));

        if (refusal is null) Learn(tool, invoiceId, text);

        var step = new Step(tool, JsonSerializer.Serialize(call.Arguments, Readable), text, refusal is not null);
        _steps.Add(step);
        onStep?.Invoke(step);
        return text;
    }

    /// <summary>A good answer arrives as TextContent, an error as the whole MCP message. The model needs only the text of both.</summary>
    private static string TextOf(object? result) => result switch
    {
        TextContent text => text.Text,
        JsonElement { ValueKind: JsonValueKind.Object } message when message.TryGetProperty("content", out var parts) =>
            string.Join("\n", parts.EnumerateArray().Select(p => p.TryGetProperty("text", out var text) ? text.GetString() : null)),
        _ => result?.ToString() ?? "",
    };

    /// <summary>Null means: go ahead. The text is for the model, like the errors of our tools: what is wrong, and what to do now.</summary>
    private string? WhyNotPropose(string invoiceId)
    {
        if (!_plans.TryGetValue(invoiceId, out var payOn))
            return "Not proposed. Call get_payment_plan for this invoiceId first.";
        if (payOn is null)
            return "Not proposed. The payment terms are not clear, so a person must read the contract. Do not try again; report the problems from the payment plan.";
        if (IsTooEarly(payOn.Value))
            return $"Not proposed. It is too early: the payment plan says {payOn:yyyy-MM-dd}. Do not try again; report this date.";
        return null;
    }

    private bool IsTooEarly(DateOnly payOn) => payOn.AddDays(-LeadDays) > today;

    /// <summary>Reads the facts that we need from the answers of the tools.</summary>
    private void Learn(string tool, string invoiceId, string text)
    {
        if (tool is not ("run_three_way_match" or "get_payment_plan" or "propose_payment")) return;

        Answer? answer;
        try
        {
            answer = JsonSerializer.Deserialize<Answer>(text, JsonSerializerOptions.Web);
        }
        catch (JsonException) // an error message is plain text: we learned nothing
        {
            return;
        }

        if (answer?.Status is null) return;

        switch (tool)
        {
            case "run_three_way_match":
                Outcome = answer.Status == "Mismatched" ? Outcome.Mismatched : Outcome.Unfinished;
                Forgotten = answer.Status == "Matched" ? "The invoice is Matched, but you are not finished. Call get_payment_plan now, then go on with your steps." : null;
                break;
            case "get_payment_plan":
                var payOn = answer.Status == "Planned" ? answer.PayOn : null;
                _plans[invoiceId] = payOn;
                if (Outcome == Outcome.Mismatched) break; // a date does not repair a wrong invoice
                Outcome = payOn is null ? Outcome.NeedsReader : IsTooEarly(payOn.Value) ? Outcome.NotDueYet : Outcome.Unfinished;
                Forgotten = Outcome == Outcome.Unfinished ? "The payment is due, but nothing was proposed. Call propose_payment now, then report the result." : null;
                break;
            case "propose_payment" when Enum.TryParse<Outcome>(answer.Status, out var decision):
                Outcome = decision;
                Forgotten = null;
                break;
        }
    }

    private sealed record Answer(string? Status, DateOnly? PayOn);
}