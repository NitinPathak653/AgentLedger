using System.Text.Json;
using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Tests;

/// <summary>
/// Stands in for a real model: gives fixed answers, one per call (the last one repeats),
/// and remembers what it was sent.
/// </summary>
public sealed class FakeChatClient(params ChatResponse[] answers) : IChatClient
{
    public int Calls { get; private set; }
    public List<ChatMessage> Messages { get; private set; } = []; // of the latest call
    public ChatOptions? Options { get; private set; }

    public static ChatResponse Says(string text, ChatFinishReason? reason = null) =>
        new(new ChatMessage(ChatRole.Assistant, text))
        {
            FinishReason = reason ?? ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 20 },
        };

    /// <summary>The model wants a tool: Wants("get_invoice", new { invoiceId = "..." }).</summary>
    public static ChatResponse Wants(string tool, object arguments) =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(Guid.NewGuid().ToString("N"), tool,
            JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value))]))
        {
            FinishReason = ChatFinishReason.ToolCalls,
            Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 20 },
        };

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var answer = answers[Math.Min(Calls, answers.Length - 1)];
        Calls++;
        Messages = messages.ToList();
        Options = options;
        return Task.FromResult(answer);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("These tests do not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}