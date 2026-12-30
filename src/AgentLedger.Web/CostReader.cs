using System.Globalization;
using System.Text.Json;

namespace AgentLedger.Web;

public sealed record CostRow(DateOnly Day, string Model, int Runs, int NotFinished, long Tokens, double Seconds, decimal CostUsd);

/// <summary>Adds up the files that the agent writes into runs/ (Step 15). It reads only the numbers, never the texts.</summary>
public sealed class CostReader(string folder)
{
    private sealed record RunFile(string Model, string Status, long InputTokens, long OutputTokens, double Seconds, decimal CostUsd);

    public static CostReader FromEnvironment() => new(Environment.GetEnvironmentVariable("AGENTLEDGER_RUNS") ?? "runs");

    public List<CostRow> Load(DateOnly today, int days) =>
        Enumerable.Range(0, days).Select(back => today.AddDays(-back)).SelectMany(day => ReadDay(day)
            .GroupBy(run => run.Model).OrderBy(g => g.Key)
            .Select(g => new CostRow(day, g.Key, g.Count(), g.Count(r => r.Status != "Finished"),
                g.Sum(r => r.InputTokens + r.OutputTokens), g.Sum(r => r.Seconds), g.Sum(r => r.CostUsd)))).ToList();

    private IEnumerable<RunFile> ReadDay(DateOnly day)
    {
        var path = Path.Combine(folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return !Directory.Exists(path) ? [] :
            Directory.GetFiles(path, "*.json").Select(file => JsonSerializer.Deserialize<RunFile>(File.ReadAllText(file))!);
    }
}