using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AgentLedger.Agent;

/// <summary>One tool call: what the model wanted, what it got back, and how long it took. Refused means that our own code said no.</summary>
public sealed record Step(string Tool, string Arguments, string Result, bool Refused, double Seconds);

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
public sealed class InvoiceRun(DateOnly today, Action<Step>? onStep = null, int maxToolCalls = 10, string? onlyInvoice = null)
{
    /// <summary>A person may have to approve, and there are weekends. So we ask a few days before the day of payment.</summary>
    public const int LeadDays = 3;

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Dictionary<string, DateOnly?> _plans = []; // invoiceId and the day to pay; null if the terms are not clear
    private readonly Dictionary<string, string> _numbers = []; // invoiceId and the invoice number that our tools gave for it
    private readonly List<Step> _steps = [];

    public IReadOnlyList<Step> Steps => _steps;
    public Outcome Outcome { get; private set; } = Outcome.Unfinished;

    /// <summary>The step that must come next, in words for the model. Null: nothing is missing, or we cannot know it.</summary>
    public string? Forgotten { get; private set; }

    /// <summary>The model wanted more tool calls than one run may have.</summary>
    public bool OutOfCalls { get; private set; }

    /// <summary>The Agent Framework calls this instead of the tool. Only next(...) really runs the tool.</summary>
    public async ValueTask<object?> CallToolAsync(AIAgent agent, FunctionInvocationContext call,
        Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next, CancellationToken ct)
    {
        var tool = call.Function.Name;
        var invoiceId = call.Arguments.TryGetValue("invoiceId", out var id) ? id?.ToString() ?? "" : "";

        if (_steps.Count >= maxToolCalls)
        {
            OutOfCalls = true;
            Forgotten = null; // do not send it back to work
        }

        var refusal = OutOfCalls ? $"Not done. The limit of {maxToolCalls} tool calls is reached. Do not call any more tools; report what you know and what is missing."
            : IsAnotherInvoice(invoiceId) ? $"Not done. This run is only for invoice {onlyInvoice}, and this invoiceId belongs to {_numbers[invoiceId]}. Go on with your own invoice."
            : tool == "propose_payment" ? WhyNotPropose(invoiceId)
            : null;

        var time = Stopwatch.StartNew();
        string text;
        try
        {
            text = refusal ?? TextOf(await next(call, ct));
        }
        catch (Exception ex) // too slow, Ctrl+C, or the server is gone: write down that we asked, then go on failing
        {
            Record($"No answer ({ex.GetType().Name}). We do not know whether the tool did its work.");
            throw;
        }

        if (refusal is null) Learn(tool, invoiceId, text);
        Record(text);
        return text;

        void Record(string result)
        {
            var step = new Step(tool, JsonSerializer.Serialize(call.Arguments, Readable), result, refusal is not null, Math.Round(time.Elapsed.TotalSeconds, 1));
            _steps.Add(step);
            onStep?.Invoke(step);
        }
    }

    /// <summary>A good answer arrives as TextContent, an error as the whole MCP message. The model needs only the text of both.</summary>
    private static string TextOf(object? result) => result switch
    {
        TextContent text => text.Text,
        JsonElement { ValueKind: JsonValueKind.Object } message when message.TryGetProperty("content", out var parts) =>
            string.Join("\n", parts.EnumerateArray().Select(p => p.TryGetProperty("text", out var text) ? text.GetString() : null)),
        _ => result?.ToString() ?? "",
    };

    /// <summary>Step 17: one run, one invoice. In a chat there is no such limit, because a person asks for each step.</summary>
    private bool IsAnotherInvoice(string invoiceId) =>
        onlyInvoice is not null && _numbers.TryGetValue(invoiceId, out var number) && !number.Equals(onlyInvoice, StringComparison.OrdinalIgnoreCase);

    /// <summary>Null means: go ahead. The text is for the model, like the errors of our tools: what is wrong, and what to do now.</summary>
    private string? WhyNotPropose(string invoiceId)
    {
        if (!_plans.TryGetValue(invoiceId, out var payOn))
            return "Not proposed. Call get_payment_plan for this invoiceId first.";
        if (onlyInvoice is not null && !_numbers.ContainsKey(invoiceId)) // nobody told us which invoice this is
            return $"Not proposed. Call search_invoices for {onlyInvoice} first.";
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
        Answer? answer;
        try
        {
            answer = JsonSerializer.Deserialize<Answer>(text, JsonSerializerOptions.Web);
        }
        catch (JsonException) // an error message is plain text: we learned nothing
        {
            return;
        }

        foreach (var item in answer?.Invoices ?? [])
            if (item is { InvoiceId: not null, InvoiceNumber: not null }) _numbers[item.InvoiceId] = item.InvoiceNumber;
        if (answer?.InvoiceNumber is not null && invoiceId != "") _numbers[invoiceId] = answer.InvoiceNumber;
        if (IsAnotherInvoice(invoiceId)) return; // it says nothing about our invoice

        // The search answers with a list. One invoice in it is the one we work on; none or many tell us nothing.
        var status = answer?.Invoices is { } found ? found is [var only] ? only.Status : null : answer?.Status;
        if (answer is null || status is null) return;

        switch (tool)
        {
            case "search_invoices" or "get_invoice" when Outcome == Outcome.Unfinished && _plans.Count == 0:
                Forgotten = status switch // what the database says now, before this run has checked anything
                {
                    "Received" => "You are not finished. This invoice was never checked. Call run_three_way_match now, then go on with your steps.",
                    "Mismatched" => "You are not finished. The mismatch that you saw is the result of an earlier check, and something may have changed since. " +
                                    "Call run_three_way_match now, then go on with your steps.",
                    "Matched" => "You are not finished. The invoice is Matched. Call get_payment_plan now, then go on with your steps.",
                    _ => null,
                };
                break;
            case "run_three_way_match":
                Outcome = status == "Mismatched" ? Outcome.Mismatched : Outcome.Unfinished;
                Forgotten = status == "Matched" ? "The invoice is Matched, but you are not finished. Call get_payment_plan now, then go on with your steps." : null;
                break;
            case "get_payment_plan":
                var payOn = status == "Planned" ? answer.PayOn : null;
                _plans[invoiceId] = payOn;
                if (Outcome == Outcome.Mismatched) break; // a date does not repair a wrong invoice
                Outcome = payOn is null ? Outcome.NeedsReader : IsTooEarly(payOn.Value) ? Outcome.NotDueYet : Outcome.Unfinished;
                Forgotten = Outcome == Outcome.Unfinished ? "The payment is due, but nothing was proposed. Call propose_payment now, then report the result." : null;
                break;
            case "propose_payment" when Enum.TryParse<Outcome>(status, out var decision):
                Outcome = decision;
                Forgotten = null;
                break;
        }
    }

    private sealed record Answer(string? Status, string? InvoiceNumber, DateOnly? PayOn, List<Found>? Invoices);
    private sealed record Found(string? InvoiceId, string? InvoiceNumber, string? Status);
}