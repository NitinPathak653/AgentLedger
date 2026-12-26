using AgentLedger.AI.Contracts;
using AgentLedger.Api.Contracts;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class ContractDocumentConfiguration : IEntityTypeConfiguration<ContractDocument>
{
    public void Configure(EntityTypeBuilder<ContractDocument> builder)
    {
        builder.HasKey(d => d.Id);
        builder.Property(d => d.FileName).HasMaxLength(200);
        builder.Property(d => d.Sha256).HasMaxLength(64).IsFixedLength();
        builder.Property(d => d.Recipe).HasMaxLength(200);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(d => d.VendorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(d => new { d.VendorId, d.FileName }).IsUnique();
    }
}

public class ContractChunkConfiguration : IEntityTypeConfiguration<ContractChunk>
{
    public void Configure(EntityTypeBuilder<ContractChunk> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Heading).HasMaxLength(200);
        builder.Property(c => c.Embedding).HasColumnType($"vector({TextEmbedder.Dimensions})");
        builder.HasOne<ContractDocument>().WithMany().HasForeignKey(c => c.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(c => c.VendorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.DocumentId, c.Number }).IsUnique();
    }
}