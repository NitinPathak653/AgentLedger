using AgentLedger.Core.Purchasing;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.HasKey(po => po.Id);
        builder.Property(po => po.PoNumber).HasMaxLength(50);
        builder.HasIndex(po => po.PoNumber).IsUnique();
        builder.Property(po => po.Currency).HasMaxLength(3).IsFixedLength();

        // Every PO belongs to a vendor. Restrict: you cannot delete a vendor that still has POs.
        builder.HasOne<Vendor>().WithMany().HasForeignKey(po => po.VendorId).OnDelete(DeleteBehavior.Restrict);

        // The lines live in their own table and are deleted together with their PO.
        builder.HasMany(po => po.Lines).WithOne().HasForeignKey("PurchaseOrderId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(po => po.Lines).AutoInclude();
    }
}

public class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("PurchaseOrderLines");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ItemCode).HasMaxLength(50);
        builder.Property(l => l.Description).HasMaxLength(500);
        builder.ComplexProperty(l => l.UnitPrice, money =>
        {
            money.Property(m => m.Amount).HasColumnName("UnitPrice");
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3).IsFixedLength();
        });
    }
}