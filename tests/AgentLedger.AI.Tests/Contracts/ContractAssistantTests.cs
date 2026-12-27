using System.Text.Json;
using AgentLedger.AI.Contracts;
using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Tests.Contracts;

public class ContractAssistantTests
{
    private const string Question = "Is there a discount for paying early?";

    private static readonly ContractSource[] Sources =
    [
        new("brightline.md", 5, "4. Payment terms", "The Customer settles each invoice no later than forty-five days after it was issued."),
        new("brightline.md", 6, "5. Early payment", "Settlement within 14 days entitles the Customer to a reduction of 3% on the invoiced amount."),
    ];

    private static ChatResponse Says(string quote, bool found, string? answer) =>
        FakeChatClient.Says(JsonSerializer.Serialize(new RawContractAnswer(quote, "", "", found, answer), JsonSerializerOptions.Web));

    private static Task<ContractAnswer> Ask(ChatResponse answer, string question = Question) =>
        new ContractAssistant(new FakeChatClient(answer)).AnswerAsync(question, Sources);

    [Fact]
    public async Task A_good_answer_gets_its_source_from_our_code()
    {
        var answer = await Ask(Says(Sources[1].Text, true, "Yes, 3% if we pay within 14 days."));

        Assert.Equal(AnswerOutcome.Answered, answer.Outcome);
        Assert.Equal("Yes, 3% if we pay within 14 days.", answer.Answer);
        Assert.Equal(Sources[1], answer.Source); // nobody asked the model for it
        Assert.Equal((100, 20), (answer.InputTokens, answer.OutputTokens));
    }

    [Fact]
    public async Task Not_found_shows_neither_the_closest_sentence_nor_an_answer()
    {
        var answer = await Ask(Says(Sources[0].Text, false, "No discount is mentioned."));

        Assert.Equal(AnswerOutcome.NotFound, answer.Outcome);
        Assert.Null(answer.Answer);
        Assert.Null(answer.Quote);
    }

    [Theory]
    [InlineData("A discount of 5% applies to all early payments.", "Yes, 5%.", "quote is not in the contract")]
    [InlineData("Settlement within 14 days entitles the Customer to a reduction of 3% on the invoiced amount.", "Yes, 3% within 10 days.", "not in the quote: 10")]
    [InlineData("Settlement within 14 days entitles the Customer to a reduction of 3% on the invoiced amount.", " ", "empty")]
    public async Task An_answer_that_we_cannot_verify_is_refused(string quote, string text, string problem)
    {
        var answer = await Ask(Says(quote, true, text));

        Assert.Equal(AnswerOutcome.Unverified, answer.Outcome);
        Assert.Null(answer.Answer);
        Assert.Contains(problem, answer.Problem);
    }

    [Theory]
    [InlineData("not JSON", "stop")]
    [InlineData("""{"step4_found":true,"step5_answer":"Yes"}""", "length")]
    public async Task An_incomplete_answer_is_refused(string text, string reason) =>
        Assert.Equal(AnswerOutcome.Unverified, (await Ask(FakeChatClient.Says(text, new ChatFinishReason(reason)))).Outcome);

    [Fact]
    public async Task Numbers_may_be_words_in_the_contract_and_may_come_from_the_question()
    {
        var answer = await Ask(Says(Sources[0].Text, true, "No, after 60 days it is too late: we have 45 days."), "Can we pay after 60 days?");

        Assert.Equal(AnswerOutcome.Answered, answer.Outcome);
    }

    [Fact]
    public async Task The_model_gets_our_rules_and_only_these_clauses()
    {
        var model = new FakeChatClient(Says("", false, null));

        await new ContractAssistant(model).AnswerAsync(Question, Sources);

        Assert.Equal([ChatRole.System, ChatRole.User], model.Messages.Select(m => m.Role));
        Assert.Equal($"<clauses>\n4. Payment terms\n{Sources[0].Text}\n\n5. Early payment\n{Sources[1].Text}\n</clauses>\n\nQuestion: {Question}", model.Messages[1].Text);
        Assert.Equal(0f, model.Options?.Temperature);
    }

    [Fact]
    public async Task Without_clauses_the_model_is_not_asked()
    {
        var model = new FakeChatClient(Says("", true, "Net 30, as usual."));

        var answer = await new ContractAssistant(model).AnswerAsync(Question, []);

        Assert.Equal(AnswerOutcome.NotFound, answer.Outcome);
        Assert.Equal(0, model.Calls);
    }
}