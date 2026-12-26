using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Contracts;

/// <summary>Turns text into vectors, and checks what comes back before anybody stores it.</summary>
public class TextEmbedder(IEmbeddingGenerator<string, Embedding<float>> generator)
{
    /// <summary>How many numbers one vector has. Fixed by the model; the database column has the same size.</summary>
    public const int Dimensions = 768;

    /// <summary>nomic-embed-text reads 2,048 tokens. Ollama cuts off the rest without an error, so we refuse it first.</summary>
    public const int MaxCharacters = 6_000;

    /// <summary>For text that we store, to be found later. One vector per text, in the same order.</summary>
    public Task<IReadOnlyList<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default) =>
        EmbedAsync("search_document: ", texts, cancellationToken);

    /// <summary>For the question that we search with.</summary>
    public async Task<float[]> EmbedQuestionAsync(string question, CancellationToken cancellationToken = default) =>
        (await EmbedAsync("search_query: ", [question], cancellationToken))[0];

    private async Task<IReadOnlyList<float[]>> EmbedAsync(string task, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        if (texts.Count == 0) return [];
        if (texts.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("There is nothing to embed.", nameof(texts));
        if (texts.Any(t => t.Length > MaxCharacters))
            throw new ArgumentException($"A text is longer than {MaxCharacters} characters. Cut it into chunks first.", nameof(texts));

        var embeddings = await generator.GenerateAsync(texts.Select(t => task + t), cancellationToken: cancellationToken);

        if (embeddings.Count != texts.Count)
            throw new InvalidOperationException($"We sent {texts.Count} texts and got {embeddings.Count} vectors.");
        var vectors = embeddings.Select(e => e.Vector.ToArray()).ToList();
        if (vectors.Find(v => v.Length != Dimensions) is { } wrong)
            throw new InvalidOperationException($"A vector has {wrong.Length} numbers instead of {Dimensions}. Is this another embedding model?");
        if (vectors.Any(v => !v.All(float.IsFinite) || v.All(x => x == 0)))
            throw new InvalidOperationException("The model returned a vector that cannot be compared.");
        return vectors;
    }

    /// <summary>1 = same direction, 0 = nothing in common. Postgres calculates this for us later; here you can read how.</summary>
    public static double CosineSimilarity(float[] a, float[] b)
    {
        double product = 0, lengthA = 0, lengthB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            product += a[i] * b[i];
            lengthA += a[i] * a[i];
            lengthB += b[i] * b[i];
        }
        return product / (Math.Sqrt(lengthA) * Math.Sqrt(lengthB));
    }
}