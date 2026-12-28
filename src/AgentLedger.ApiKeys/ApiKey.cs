using System.Security.Cryptography;
using System.Text;

namespace AgentLedger.ApiKeys;

/// <summary>One line of the guest list: whose key it is, and what the key may do. The key itself is not here.</summary>
public sealed class ApiKeyEntry
{
    public string Name { get; set; } = "";         // "agent:...", "human:..." or "service:..."
    public string Hash { get; set; } = "";
    public List<string> Scopes { get; set; } = [];
}

public static class ApiKey
{
    /// <summary>256 random bits. Nobody can guess that, and "al_" lets you recognise one of our keys in a log.</summary>
    public static string Create() => "al_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>The fingerprint that a server stores. There is no way back from it to the key.</summary>
    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}