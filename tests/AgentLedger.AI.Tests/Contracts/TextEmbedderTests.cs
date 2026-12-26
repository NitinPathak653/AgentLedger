using AgentLedger.AI.Contracts;

namespace AgentLedger.AI.Tests.Contracts;

public class TextEmbedderTests
{
    [Fact]
    public async Task Stored_texts_and_questions_get_different_prefixes()
    {
        var model = new FakeEmbeddingGenerator();
        var embedder = new TextEmbedder(model);

        await embedder.EmbedDocumentsAsync(["Net 30", "Net 14"]);
        await embedder.EmbedQuestionAsync("When do we pay?");

        Assert.Equal(["search_document: Net 30", "search_document: Net 14", "search_query: When do we pay?"], model.Texts);
    }

    [Fact]
    public async Task A_vector_of_another_model_is_refused()
    {
        var embedder = new TextEmbedder(new FakeEmbeddingGenerator(dimensions: 1024));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => embedder.EmbedQuestionAsync("Net 30"));

        Assert.Contains("1024 numbers instead of 768", error.Message);
    }

    [Fact]
    public async Task A_text_that_the_model_would_cut_off_is_refused()
    {
        var model = new FakeEmbeddingGenerator();

        await Assert.ThrowsAsync<ArgumentException>(() => new TextEmbedder(model).EmbedDocumentsAsync([new string('x', 6_001)]));

        Assert.Empty(model.Texts); // refused before the model was asked
    }

    [Fact]
    public async Task An_empty_text_is_refused() =>
        await Assert.ThrowsAsync<ArgumentException>(() => new TextEmbedder(new FakeEmbeddingGenerator()).EmbedQuestionAsync("  "));

    [Fact]
    public async Task No_texts_need_no_model()
    {
        var offline = new FakeEmbeddingGenerator { Error = new HttpRequestException() };

        Assert.Empty(await new TextEmbedder(offline).EmbedDocumentsAsync([]));
    }

    [Theory]
    [InlineData(1, 0, 1)]   // same direction
    [InlineData(5, 0, 1)]   // longer, but still the same direction
    [InlineData(0, 1, 0)]   // at a right angle: nothing in common
    [InlineData(-1, 0, -1)] // opposite direction
    public void Similarity_depends_only_on_the_direction(float x, float y, double expected) =>
        Assert.Equal(expected, TextEmbedder.CosineSimilarity([1, 0], [x, y]), precision: 6);
}