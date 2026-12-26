using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Data;

public static class AdvisoryLock
{
    /// <summary>
    /// Waits until no other transaction holds the lock with this name, then holds it until our
    /// transaction ends. Always lock in the same order (requester, then vendor): no deadlocks.
    /// </summary>
    public static Task LockAsync(this AgentLedgerDbContext db, string name, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))", ct);
}