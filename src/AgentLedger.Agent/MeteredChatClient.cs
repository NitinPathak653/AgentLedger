using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace AgentLedger.Agent;

/// <summary>
/// Stands between the agent and the model, for one run. Every question passes here, so this is the
/// place that counts tokens and says stop. It checks before a question, never in the middle of an answer.
/// </summary>
public sealed class MeteredChatClient(IChatClient model, RunLimits limits, Action<ModelCall> onCall) : DelegatingChatClient(model)
{
    private int _calls;
    private long _tokens;

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (_calls >= limits.ModelCalls)
            throw new LimitReachedException($"The limit of {limits.ModelCalls} model calls is reached.");
        if (_tokens >= limits.Tokens)
            throw new LimitReachedException($"The limit of {limits.Tokens} tokens is reached ({_tokens} used).");

        _calls++;
        var time = Stopwatch.StartNew();
        var answer = await base.GetResponseAsync(messages, options, cancellationToken);

        var call = new ModelCall(answer.Usage?.InputTokenCount ?? 0, answer.Usage?.OutputTokenCount ?? 0, Math.Round(time.Elapsed.TotalSeconds, 1));
        _tokens += call.InputTokens + call.OutputTokens;
        onCall(call);
        return answer;
    }

    /// <summary>We do not stream. Without this method, a streamed question would walk past the meter.</summary>
    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The agent does not stream, because streamed tokens are not counted yet.");
}