using System.Text.Json;
using AgentLedger.AI.Contracts;
using AgentLedger.Core.Contracts;

namespace AgentLedger.AI.Tests.Contracts;

public class PaymentTermsReaderTests
{
    private const string Net30 = "Invoices are due within 30 days of the invoice date (Net 30).";
    private const string TwoPercent = "If the Customer pays within 10 days of the invoice date, it may deduct a discount of 2% from the invoice total.";

    /// <summary>The contract has these two clauses, and the model says it read this.</summary>
    private static Task<PaymentTermsResult> Read(RawPaymentTerms answer, string payment = Net30, string discount = TwoPercent) =>
        new PaymentTermsReader(new FakeChatClient(FakeChatClient.Says(JsonSerializer.Serialize(answer, JsonSerializerOptions.Web))))
            .ReadAsync([new("acme.md", 5, "4. Payment terms", payment), new("acme.md", 6, "5. Early payment", discount)]);

    [Fact]
    public async Task Terms_that_we_can_verify_are_used()
    {
        var result = await Read(new(Net30, 30, 2m, 10, TwoPercent));

        Assert.Empty(result.Problems);
        Assert.Equal(new PaymentTerms(30, new EarlyPaymentDiscount(2m, 10)), result.Terms);
        Assert.Equal(["4. Payment terms", "5. Early payment"], result.UsedSources.Select(s => s.Heading));
    }

    [Fact]
    public async Task Days_may_be_written_as_words()
    {
        const string text = "The Customer settles each invoice no later than forty-five days after it was issued.";

        Assert.Equal(new PaymentTerms(45, null), (await Read(new(text, 45, null, null, null), payment: text)).Terms);
    }

    [Fact]
    public async Task Without_a_percentage_there_is_no_discount() =>
        Assert.Equal(new PaymentTerms(30, null), (await Read(new(Net30, 30, null, 30, Net30))).Terms); // a real answer of Llama 3.2

    public static TheoryData<string, RawPaymentTerms> WrongAnswers => new()
    {
        { "the quote is not in the contract", new("Payment is due after sixty days, as agreed.", 60, null, null, null) },
        { "does not say \"45 days\"", new(Net30, 45, null, null, null) },
        { "does not say \"? days\"", new(Net30, null, null, null, null) },
        { "does not say \"10%\"", new(Net30, 30, 10m, 2, TwoPercent) }, // both numbers are there, but swapped
    };

    [Theory]
    [MemberData(nameof(WrongAnswers))]
    public async Task What_we_cannot_verify_goes_to_a_person(string problem, RawPaymentTerms answer)
    {
        var result = await Read(answer);

        Assert.Null(result.Terms);
        Assert.Contains(result.Problems, p => p.Contains(problem));
    }

    [Theory]
    [InlineData("The Customer pays 30% of the order value when it orders and the rest within 60 days of the invoice date.", 60, "(30)")]
    [InlineData("Freight is payable within 30 days (Net 30). Storage is payable within 10 days.", 30, "(10)")]
    public async Task A_clause_with_more_numbers_than_we_used_goes_to_a_person(string text, int days, string unused)
    {
        var result = await Read(new(text, days, null, null, null), payment: text);

        Assert.Null(result.Terms);
        Assert.Contains(unused, Assert.Single(result.Problems));
    }

    [Fact]
    public async Task A_condition_on_the_discount_goes_to_a_person()
    {
        const string text = "A 2.5% discount applies to invoices above 100,000.00 INR that are paid within 7 days.";

        var result = await Read(new(Net30, 30, 2.5m, 7, text), discount: text);

        Assert.Null(result.Terms); // we do not know what "above" means here, so we do not calculate
        Assert.Contains("(100000)", Assert.Single(result.Problems));
    }

    [Fact]
    public async Task An_answer_that_is_not_JSON_goes_to_a_person()
    {
        var result = await new PaymentTermsReader(new FakeChatClient(FakeChatClient.Says("Net 30"))).ReadAsync([new("a.md", 1, "Payment", Net30)]);

        Assert.Null(result.Terms);
        Assert.Single(result.Problems);
    }

    [Fact]
    public async Task Without_a_contract_there_is_nothing_to_read()
    {
        var model = new FakeChatClient(FakeChatClient.Says("{}"));

        Assert.Null((await new PaymentTermsReader(model).ReadAsync([])).Terms);
        Assert.Equal(0, model.Calls);
    }
}