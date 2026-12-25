using Microsoft.Extensions.AI;

namespace AgentLedger.AI;

/// <summary>An answer from the model, with what it cost. Truncated means the text stops halfway.</summary>
public record AiAnswer(string Text, long InputTokens, long OutputTokens, bool Truncated);

/// <summary>
/// Explains accounts-payable terms in plain words. It has no tools and no access to our data,
/// so the worst it can do is give a bad explanation.
/// </summary>
public class FinanceAssistant(IChatClient chat)
{
    public const string SystemPrompt = """
        You explain accounts-payable terms to people who are new to finance.
        Rules:
        - Answer in at most 3 short sentences, in plain English.
        - You have no access to company data. If the question is about a specific vendor,
          invoice, payment or amount, reply only: "I can't see company data."
        """;

    private static readonly ChatOptions Options = new()
    {
        Temperature = 0,       // we want the most likely answer, not a creative one
        MaxOutputTokens = 200, // a hard stop, whatever the prompt says
    };

    public async Task<AiAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(question))
            throw new ArgumentException("Ask a question.", nameof(question));

        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, question),
        ];

        var response = await chat.GetResponseAsync(messages, Options, cancellationToken);

        if (string.IsNullOrWhiteSpace(response.Text))
            throw new InvalidOperationException("The model returned an empty answer.");

        return new AiAnswer(
            response.Text.Trim(),
            response.Usage?.InputTokenCount ?? 0,
            response.Usage?.OutputTokenCount ?? 0,
            Truncated: response.FinishReason == ChatFinishReason.Length);
    }
}