using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class TenantSubscriptionConfiguration : IEntityTypeConfiguration<TenantSubscription>
{
    public void Configure(EntityTypeBuilder<TenantSubscription> builder)
    {
        builder.ToTable("TenantSubscriptions");

        builder.HasKey(s => s.Id);
        builder.HasAlternateKey(s => new { s.Id, s.TenantId })
            .HasName("AK_TenantSubscriptions_Id_TenantId");

        builder.Property(s => s.TenantId)
            .IsRequired();

        builder.Property(s => s.PlanId)
            .IsRequired();

        builder.Property(s => s.PlanPriceId);

        builder.Property(s => s.AgreedPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(s => s.Currency)
            .IsRequired()
            .HasMaxLength(3)
            .HasDefaultValue("EGP");

        builder.Property(s => s.PlanNameSnapshot)
            .IsRequired()
            .HasMaxLength(100)
            .HasDefaultValue("");

        builder.Property(s => s.BillingCycle)
            .IsRequired();

        builder.Property(s => s.MaxBranches);
        builder.Property(s => s.MaxStaff);
        builder.Property(s => s.MaxStaffPerBranch);
        builder.Property(s => s.MaxServices);
        builder.Property(s => s.MaxServicesPerBranch);
        builder.Property(s => s.MaxCounters);
        builder.Property(s => s.MaxCountersPerBranch);
        builder.Property(s => s.MaxMonthlyTickets);
        builder.Property(s => s.MaxMonthlyAppointments);

        builder.Property(s => s.TermsCapturedAt)
            .IsRequired();

        builder.Property(s => s.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(s => s.StartDate)
            .IsRequired();

        builder.Property(s => s.EndDate)
            .IsRequired();

        builder.Property(s => s.AutoRenew)
            .HasDefaultValue(true);

        builder.Property(s => s.WasTrial)
            .HasDefaultValue(false);

        builder.Property(s => s.CancelAtPeriodEnd)
            .HasDefaultValue(false);

        builder.Property(s => s.ScheduledCancellationRequestedByUserId)
            .HasMaxLength(450);

        builder.Property(s => s.ScheduledCancellationReason)
            .HasMaxLength(500);

        builder.Property(s => s.ExternalSubscriptionId)
            .HasMaxLength(255);

        builder.Property(s => s.CancellationReason)
            .HasMaxLength(500);

        builder.Property(s => s.CancellationSource)
            .HasConversion<string>()
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValue(Taboor_Domain.Entities.Billing.SubscriptionCancellationSource.Unknown);

        builder.Property(s => s.CreatedAt)
            .IsRequired();

        builder.Property(s => s.CurrentEntitlementId)
            .IsRequired()
            .HasDefaultValueSql("NEWID()");

        builder.Property(s => s.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();

        // Foreign Key Relationships
        builder.HasOne(s => s.Tenant)
            .WithMany()
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(s => s.Plan)
            .WithMany()
            .HasForeignKey(s => s.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(s => s.PlanPrice)
            .WithMany()
            .HasForeignKey(s => s.PlanPriceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(s => s.TermHistory)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // Performance Indexes
        builder.HasIndex(s => s.TenantId);
        builder.HasIndex(s => new { s.TenantId, s.Status });
        builder.HasIndex(s => new { s.Status, s.EndDate });
        builder.HasIndex(s => new { s.Status, s.TrialEndsAt });
        builder.HasIndex(s => new { s.CancelAtPeriodEnd, s.ScheduledCancellationEffectiveAt });
        builder.HasIndex(s => s.PlanPriceId);
        builder.HasIndex(s => s.CancellationInvoiceId)
            .HasDatabaseName("IX_TenantSubscriptions_CancellationInvoiceId")
            .HasFilter("[CancellationInvoiceId] IS NOT NULL");
        builder.HasIndex(s => s.TenantId)
            .IsUnique()
            .HasDatabaseName("UX_TenantSubscriptions_Tenant_ActiveOrTrialing")
            .HasFilter("[Status] IN ('Active', 'Trialing', 'PastDue')");
    }
}
