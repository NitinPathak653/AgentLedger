using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Name).HasMaxLength(200);
        builder.Property(v => v.ApprovedBankAccount).HasMaxLength(34); // IBANs are at most 34 characters
        builder.HasIndex(v => v.Name).IsUnique();
    }
}