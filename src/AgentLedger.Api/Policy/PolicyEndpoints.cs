using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AgentLedger.Api.Data;
using AgentLedger.Core.Audit;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Policy;

public static class PolicyEndpoints
{
    public static void MapPolicyEndpoints(this WebApplication app)
    {
        // Who may propose payments, and with which limits.
        app.MapGet("/agent-policies", async (AgentLedgerDbContext db, CancellationToken ct) =>
            await db.AgentPolicies
                .OrderBy(a => a.RequestedBy).ThenBy(a => a.Currency)
                .Select(a => new AgentPolicyDto(a.RequestedBy, a.Currency, a.HumanReviewThreshold,
                    a.MaxSinglePayment, a.DailyBudget, a.IsEnabled))
                .ToListAsync(ct)).WithTags("Agent policies");

        // Step 19: the kill switch. For people only, like every endpoint without ForTools().
        app.MapPost("/agent-policies/switch", SwitchAsync).WithTags("Agent policies");
    }

    /// <summary>Switches all currencies of one agent on or off. It does not change a limit.</summary>
    private static async Task<IResult> SwitchAsync(SwitchAgentRequest request, ClaimsPrincipal caller,
        AgentLedgerDbContext db, TimeProvider clock, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"requester:{request.Agent}", ct); // a proposal that is being decided right now ends first (Step 6)

        var policies = await db.AgentPolicies.Where(a => a.RequestedBy == request.Agent).ToListAsync(ct);
        if (policies.Count == 0) return Results.NotFound();

        foreach (var policy in policies.Where(p => p.IsEnabled != request.Enabled))
        {
            if (request.Enabled) policy.Enable();
            else policy.Disable();
            db.AuditLog.Add(AuditTrail.Switched(policy, caller.Identity!.Name!, request.Reason, clock.GetUtcNow()));
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }
}

public sealed record SwitchAgentRequest
{
    [Required] public required string Agent { get; init; }
    public required bool Enabled { get; init; }
    [Required, StringLength(1000, MinimumLength = 5)] public required string Reason { get; init; }
}

record AgentPolicyDto(string RequestedBy, string Currency, decimal HumanReviewThreshold,
    decimal MaxSinglePayment, decimal DailyBudget, bool IsEnabled);