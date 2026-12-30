namespace AgentLedger.AI.Contracts;

/// <summary>One clause that the search found. The model reads heading and text; the rest is for us, to say where it is from.</summary>
public sealed record ContractSource(string FileName, int Number, string Heading, string Text)
{
    public static string ToPrompt(IEnumerable<ContractSource> sources) =>
        $"<clauses>\n{UntrustedText.WithoutMarkers(string.Join("\n\n", sources.Select(s => $"{s.Heading}\n{s.Text}")))}\n</clauses>";
}