using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentLedger.Agent;

/// <summary>Keeps every run as one JSON file: runs/2026-12-27/101502-INV-PO-1016-3fa9.json. The days are UTC.</summary>
public sealed class RunStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // for people: quotes and umlauts stay readable
        Converters = { new JsonStringEnumConverter() },
    };

    public static RunStore FromEnvironment() => new(Environment.GetEnvironmentVariable("AGENTLEDGER_RUNS") ?? "runs");

    /// <summary>
    /// A name for a new run. The task can contain an invoice number from a vendor, such as "HPW/26/340"
    /// or "../../x", so only letters and digits reach the file name.
    /// </summary>
    public static string NewId(string task, DateTimeOffset now)
    {
        var safe = new string(task.Take(40).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return $"{now.UtcDateTime:HHmmss}-{safe}-{Guid.NewGuid().ToString("N")[..4]}";
    }

    /// <summary>Called after every step. It writes a new file first and then swaps it in, so there is never half a file.</summary>
    public void Save(AgentRun run)
    {
        var day = Directory.CreateDirectory(DayFolder(DateOnly.FromDateTime(run.StartedAt.UtcDateTime)));
        var path = Path.Combine(day.FullName, $"{run.Id}.json");
        File.WriteAllText($"{path}.tmp", JsonSerializer.Serialize(run, Json));
        File.Move($"{path}.tmp", path, overwrite: true);
    }

    /// <summary>All runs of one day, oldest first.</summary>
    public List<AgentRun> Load(DateOnly day) => !Directory.Exists(DayFolder(day)) ? [] :
        Directory.GetFiles(DayFolder(day), "*.json")
            .Select(path => JsonSerializer.Deserialize<AgentRun>(File.ReadAllText(path), Json)!)
            .OrderBy(run => run.StartedAt).ToList();

    public long TokensOn(DateOnly day) => Load(day).Sum(run => run.InputTokens + run.OutputTokens);

    private string DayFolder(DateOnly day) => Path.Combine(folder, day.ToString("yyyy-MM-dd"));
}