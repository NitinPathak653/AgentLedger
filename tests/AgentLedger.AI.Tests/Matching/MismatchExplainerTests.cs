using AgentLedger.AI.Matching;
using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Tests.Matching;

public class MismatchExplainerTests
{
    private const string Fact = "LAPTOP-14: this invoice bills 4 units. We ordered 4 units and received 3 units, so 1 unit should not be billed.";
    private const string GoodAnswer = "Brightline billed 4 units of LAPTOP-14, but only 3 arrived. Please ask for a corrected invoice.";

    /// <summary>Stands in for Ollama when it is not running, or does not answer in time.</summary>
    private sealed class BrokenChatClient(Exception error) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => Task.FromException<ChatResponse>(error);

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }

    private static Task<MismatchExplanation> Explain(IChatClient model) =>
        new MismatchExplainer(model).ExplainAsync("Brightline IT Hardware", [Fact]);

    [Fact]
    public async Task A_good_explanation_is_used()
    {
        var explanation = await Explain(new FakeChatClient(FakeChatClient.Says(GoodAnswer)));

        Assert.Equal(GoodAnswer, explanation.Text);
        Assert.True(explanation.WrittenByModel);
        Assert.Null(explanation.Problem);
        Assert.Equal((100, 20), (explanation.InputTokens, explanation.OutputTokens));
    }

    [Fact]
    public async Task The_model_gets_our_rules_and_only_our_facts()
    {
        var model = new FakeChatClient(FakeChatClient.Says(GoodAnswer));

        await Explain(model);

        Assert.Equal([ChatRole.System, ChatRole.User], model.Messages.Select(m => m.Role));
        Assert.Equal(MismatchExplainer.SystemPrompt, model.Messages[0].Text);
        Assert.Equal($"Vendor: Brightline IT Hardware\nFacts:\n- {Fact}", model.Messages[1].Text);
        Assert.Equal(0f, model.Options?.Temperature);
        Assert.Equal(250, model.Options?.MaxOutputTokens);
    }

    [Theory]
    [InlineData("Invoice number 1234 bills 4 units, but 3 arrived.", "stop", "not in the facts: 1234")] // a real answer invented 1234
    [InlineData("The invoice bills 4 units, but", "length", "cut off")]
    [InlineData("  ", "stop", "empty")]
    public async Task A_bad_explanation_is_replaced_by_the_plain_facts(string answer, string reason, string problem)
    {
        var explanation = await Explain(new FakeChatClient(FakeChatClient.Says(answer, new ChatFinishReason(reason))));

        Assert.Equal(Fact, explanation.Text);
        Assert.False(explanation.WrittenByModel);
        Assert.Contains(problem, explanation.Problem);
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]  // Ollama is not running
    [InlineData(typeof(TaskCanceledException))] // Ollama is too slow
    public async Task Without_a_model_the_plain_facts_are_enough(Type error)
    {
        var explanation = await Explain(new BrokenChatClient((Exception)Activator.CreateInstance(error)!));

        Assert.Equal(Fact, explanation.Text);
        Assert.False(explanation.WrittenByModel);
        Assert.Contains("not available", explanation.Problem);
    }

    [Fact]
    public async Task Without_a_mismatch_there_is_nothing_to_explain() =>
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new MismatchExplainer(new FakeChatClient(FakeChatClient.Says("?"))).ExplainAsync("Acme", []));
}