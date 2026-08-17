using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Position).IsRequired().HasMaxLength(100);

        builder.ComplexProperty(e => e.HourlyRate, money =>
        {
            money.Property(m => m.Amount).HasColumnName("HourlyRateAmount").HasColumnType("decimal(18,2)");
            money.Property(m => m.Currency).HasColumnName("HourlyRateCurrency").HasMaxLength(3);
        });

        builder.HasOne<Property>().WithMany().HasForeignKey(e => e.PropertyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.PropertyId, e.UserId }).IsUnique();
    }
}
