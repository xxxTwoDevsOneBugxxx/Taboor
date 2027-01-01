using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class PlanPriceConfiguration : IEntityTypeConfiguration<PlanPrice>
{
    public void Configure(EntityTypeBuilder<PlanPrice> builder)
    {
        builder.ToTable("PlanPrices");

        builder.HasKey(pp => pp.Id);

        builder.Property(pp => pp.PlanId)
            .IsRequired();

        builder.Property(pp => pp.BillingCycle)
            .IsRequired();

        builder.Property(pp => pp.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(pp => pp.Currency)
            .IsRequired()
            .HasMaxLength(3)
            .HasDefaultValue("EGP");

        builder.Property(pp => pp.IsActive)
            .HasDefaultValue(true);

        builder.Property(pp => pp.CreatedAt)
            .IsRequired();

        builder.Property(pp => pp.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();

        builder.HasOne(pp => pp.Plan)
            .WithMany(p => p.Prices)
            .HasForeignKey(pp => pp.PlanId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(pp => new { pp.PlanId, pp.BillingCycle, pp.Currency })
            .IsUnique();
    }
}
