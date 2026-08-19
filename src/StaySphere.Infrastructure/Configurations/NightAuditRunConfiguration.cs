using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class NightAuditRunConfiguration : IEntityTypeConfiguration<NightAuditRun>
{
    public void Configure(EntityTypeBuilder<NightAuditRun> builder)
    {
        builder.ToTable("NightAuditRuns");
        builder.HasKey(r => r.Id);

        // The idempotency guard itself — see NightAuditRun's doc comment.
        builder.HasIndex(r => new { r.PropertyId, r.BusinessDate }).IsUnique();
    }
}
