using Microsoft.Extensions.AI;

namespace AgentLedger.AI.Tests;

/// <summary>
/// Stands in for the embedding model. It counts words: every word adds 1 to one of the numbers.
/// So texts with the same words are close to each other. It knows nothing about meaning,
/// but it always gives the same vector for the same text, and that is what a test needs.
/// </summary>
public sealed class FakeEmbeddingGenerator(int dimensions = 768) : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly List<string> _texts = [];

    public IReadOnlyList<string> Texts => _texts; // everything it was sent
    public Exception? Error { get; init; }        // set it to play "Ollama is not running"

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (Error is not null) return Task.FromException<GeneratedEmbeddings<Embedding<float>>>(Error);

        var texts = values.ToList();
        lock (_texts) _texts.AddRange(texts);
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(texts.Select(t => new Embedding<float>(CountWords(t)))));
    }

    private float[] CountWords(string text)
    {
        var vector = new float[dimensions];
        foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', ':', '#'], StringSplitOptions.RemoveEmptyEntries))
            vector[word.Aggregate(17, (hash, letter) => (hash * 31 + letter) % 1_000_003) % dimensions]++;
        return vector;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}