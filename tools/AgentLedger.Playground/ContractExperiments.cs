using AgentLedger.AI.Contracts;
using Microsoft.Extensions.AI;

namespace AgentLedger.Playground;

/// <summary>Step 10: chunks and embeddings, without an API or a database.</summary>
public class ContractExperiments(TextEmbedder embedder, IChatClient chat)
{
    /// <summary>What does a vector look like, and which sentences are close to each other?</summary>
    public async Task SimilarAsync()
    {
        string[] sentences =
        [
            "Invoices are due within 30 days of the invoice date.",
            "The Customer settles each bill no later than one month after it was issued.",
            "The invoice price of the desk is 30 EUR.",
            "Trucks are booked at least 48 hours in advance.",
        ];
        var vectors = await embedder.EmbedDocumentsAsync(sentences);

        Console.WriteLine($"{vectors[0].Length} numbers: {string.Join(", ", vectors[0].Take(5).Select(x => x.ToString("F4")))}, ...\n");
        Console.WriteLine($"Compared with: {sentences[0]}");
        for (var i = 1; i < sentences.Length; i++)
            Console.WriteLine($"  {TextEmbedder.CosineSimilarity(vectors[0], vectors[i]):F3}  {sentences[i]}");
    }

    /// <summary>Shows how a file is cut. No model is needed.</summary>
    public static void Chunks(string path)
    {
        foreach (var chunk in ContractChunker.Split(File.ReadAllText(path)))
            Console.WriteLine($"{ContractChunker.EstimateTokens(chunk.ForEmbedding),4} tokens  {chunk.Heading,-28} {chunk.Text[..Math.Min(60, chunk.Text.Length)].ReplaceLineEndings(" ")}...");
    }

    /// <summary>A complete vector search in ten lines: every clause of one file, sorted by similarity to a question.</summary>
    public async Task NearestAsync(string path, string question)
    {
        var chunks = ContractChunker.Split(File.ReadAllText(path));
        var vectors = await embedder.EmbedDocumentsAsync(chunks.Select(c => c.ForEmbedding).ToList());
        var asked = await embedder.EmbedQuestionAsync(question);

        Console.WriteLine($"Question: {question}");
        foreach (var (similarity, chunk) in vectors.Select((v, i) => (TextEmbedder.CosineSimilarity(asked, v), chunks[i]))
                     .OrderByDescending(x => x.Item1).Take(4))
            Console.WriteLine($"  {similarity:F3}  {chunk.Heading}: {chunk.Text[..Math.Min(90, chunk.Text.Length)]}...");
    }

        /// <summary>Step 11: search, read, check. The same as the API does, but with a file instead of a database.</summary>
    public async Task AskAsync(string path, string question)
    {
        var sources = await FindAsync(path, question, 5);
        Console.WriteLine($"Question: {question}\nThe model reads: {string.Join(" | ", sources.Select(s => s.Heading))}\n");

        var answer = await new ContractAssistant(chat).AnswerAsync(question, sources);

        Console.WriteLine($"{answer.Outcome}: {answer.Answer ?? answer.Problem ?? "the contract does not say it"}");
        if (answer.Source is { } source) Console.WriteLine($"  \"{answer.Quote}\"\n  {source.FileName}, {source.Heading}");
        Console.WriteLine($"[{answer.InputTokens} tokens in, {answer.OutputTokens} out]");
    }

    /// <summary>Step 11: the payment terms as numbers, or the reasons why a person has to read them.</summary>
    public async Task TermsAsync(string path)
    {
        var sources = new List<ContractSource>();
        foreach (var question in PaymentTermsReader.Questions)
            sources.AddRange(await FindAsync(path, question, 3));

        var result = await new PaymentTermsReader(chat).ReadAsync(sources.Distinct().OrderBy(s => s.Number).ToList());

        Console.WriteLine($"The model says:   {result.Raw}");
        Console.WriteLine($"Our code accepts: {result.Terms?.ToString() ?? "nothing, a person has to read it"}");
        foreach (var problem in result.Problems) Console.WriteLine($"  - {problem}");
    }

    private async Task<List<ContractSource>> FindAsync(string path, string question, int count)
    {
        var chunks = ContractChunker.Split(File.ReadAllText(path));
        var vectors = await embedder.EmbedDocumentsAsync(chunks.Select(c => c.ForEmbedding).ToList());
        var asked = await embedder.EmbedQuestionAsync(question);

        return chunks.Select((c, i) => new ContractSource(Path.GetFileName(path), i + 1, c.Heading, c.Text))
            .OrderByDescending(s => TextEmbedder.CosineSimilarity(asked, vectors[s.Number - 1])).Take(count).ToList();
    }
}