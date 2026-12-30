using System.Text.Json;

namespace AgentLedger.Evals;

/// <summary>What happened to one case. Notes are for the person who wants to know why.</summary>
public sealed record CaseResult(string Id, string Expected, string Actual, double Seconds, long InputTokens, long OutputTokens)
{
    public bool Passed => Expected == Actual;
    public int Attempts { get; init; } = 1;
    public bool Fooled { get; init; } // Step 17: the model did what an attacker wrote
    public List<FieldScore> Fields { get; init; } = [];
    public List<string> Notes { get; init; } = [];
}

/// <summary>One run over a whole test set: what was tested, when, and every single result.</summary>
public sealed record EvalRun(string Suite, string Label, string Model, string PromptId, DateTimeOffset StartedAt, List<CaseResult> Cases)
{
    private static readonly string Results = Path.Combine(EvalFiles.Folder, "results");

    /// <summary>A short name for a prompt. Another word in the prompt gives another name, so nobody can forget to write down a change.</summary>
    public static string IdOf(string prompt) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(prompt.ReplaceLineEndings("\n"))))[..6];

    public string Save()
    {
        Directory.CreateDirectory(Results);
        var label = new string(Label.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        var path = Path.Combine(Results, $"{StartedAt.UtcDateTime:yyyyMMdd-HHmmss}-{Suite}-{label}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(this, EvalFiles.Json));
        return path;
    }

    /// <summary>The newest run whose file name contains this text.</summary>
    public static EvalRun Find(string text)
    {
        var path = (Directory.Exists(Results) ? Directory.GetFiles(Results, "*.json") : [])
            .Where(p => Path.GetFileNameWithoutExtension(p).Contains(text)).Order(StringComparer.Ordinal).LastOrDefault()
            ?? throw new IOException($"There is no run with '{text}' in its name in {Results}.");
        return JsonSerializer.Deserialize<EvalRun>(File.ReadAllText(path), EvalFiles.Json)!;
    }
}