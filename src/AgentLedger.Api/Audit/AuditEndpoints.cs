using System.Text.Json;
using AgentLedger.Api.Data;
using AgentLedger.Core.Audit;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Audit;

public static class AuditEndpoints
{
    public static void MapAuditEndpoints(this WebApplication app)
    {
        // Read-only. The newest 50 events; there is no endpoint that changes or deletes one.
        app.MapGet("/audit-log", async (string? actor, AgentLedgerDbContext db, CancellationToken ct) =>
        {
            var entries = await db.AuditLog
                .Where(a => actor == null || a.Actor == actor)
                .OrderByDescending(a => a.Id).Take(50).ToListAsync(ct);
            return entries.Select(AuditEntryDto.From);
        }).WithTags("Audit log");
    }
}

record AuditEntryDto(long Id, DateTimeOffset OccurredAt, string Actor, string Action,
    string EntityType, Guid EntityId, string Reason, JsonElement Details)
{
    public static AuditEntryDto From(AuditEntry a) => new(a.Id, a.OccurredAt, a.Actor, a.Action.ToString(),
        a.EntityType, a.EntityId, a.Reason, JsonSerializer.Deserialize<JsonElement>(a.Details));
}