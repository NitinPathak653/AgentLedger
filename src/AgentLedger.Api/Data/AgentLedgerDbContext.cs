using AgentLedger.Core.Invoices;
using AgentLedger.Core.Ledger;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Purchasing;
using AgentLedger.Core.Vendors;
using AgentLedger.Api.Payments;
using AgentLedger.Core.Audit;
using AgentLedger.Api.Contracts;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Data;

public class AgentLedgerDbContext(DbContextOptions<AgentLedgerDbContext> options) : DbContext(options)
{
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<PaymentProposal> PaymentProposals => Set<PaymentProposal>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<AgentPolicy> AgentPolicies => Set<AgentPolicy>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<ContractDocument> ContractDocuments => Set<ContractDocument>();
    public DbSet<ContractChunk> ContractChunks => Set<ContractChunk>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("vector"); // pgvector: adds the column type "vector"
        // Finds every IEntityTypeConfiguration<T> class in this project and applies it.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AgentLedgerDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every decimal column is numeric(19,4) unless a configuration says otherwise.
        configurationBuilder.Properties<decimal>().HavePrecision(19, 4);
    }

        // Every SaveChanges and SaveChangesAsync call ends up in one of these two overloads.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RefuseAppendOnlyEdits();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RefuseAppendOnlyEdits();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>The ledger and the audit log are append-only: new rows yes, edits and deletes never.</summary>
    private void RefuseAppendOnlyEdits()
    {
        var edited = ChangeTracker.Entries()
            .Where(e => e.Entity is JournalEntry or LedgerEntry or AuditEntry)
            .Where(e => e.State is EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (edited.Count > 0)
            throw new InvalidOperationException("The ledger and the audit log are append-only. Add a new entry instead of changing or deleting one.");
    }
}