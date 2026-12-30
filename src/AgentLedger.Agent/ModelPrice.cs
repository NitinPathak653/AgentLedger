using System.Globalization;

namespace AgentLedger.Agent;

/// <summary>What a model costs, in US dollars per million tokens. A local model costs nothing per token.</summary>
public sealed record ModelPrice(decimal InputPerMillion, decimal OutputPerMillion)
{
    public static readonly ModelPrice Free = new(0m, 0m);

    public decimal Of(long inputTokens, long outputTokens) =>
        (inputTokens * InputPerMillion + outputTokens * OutputPerMillion) / 1_000_000m;

    public static ModelPrice FromEnvironment() => new(Read("AGENTLEDGER_PRICE_INPUT"), Read("AGENTLEDGER_PRICE_OUTPUT"));

    private static decimal Read(string name)
    {
        var text = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrEmpty(text)) return 0m;
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new ArgumentException($"{name} must be a price such as 0.10, but it is '{text}'.");
    }
}