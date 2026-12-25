using System.Security.Cryptography;
using System.Text.Json;

namespace AgentLedger.Api.Payments;

/// <summary>
/// Remembers the answer we gave to a request, so a retry gets the same answer
/// instead of a second proposal. This is about HTTP, not about accounting, so it lives in Api.
/// </summary>
public class IdempotencyRecord
{
    public Guid Id { get; private set; }
    public string RequestedBy { get; private set; } = null!;
    public string Key { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public Guid ProposalId { get; private set; }
    public string ResponseJson { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    private IdempotencyRecord() { } // for EF Core

    public IdempotencyRecord(string requestedBy, string key, string requestHash,
        Guid proposalId, string responseJson, DateTimeOffset createdAt)
    {
        Id = Guid.CreateVersion7();
        RequestedBy = requestedBy;
        Key = key;
        RequestHash = requestHash;
        ProposalId = proposalId;
        ResponseJson = responseJson;
        CreatedAt = createdAt;
    }

    /// <summary>A fingerprint of the request body: the same body always gives the same 64 characters.</summary>
    public static string Hash(ProposePaymentRequest request) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
}