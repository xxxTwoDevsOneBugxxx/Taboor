using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public sealed class UserDailyActivityConfiguration : IEntityTypeConfiguration<UserDailyActivity>
{
    public void Configure(EntityTypeBuilder<UserDailyActivity> builder)
    {
        builder.ToTable("UserDailyActivities");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.UserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.ActivityDateCairo).IsRequired();
        builder.Property(x => x.FirstSeenAtUtc).IsRequired();
        builder.Property(x => x.LastSeenAtUtc).IsRequired();
        builder.Property(x => x.TouchCount).IsRequired();

        builder.HasIndex(x => new { x.UserId, x.ActivityDateCairo }).IsUnique();
        builder.HasIndex(x => x.ActivityDateCairo);
    }
}

public sealed class FeatureDailyUsageConfiguration : IEntityTypeConfiguration<FeatureDailyUsage>
{
    public void Configure(EntityTypeBuilder<FeatureDailyUsage> builder)
    {
        builder.ToTable("FeatureDailyUsages");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FeatureKey).IsRequired().HasMaxLength(100);
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.UsageDateCairo).IsRequired();
        builder.Property(x => x.FirstUsedAtUtc).IsRequired();
        builder.Property(x => x.LastUsedAtUtc).IsRequired();
        builder.Property(x => x.EventCount).IsRequired();

        builder.HasIndex(x => new { x.FeatureKey, x.TenantId, x.UsageDateCairo }).IsUnique();
        builder.HasIndex(x => new { x.UsageDateCairo, x.FeatureKey });
    }
}

public sealed class AnalyticsCoverageStateConfiguration : IEntityTypeConfiguration<AnalyticsCoverageState>
{
    public void Configure(EntityTypeBuilder<AnalyticsCoverageState> builder)
    {
        builder.ToTable("AnalyticsCoverageStates");
        builder.HasKey(x => x.Key);

        builder.Property(x => x.Key).IsRequired().HasMaxLength(64);
        builder.Property(x => x.StartedAtUtc).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
    }
}
