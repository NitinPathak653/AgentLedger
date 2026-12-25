using AgentLedger.Core.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditLog");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).UseIdentityAlwaysColumn(); // Postgres hands out 1, 2, 3, ...
        builder.Property(a => a.Actor).HasMaxLength(100);
        builder.Property(a => a.Action).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.EntityType).HasMaxLength(50);
        builder.Property(a => a.Reason).HasMaxLength(4000);
        builder.Property(a => a.Details).HasColumnType("jsonb");

        builder.HasIndex(a => new { a.EntityId, a.Id }); // "the whole story of this proposal, in order"
    }
}