using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class GlobalFeatureFlagConfiguration : IEntityTypeConfiguration<GlobalFeatureFlag>
{
    public void Configure(EntityTypeBuilder<GlobalFeatureFlag> builder)
    {
        builder.ToTable("GlobalFeatureFlags");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FeatureKey).IsRequired().HasMaxLength(100);
        builder.Property(x => x.RestrictionMode).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => x.FeatureKey).IsUnique().HasDatabaseName("UX_GlobalFeatureFlags_FeatureKey");
        builder.HasIndex(x => x.ExpiresAt).HasDatabaseName("IX_GlobalFeatureFlags_ExpiresAt");
    }
}

public class PlanFeatureEntitlementConfiguration : IEntityTypeConfiguration<PlanFeatureEntitlement>
{
    public void Configure(EntityTypeBuilder<PlanFeatureEntitlement> builder)
    {
        builder.ToTable("PlanFeatureEntitlements");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FeatureKey).IsRequired().HasMaxLength(100);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);

        builder.HasOne(x => x.Plan)
            .WithMany()
            .HasForeignKey(x => x.PlanId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.PlanId, x.FeatureKey })
            .IsUnique()
            .HasDatabaseName("UX_PlanFeatureEntitlements_PlanId_FeatureKey");
        builder.HasIndex(x => x.FeatureKey).HasDatabaseName("IX_PlanFeatureEntitlements_FeatureKey");
    }
}

public class TenantSubscriptionFeatureEntitlementConfiguration : IEntityTypeConfiguration<TenantSubscriptionFeatureEntitlement>
{
    public void Configure(EntityTypeBuilder<TenantSubscriptionFeatureEntitlement> builder)
    {
        builder.ToTable("TenantSubscriptionFeatureEntitlements");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FeatureKey).IsRequired().HasMaxLength(100);

        builder.HasOne(x => x.TenantSubscription)
            .WithMany()
            .HasForeignKey(x => x.TenantSubscriptionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.TenantSubscriptionId, x.FeatureKey })
            .IsUnique()
            .HasDatabaseName("UX_TenantSubFeatureEntitlements_SubId_FeatureKey");
        builder.HasIndex(x => new { x.TenantId, x.FeatureKey })
            .HasDatabaseName("IX_TenantSubFeatureEntitlements_TenantId_FeatureKey");
    }
}

public class TenantSubscriptionTermFeatureEntitlementConfiguration : IEntityTypeConfiguration<TenantSubscriptionTermFeatureEntitlement>
{
    public void Configure(EntityTypeBuilder<TenantSubscriptionTermFeatureEntitlement> builder)
    {
        builder.ToTable("TenantSubscriptionTermFeatureEntitlements");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FeatureKey).IsRequired().HasMaxLength(100);

        builder.HasOne(x => x.TermHistory)
            .WithMany()
            .HasForeignKey(x => x.TenantSubscriptionTermHistoryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.TenantSubscriptionTermHistoryId, x.FeatureKey })
            .IsUnique()
            .HasDatabaseName("UX_TenantSubTermFeatureEntitlements_TermId_FeatureKey");
    }
}

public class FeatureOverrideConfiguration : IEntityTypeConfiguration<FeatureOverride>
{
    public void Configure(EntityTypeBuilder<FeatureOverride> builder)
    {
        builder.ToTable("FeatureOverrides", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_FeatureOverrides_Scope_BranchId",
                "([Scope] = 'Tenant' AND [BranchId] IS NULL) OR ([Scope] = 'Branch' AND [BranchId] IS NOT NULL)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.FeatureKey).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Scope).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.State).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.RestrictionMode).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.RevocationReason).HasMaxLength(500);
        builder.Property(x => x.RevokedByUserId).HasMaxLength(450);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        // Composite FK (BranchId, TenantId) -> Branches(Id, TenantId) enforces cross-tenant branch integrity at DB level.
        builder.HasOne(x => x.Branch)
            .WithMany()
            .HasForeignKey(x => new { x.BranchId, x.TenantId })
            .HasPrincipalKey(b => new { b.Id, b.TenantId })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => new { x.FeatureKey, x.Scope, x.TenantId, x.BranchId })
            .IsUnique()
            .HasFilter("[IsActive] = 1")
            .HasDatabaseName("UX_FeatureOverrides_Active_Scope");

        builder.HasIndex(x => new { x.TenantId, x.IsActive, x.ExpiresAt })
            .HasDatabaseName("IX_FeatureOverrides_Tenant_Active_ExpiresAt");

        builder.HasIndex(x => new { x.BranchId, x.IsActive })
            .HasFilter("[BranchId] IS NOT NULL")
            .HasDatabaseName("IX_FeatureOverrides_Branch_Active");
    }
}

public class FeatureConfigVersionConfiguration : IEntityTypeConfiguration<FeatureConfigVersion>
{
    public void Configure(EntityTypeBuilder<FeatureConfigVersion> builder)
    {
        builder.ToTable("FeatureConfigVersions");
        builder.HasKey(x => x.ScopeKey);
        builder.Property(x => x.ScopeKey).IsRequired().HasMaxLength(100);
    }
}
