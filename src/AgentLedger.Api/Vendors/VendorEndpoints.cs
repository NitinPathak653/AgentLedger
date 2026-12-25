using AgentLedger.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Vendors;

public static class VendorEndpoints
{
    public static void MapVendorEndpoints(this WebApplication app)
    {
        app.MapGet("/vendors", async (AgentLedgerDbContext db, CancellationToken ct) =>
            await db.Vendors
                .OrderBy(v => v.Name)
                .Select(v => new VendorDto(v.Id, v.Name, v.ApprovedBankAccount, v.BankAccountChangedAt, v.IsActive))
                .ToListAsync(ct)).WithTags("Vendors");
    }
}

record VendorDto(Guid Id, string Name, string ApprovedBankAccount, DateTimeOffset BankAccountChangedAt, bool IsActive);