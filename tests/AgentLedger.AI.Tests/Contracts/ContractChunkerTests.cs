using AgentLedger.AI.Contracts;

namespace AgentLedger.AI.Tests.Contracts;

public class ContractChunkerTests
{
    private const string Contract = """
        # Supply agreement: Acme

        Signed on 14 January 2025.

        ## 1. Payment terms

        Invoices are due within 30 days. The late fee is 1.5% per month.

        ## 2. Delivery

        Goods arrive within 3 days.
        """;

    /// <summary>One clause with numbered sentences, each about 25 tokens long.</summary>
    private static string LongClause(int sentences) =>
        "# T\n## Long\n" + string.Join(' ', Enumerable.Range(1, sentences).Select(i => $"Sentence number {i} is here only because we need a text that is long enough to be cut into several pieces."));

    [Fact]
    public void Every_clause_becomes_one_chunk()
    {
        var chunks = ContractChunker.Split(Contract);

        Assert.Equal(["Introduction", "1. Payment terms", "2. Delivery"], chunks.Select(c => c.Heading));
        Assert.Equal("Invoices are due within 30 days. The late fee is 1.5% per month.", chunks[1].Text);
    }

    [Fact]
    public void The_model_also_reads_the_title_and_the_heading() =>
        Assert.Equal("Supply agreement: Acme\n2. Delivery\nGoods arrive within 3 days.", ContractChunker.Split(Contract)[2].ForEmbedding);

    [Fact]
    public void Windows_line_endings_make_no_difference() =>
        Assert.Equal(ContractChunker.Split(Contract.ReplaceLineEndings("\n")), ContractChunker.Split(Contract.ReplaceLineEndings("\r\n")));

    [Fact]
    public void A_heading_without_text_is_skipped() =>
        Assert.Equal("B", Assert.Single(ContractChunker.Split("## A\n\n## B\ntext")).Heading);

    [Theory]
    [InlineData("")]
    [InlineData("# Only a title\n\n")]
    public void Without_text_there_are_no_chunks(string text) => Assert.Empty(ContractChunker.Split(text));

    [Fact]
    public void A_long_clause_is_cut_between_sentences_and_the_pieces_overlap()
    {
        var chunks = ContractChunker.Split(LongClause(60));

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.Equal("Long", c.Heading));
        Assert.All(chunks, c => Assert.InRange(ContractChunker.EstimateTokens(c.Text), 1, ContractChunker.MaxTokens));
        Assert.All(chunks, c => Assert.StartsWith("Sentence number", c.Text));
        Assert.All(chunks, c => Assert.EndsWith("pieces.", c.Text));
        for (var i = 1; i < chunks.Count; i++)
        {
            var firstSentence = chunks[i].Text[..(chunks[i].Text.IndexOf('.') + 1)];
            Assert.Contains(firstSentence, chunks[i - 1].Text); // the end of one piece is the start of the next
        }
    }

    [Fact]
    public void Nothing_is_lost_when_a_clause_is_cut()
    {
        var chunks = ContractChunker.Split(LongClause(60));

        Assert.All(Enumerable.Range(1, 60), i => Assert.Contains(chunks, c => c.Text.Contains($"Sentence number {i} is")));
    }

    [Fact]
    public void Text_without_any_full_stop_is_cut_by_length()
    {
        var chunks = ContractChunker.Split("## Table\n" + new string('x', 5_000));

        Assert.All(chunks, c => Assert.InRange(ContractChunker.EstimateTokens(c.Text), 1, ContractChunker.MaxTokens));
        Assert.Equal(5_000, chunks.Sum(c => c.Text.Length));
    }
}