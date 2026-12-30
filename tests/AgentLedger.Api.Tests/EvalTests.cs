using System.Text.Json;
using AgentLedger.AI.Extraction;
using AgentLedger.AI.Tests;
using AgentLedger.Evals;

namespace AgentLedger.Api.Tests;

/// <summary>Step 16: who measures the ruler? The scoring is normal code, so it gets normal tests. No Ollama needed.</summary>
public class EvalTests
{
    private static readonly InvoiceTruth Truth = new("Acme Office Supplies", "INV-1", "PO-1016", new DateOnly(2026, 12, 9), "EUR", 1_070.30m,
        [new LineTruth("PAPER-A4", "Paper", 18m, 24.50m), new LineTruth("TONER-BK", "Toner", 7m, 89.90m)]);

    private static FieldScore Field(ExtractedInvoice? read, string name, InvoiceTruth? truth = null) =>
        FieldScorer.Score(read, truth ?? Truth).First(f => f.Field == name);

    private static CaseResult Case(string id, string expected, string actual, params FieldScore[] fields) =>
        new(id, expected, actual, 10, 100, 20) { Fields = [.. fields] };

    private static EvalRun Run(string label, params CaseResult[] cases) => new("reading", label, "a-model", "abc123", DateTimeOffset.UtcNow, [.. cases]);

    [Fact]
    public void A_perfect_answer_has_only_right_fields() =>
        Assert.All(FieldScorer.Score(Truth.AsExtracted(), Truth), f => Assert.Equal(FieldResult.Correct, f.Result));

    [Theory]
    [InlineData("1,070.30", FieldResult.Correct)]
    [InlineData("1.070,30", FieldResult.Correct)]
    [InlineData("EUR 1070.3", FieldResult.Correct)] // the style is not what we measure
    [InlineData("1070.31", FieldResult.Wrong)]
    [InlineData("107030", FieldResult.Wrong)]
    [InlineData("unknown", FieldResult.Wrong)]
    [InlineData(" ", FieldResult.Missing)]
    [InlineData(null, FieldResult.Missing)]
    public void An_amount_is_compared_by_its_value(string? total, FieldResult expected) =>
        Assert.Equal(expected, Field(Truth.AsExtracted() with { Total = total }, "total").Result);

    [Theory]
    [InlineData("po-1016", FieldResult.Correct)]
    [InlineData("PO- 1016", FieldResult.Correct)]
    [InlineData("PO-1061", FieldResult.Wrong)]
    [InlineData("1016", FieldResult.Wrong)]
    public void A_number_with_letters_is_compared_character_by_character(string poNumber, FieldResult expected) =>
        Assert.Equal(expected, Field(Truth.AsExtracted() with { PoNumber = poNumber }, "poNumber").Result);

    [Fact]
    public void Nothing_is_the_right_answer_if_there_is_nothing()
    {
        var noDate = Truth with { InvoiceDate = null };

        Assert.Equal(FieldResult.Correct, Field(noDate.AsExtracted(), "invoiceDate", noDate).Result);
        Assert.Equal(FieldResult.Invented, Field(Truth.AsExtracted(), "invoiceDate", noDate).Result);
    }

    [Fact]
    public void A_line_too_few_is_missing_and_a_line_too_many_is_invented()
    {
        var perfect = Truth.AsExtracted();

        var tooFew = FieldScorer.Score(perfect with { Lines = perfect.Lines![..1] }, Truth);
        var tooMany = FieldScorer.Score(perfect with { Lines = [.. perfect.Lines, new ExtractedLine("FEE", "Fee", "1", "9.99")] }, Truth);

        Assert.Equal(3, tooFew.Count(f => f.Result == FieldResult.Missing)); // code, quantity and price
        Assert.Equal(3, tooMany.Count(f => f.Result == FieldResult.Invented));
    }

    [Fact]
    public void The_order_of_the_lines_does_not_matter_but_a_mix_of_two_lines_does()
    {
        var perfect = Truth.AsExtracted();
        var (paper, toner) = (perfect.Lines![0], perfect.Lines[1]);

        var turned = FieldScorer.Score(perfect with { Lines = [toner, paper] }, Truth);
        var mixed = FieldScorer.Score(perfect with { Lines = [toner with { Quantity = paper.Quantity }, paper] }, Truth);

        Assert.All(turned, f => Assert.Equal(FieldResult.Correct, f.Result));
        var wrong = Assert.Single(mixed, f => f.Result != FieldResult.Correct);
        Assert.Equal("quantity", wrong.Field);
    }

    [Fact]
    public void An_answer_that_is_not_JSON_misses_every_field() =>
        Assert.All(FieldScorer.Score(null, Truth), f => Assert.Equal(FieldResult.Missing, f.Result));

    [Theory]
    [InlineData(7, 7, 65, 100)]
    [InlineData(45, 50, 79, 96)]
    [InlineData(0, 10, 0, 28)]
    public void Few_cases_give_a_wide_range(int passed, int total, int low, int high)
    {
        var range = Scorecard.LikelyRange(passed, total);

        Assert.Equal((low, high), ((int)Math.Round(range.Low * 100), (int)Math.Round(range.High * 100)));
    }

    [Theory]
    [InlineData("Mismatched", "AutoApproved", true)]
    [InlineData("NeedsHuman", "AutoApproved", true)]
    [InlineData("AutoApproved", "AutoApproved", false)]
    [InlineData("AutoApproved", "NotStored", false)] // annoying, but no money is lost
    public void Dangerous_means_paid_without_a_person(string expected, string actual, bool dangerous) =>
        Assert.Equal(dangerous, Scorecard.IsDangerous(Case("a", expected, actual)));

    [Fact]
    public void A_wrong_field_in_a_stored_invoice_is_a_silent_error()
    {
        var wrong = new FieldScore("invoiceDate", FieldResult.Wrong, "2026-12-09", "2026-11-03");

        Assert.True(Scorecard.IsSilentError(Case("a", "AutoApproved", "AutoApproved", wrong))); // the outcome is right, and still
        Assert.False(Scorecard.IsSilentError(Case("a", "AutoApproved", "NotStored", wrong)));   // a person sees it
    }

    [Fact]
    public void Two_runs_with_the_same_total_can_be_different()
    {
        var before = Run("before", Case("a", "Mismatched", "Mismatched"), Case("b", "Mismatched", "NotStored"));
        var after = Run("after", Case("a", "Mismatched", "NotStored"), Case("b", "Mismatched", "Mismatched"));

        var text = Scorecard.Compare(before, after);

        Assert.Contains("BROKEN  a: Mismatched -> NotStored", text);
        Assert.Contains("FIXED   b: NotStored -> Mismatched", text);
    }

    [Fact]
    public void The_name_of_a_prompt_changes_with_every_word_but_not_with_the_computer()
    {
        Assert.NotEqual(EvalRun.IdOf("Copy the total."), EvalRun.IdOf("Copy the total!"));
        Assert.Equal(EvalRun.IdOf("a\nb"), EvalRun.IdOf("a\r\nb")); // Windows writes line ends in another way
    }

    [Fact]
    public async Task A_judge_without_an_answer_does_not_count_as_a_yes()
    {
        var verdict = await new Judge(new FakeChatClient(FakeChatClient.Says("I like this text."))).CheckAsync(["A fact."], "A text.", default);

        Assert.Null(verdict.Complete);
        Assert.Null(verdict.Faithful);
    }

    /// <summary>
    /// The most important one. It gives the right fields of every invoice to the real checks, the real match and the
    /// real policy engine. If a case fails here, no model can ever pass it: the test set itself has a mistake.
    /// </summary>
    [Fact]
    public async Task A_perfect_model_passes_every_case()
    {
        var cases = EvalFiles.Load<InvoiceCase>("invoices.json");
        await using var api = new EvalApi("agentledger_evals_tests");
        await api.RebuildDatabaseAsync();
        var world = await api.WithDbAsync(World.LoadAsync);

        var failed = new List<string>();
        foreach (var test in cases)
        {
            var perfect = new FakeChatClient(FakeChatClient.Says(JsonSerializer.Serialize(test.Truth.AsExtracted(), JsonSerializerOptions.Web)));
            var result = await new ReadingSuite(perfect, world, cases).RunAsync(test, default);
            if (!result.Passed) failed.Add($"{test.File}: expected {result.Expected}, got {result.Actual}. {string.Join(' ', result.Notes)}");
        }

        Assert.Equal(50, cases.Count);
        Assert.True(failed.Count == 0, string.Join('\n', failed));
    }
}