using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ProviderReference).HasMaxLength(200);
        builder.Property(p => p.Last4).HasMaxLength(4);
        builder.Property(p => p.Brand).HasMaxLength(50);
        builder.Property(p => p.IdempotencyKey).IsRequired().HasMaxLength(200);

        builder.ComplexProperty(p => p.Amount, money =>
        {
            money.Property(m => m.Amount).HasColumnName("Amount").HasColumnType("decimal(18,2)");
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3);
        });

        builder.ComplexProperty(p => p.RefundedAmount, money =>
        {
            money.Property(m => m.Amount).HasColumnName("RefundedAmount").HasColumnType("decimal(18,2)");
            money.Property(m => m.Currency).HasColumnName("RefundedCurrency").HasMaxLength(3);
        });

        builder.HasOne<Folio>().WithMany().HasForeignKey(p => p.FolioId).OnDelete(DeleteBehavior.Restrict);

        // What makes a retried checkout idempotent instead of double-charging (see docs/adr and
        // the Security table in the plan): a replay with the same key hits this constraint and the
        // service returns the original stored result instead of inserting a second Payment.
        builder.HasIndex(p => new { p.TenantId, p.IdempotencyKey }).IsUnique();
    }
}
