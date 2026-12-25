using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Tests;

public class FinanceAssistantTests
{
    private static FakeChatClient ModelThatSays(string text, ChatFinishReason? reason = null) =>
        new(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
        {
            FinishReason = reason ?? ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 20 },
        });

    [Fact]
    public async Task The_rules_go_first_as_system_and_the_question_second_as_user()
    {
        var model = ModelThatSays("Pay within 30 days.");

        await new FinanceAssistant(model).AskAsync("What does Net 30 mean?");

        Assert.Equal([ChatRole.System, ChatRole.User], model.Messages.Select(m => m.Role));
        Assert.Equal(FinanceAssistant.SystemPrompt, model.Messages[0].Text);
        Assert.Equal("What does Net 30 mean?", model.Messages[1].Text);
    }

    [Fact]
    public async Task Every_call_has_temperature_zero_and_an_output_limit()
    {
        var model = ModelThatSays("Pay within 30 days.");

        await new FinanceAssistant(model).AskAsync("What does Net 30 mean?");

        Assert.Equal(0f, model.Options?.Temperature);
        Assert.Equal(200, model.Options?.MaxOutputTokens);
    }

    [Fact]
    public async Task The_answer_comes_back_trimmed_and_with_its_token_counts()
    {
        var answer = await new FinanceAssistant(ModelThatSays("  Pay within 30 days.\n")).AskAsync("What does Net 30 mean?");

        Assert.Equal(new AiAnswer("Pay within 30 days.", InputTokens: 100, OutputTokens: 20, Truncated: false), answer);
    }

    [Fact]
    public async Task An_answer_cut_off_by_the_limit_is_marked_as_truncated()
    {
        var answer = await new FinanceAssistant(ModelThatSays("Pay within", ChatFinishReason.Length)).AskAsync("What does Net 30 mean?");

        Assert.True(answer.Truncated);
    }

    [Fact]
    public async Task An_empty_answer_is_an_error()
    {
        var assistant = new FinanceAssistant(ModelThatSays("  "));

        await Assert.ThrowsAsync<InvalidOperationException>(() => assistant.AskAsync("What does Net 30 mean?"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_question_never_reaches_the_model(string question)
    {
        var model = ModelThatSays("Hello!");

        await Assert.ThrowsAsync<ArgumentException>(() => new FinanceAssistant(model).AskAsync(question));
        Assert.Equal(0, model.Calls);
    }
}