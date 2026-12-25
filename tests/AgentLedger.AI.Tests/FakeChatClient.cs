using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Tests;

/// <summary>Stands in for a real model: returns a fixed answer and remembers what it was sent.</summary>
public sealed class FakeChatClient(ChatResponse answer) : IChatClient
{
    public int Calls { get; private set; }
    public List<ChatMessage> Messages { get; private set; } = [];
    public ChatOptions? Options { get; private set; }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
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