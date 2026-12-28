using System.Text.Json;
using AgentLedger.ApiKeys;

namespace AgentLedger.Playground;

/// <summary>Step 13: makes an API key. The key is shown once; only its hash goes into a settings file.</summary>
public static class NewKey
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true };

    public static void Print(string name, IEnumerable<string> scopes)
    {
        var key = ApiKey.Create();
        var entry = new ApiKeyEntry { Name = name, Hash = ApiKey.Hash(key), Scopes = scopes.ToList() };

        Console.WriteLine($"For the caller. Nobody can show it to you again:\n\n{key}\n");
        Console.WriteLine($"For \"ApiKeys\" in the server's appsettings.Development.json:\n\n{JsonSerializer.Serialize(entry, Readable)}");
    }
}