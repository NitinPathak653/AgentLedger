using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Purchasing;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Data;

public class AgentLedgerDbContext(DbContextOptions<AgentLedgerDbContext> options) : DbContext(options)
{
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<PaymentProposal> PaymentProposals => Set<PaymentProposal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Finds every IEntityTypeConfiguration<T> class in this project and applies it.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AgentLedgerDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every decimal column is numeric(19,4) unless a configuration says otherwise.
        configurationBuilder.Properties<decimal>().HavePrecision(19, 4);
    }
}