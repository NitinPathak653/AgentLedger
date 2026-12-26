using System.Text.RegularExpressions;

namespace AgentLedger.AI.Contracts;

/// <summary>One piece of a contract, small enough to have one clear meaning.</summary>
/// <param name="Title">The title of the whole document, so that a piece still says where it is from.</param>
public sealed record TextChunk(string Title, string Heading, string Text)
{
    /// <summary>What the embedding model gets to read.</summary>
    public string ForEmbedding => $"{Title}\n{Heading}\n{Text}";
}

/// <summary>
/// Cuts a Markdown contract into pieces: one per clause ("## ..."). Only a clause that is too long
/// is cut further, between two sentences, and then the pieces overlap a little. Pure C#, no AI.
/// </summary>
public static partial class ContractChunker
{
    public const int MaxTokens = 500;
    public const int OverlapTokens = 50;

    /// <summary>Changes whenever we would cut differently. Stored with each document, see the ingestion service.</summary>
    public static readonly string Recipe = $"clauses-v1/{MaxTokens}/{OverlapTokens}";

    /// <summary>A rough rule: 4 characters are one token (Step 7). Good enough, because we stay far below the model's limit.</summary>
    public static int EstimateTokens(string text) => (text.Length + 3) / 4;

    public static IReadOnlyList<TextChunk> Split(string markdown)
    {
        var chunks = new List<TextChunk>();
        var title = "";
        var heading = "Introduction"; // for the text before the first clause
        var body = new List<string>();

        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith("## "))
            {
                FinishClause();
                heading = Shorten(line[3..]);
            }
            else if (line.StartsWith("# ") && title == "") title = Shorten(line[2..]);
            else body.Add(line);
        }
        FinishClause();
        return chunks;

        void FinishClause()
        {
            var text = string.Join('\n', body).Trim();
            body.Clear();
            if (text.Length > 0) // a heading without text says nothing
                chunks.AddRange(Pieces(text).Select(piece => new TextChunk(title, heading, piece)));
        }
    }

    private static string Shorten(string heading) => heading.Trim() is { Length: > 200 } text ? text[..200] : heading.Trim();

    private static IEnumerable<string> Pieces(string text)
    {
        if (EstimateTokens(text) <= MaxTokens) return [text];

        var pieces = new List<string>();
        var current = new List<string>(); // the sentences of the piece we are filling
        foreach (var sentence in SentenceEnd().Split(text).SelectMany(CutIfTooLong))
        {
            if (current.Count > 0 && Tokens(current) + EstimateTokens(sentence) > MaxTokens)
            {
                pieces.Add(string.Join(' ', current));
                // Start the next piece with the last sentences of this one: that is the overlap.
                while (current.Count > 0 && (Tokens(current) > OverlapTokens || Tokens(current) + EstimateTokens(sentence) > MaxTokens))
                    current.RemoveAt(0);
            }
            current.Add(sentence);
        }
        pieces.Add(string.Join(' ', current));
        return pieces;
    }

    private static int Tokens(List<string> sentences) => sentences.Sum(s => EstimateTokens(s) + 1); // + 1 for the space

    /// <summary>A "sentence" without an end, such as a huge table, is cut by length. Not pretty, but nothing is lost.</summary>
    private static IEnumerable<string> CutIfTooLong(string sentence) =>
        sentence.Chunk(MaxTokens * 4 - 4).Select(characters => new string(characters));

    /// <summary>The white space after a full stop, question mark or exclamation mark. "1.5%" has none, so it stays whole.</summary>
    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();
}