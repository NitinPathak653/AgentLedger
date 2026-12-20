using AgentLedger.Core.Invoices;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.HasKey(i => i.Id);
        builder.Property(i => i.InvoiceNumber).HasMaxLength(50);
        builder.Property(i => i.PoNumber).HasMaxLength(50);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);

        builder.ComplexProperty(i => i.Total, money =>
        {
            money.Property(m => m.Amount).HasColumnName("Total");
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3).IsFixedLength();
        });

        builder.HasOne<Vendor>().WithMany().HasForeignKey(i => i.VendorId).OnDelete(DeleteBehavior.Restrict);

        // Safety net for the duplicate-invoice rule: the database itself refuses
        // a second invoice with the same number from the same vendor.
        builder.HasIndex(i => new { i.VendorId, i.InvoiceNumber }).IsUnique();

        builder.HasMany(i => i.Lines).WithOne().HasForeignKey("InvoiceId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Lines).AutoInclude();
    }
}

public class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ToTable("InvoiceLines");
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