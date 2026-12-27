using AgentLedger.AI.Contracts;

namespace AgentLedger.AI.Tests.Contracts;

public class GroundingTests
{
    private const string Text = "The Customer settles each invoice no later than\nforty-five days after it was issued. It isn't late before that.";

    [Theory]
    [InlineData("The Customer settles each invoice no later than forty-five days after it was issued.", true)] // a line break is not a difference
    [InlineData("the customer SETTLES each invoice", true)]
    [InlineData("It isn’t late before that.", true)]                 // another kind of apostrophe
    [InlineData("The Customer settles each invoice no later than 45 days after it was issued.", false)] // almost is not a quote
    [InlineData("Invoices are due within 30 days.", false)]           // invented
    [InlineData("forty-five days", false)]                            // too short to prove anything
    [InlineData("", false)]
    public void A_quote_must_be_in_the_text_word_for_word(string quote, bool expected) =>
        Assert.Equal(expected, Grounding.IsQuoteFrom(quote, Text));

    [Theory]
    [InlineData("within forty-five days", new[] { 45 })]
    [InlineData("Thirty days, or twenty one", new[] { 30, 21 })]
    [InlineData("seven days and 14 days", new[] { 7, 14 })]
    [InlineData("above 100,000.00 INR", new[] { 100000 })]
    [InlineData("if one party often tends to wait", new int[0])] // no 10 in "often", and a single "one" is not a number
    public void Numbers_are_found_as_digits_and_as_words(string text, int[] expected) =>
        Assert.Equal(expected.Select(n => (decimal)n).Order(), Grounding.NumbersIn(text).Order());

    [Theory]
    [InlineData(14, " days", true)]
    [InlineData(4, " days", false)]  // the end of 14
    [InlineData(1.5, "%", true)]
    [InlineData(5, "%", false)]      // the end of 1.5
    [InlineData(14, "%", false)]     // the right number with the wrong unit
    public void A_number_must_have_the_right_unit(double number, string unit, bool expected) =>
        Assert.Equal(expected, Grounding.Says("A discount of 1.5% applies within fourteen days.", (decimal)number, unit));
}