using AgentLedger.Core.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.HasKey(gr => gr.Id);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(gr => gr.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(gr => gr.Lines).WithOne().HasForeignKey("GoodsReceiptId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(gr => gr.Lines).AutoInclude();
    }
}

public class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("GoodsReceiptLines");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ItemCode).HasMaxLength(50);
    }
}