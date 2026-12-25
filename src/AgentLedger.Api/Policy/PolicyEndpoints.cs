using AgentLedger.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Policy;

public static class PolicyEndpoints
{
    public static void MapPolicyEndpoints(this WebApplication app)
    {
        // Read-only: who may propose payments, and with which limits.
        app.MapGet("/agent-policies", async (AgentLedgerDbContext db, CancellationToken ct) =>
            await db.AgentPolicies
                .OrderBy(a => a.RequestedBy).ThenBy(a => a.Currency)
                .Select(a => new AgentPolicyDto(a.RequestedBy, a.Currency, a.HumanReviewThreshold,
                    a.MaxSinglePayment, a.DailyBudget, a.IsEnabled))
                .ToListAsync(ct)).WithTags("Agent policies");
    }
}

record AgentPolicyDto(string RequestedBy, string Currency, decimal HumanReviewThreshold,
    decimal MaxSinglePayment, decimal DailyBudget, bool IsEnabled);