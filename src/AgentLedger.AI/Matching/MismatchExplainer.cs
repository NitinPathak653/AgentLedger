using AgentLedger.AI.Extraction;
using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Matching;

/// <summary>
/// A text for the finance team. WrittenByModel is false if we had to use our own plain list of facts;
/// Problem then says why. It is only an explanation: no code ever decides anything from it.
/// </summary>
public record MismatchExplanation(string Text, bool WrittenByModel, string? Problem, long InputTokens = 0, long OutputTokens = 0);

/// <summary>Turns the facts from the 3-way match into two or three plain sentences. The match is already decided.</summary>
public class MismatchExplainer(IChatClient chat)
{
    public const string SystemPrompt = """
        You write short notes for a finance team. An invoice from a vendor failed our automatic check.
        You get the facts that the check found.
        Rules:
        - Write 2 to 4 short sentences in plain English, as one paragraph. No list, no greeting.
        - Cover every fact. Keep item codes and numbers exactly as they are written.
        - Use only the facts. Do not guess a reason, and do not calculate new numbers.
        - End with what the finance team should clear up before paying.
        """;

    private static readonly ChatOptions Options = new()
    {
        Temperature = 0,
        MaxOutputTokens = 250,
    };

    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    /// <param name="vendorName">From our own vendor list, never from the document.</param>
    /// <param name="facts">The messages of the match findings.</param>
    public async Task<MismatchExplanation> ExplainAsync(string vendorName, IReadOnlyList<string> facts, CancellationToken cancellationToken = default)
    {
        if (facts.Count == 0)
            throw new ArgumentException("There is nothing to explain.", nameof(facts));

        var factList = "- " + string.Join("\n- ", facts);
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, $"Vendor: {vendorName}\nFacts:\n{factList}"),
        ];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MaxWait);
        ChatResponse response;
        try
        {
            response = await chat.GetResponseAsync(messages, Options, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new MismatchExplanation(string.Join(" ", facts), false, "The model is not available.");
        }

        var text = response.Text.Trim();
        var problem = FindProblem(text, response.FinishReason, $"{vendorName}\n{factList}");
        return new MismatchExplanation(problem is null ? text : string.Join(" ", facts), problem is null, problem,
            response.Usage?.InputTokenCount ?? 0, response.Usage?.OutputTokenCount ?? 0);
    }

    /// <summary>The same idea as in Step 8: a number that is not in the source was invented.</summary>
    private static string? FindProblem(string text, ChatFinishReason? reason, string source)
    {
        if (text.Length == 0) return "The answer was empty.";
        if (reason == ChatFinishReason.Length) return "The answer was cut off.";

        var invented = InvoiceValidator.AmountsIn(text).Except(InvoiceValidator.AmountsIn(source)).ToList();
        return invented.Count == 0
            ? null
            : FormattableString.Invariant($"The answer contains a number that is not in the facts: {invented[0]}.");
    }
}