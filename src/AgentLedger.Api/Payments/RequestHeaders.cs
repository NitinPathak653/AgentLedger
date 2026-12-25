using System.Text.RegularExpressions;

namespace AgentLedger.Api.Payments;

/// <summary>Reads and checks the two headers that every payment proposal must carry.</summary>
public static partial class RequestHeaders
{
    public const string RequestedBy = "X-Requested-By";
    public const string IdempotencyKey = "Idempotency-Key";
    public const string IdempotencyReplayed = "Idempotency-Replayed";

    /// <summary>Returns null if both headers are fine, otherwise the messages for a 400 response.</summary>
    public static Dictionary<string, string[]>? Validate(string? requestedBy, string? idempotencyKey)
    {
        var errors = new Dictionary<string, string[]>();

        if (requestedBy is null || !RequesterPattern().IsMatch(requestedBy))
            errors[RequestedBy] = ["Say who is asking, for example agent:ap-agent-1 or human:nitin."];
        if (idempotencyKey is null || !KeyPattern().IsMatch(idempotencyKey))
            errors[IdempotencyKey] = ["Send a unique key per payment request (1 to 100 letters, digits, '-' or '_'), for example a GUID."];

        return errors.Count == 0 ? null : errors;
    }

    [GeneratedRegex(@"\A(agent|human):[a-z0-9-]{1,60}\z")]
    private static partial Regex RequesterPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,100}\z")]
    private static partial Regex KeyPattern();
}