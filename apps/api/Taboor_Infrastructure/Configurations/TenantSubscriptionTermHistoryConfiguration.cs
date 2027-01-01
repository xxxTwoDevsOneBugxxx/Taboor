using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class TenantSubscriptionTermHistoryConfiguration : IEntityTypeConfiguration<TenantSubscriptionTermHistory>
{
    public void Configure(EntityTypeBuilder<TenantSubscriptionTermHistory> builder)
    {
        builder.ToTable("TenantSubscriptionTermHistories");

        builder.HasKey(h => h.Id);

        builder.Property(h => h.TenantSubscriptionId)
            .IsRequired();

        builder.Property(h => h.EntitlementId);

        builder.Property(h => h.TenantId)
            .IsRequired();

        builder.Property(h => h.PlanId)
            .IsRequired();

        builder.Property(h => h.PlanNameSnapshot)
            .HasMaxLength(100);

        builder.Property(h => h.AgreedPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(h => h.Currency)
            .IsRequired()
            .HasMaxLength(3)
            .HasDefaultValue("EGP");

        builder.Property(h => h.BillingCycle)
            .IsRequired();

        builder.Property(h => h.ChangeType)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(h => h.ActorUserId)
            .HasMaxLength(450);

        builder.Property(h => h.Reason)
            .HasMaxLength(500);

        builder.HasOne(h => h.TenantSubscription)
            .WithMany(s => s.TermHistory)
            .HasForeignKey(h => h.TenantSubscriptionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(h => h.TenantSubscriptionId);
        builder.HasIndex(h => new { h.TenantSubscriptionId, h.SupersededAt });
        builder.HasIndex(h => h.PlanId);
        builder.HasIndex(h => h.TenantId);
        builder.HasIndex(h => new { h.TenantId, h.SupersededAt });
    }
}
