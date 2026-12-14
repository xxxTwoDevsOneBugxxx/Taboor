using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Infrastructure.Configurations;

public class PlatformSettingSectionConfiguration : IEntityTypeConfiguration<PlatformSettingSection>
{
    public void Configure(EntityTypeBuilder<PlatformSettingSection> builder)
    {
        builder.ToTable("PlatformSettingSections");

        builder.HasKey(x => x.SectionKey);

        builder.Property(x => x.SectionKey)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.Version)
            .IsRequired()
            .HasDefaultValue(1L);

        builder.Property(x => x.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.UpdatedByDisplayName)
            .HasMaxLength(200);

        builder.HasIndex(x => x.UpdatedAtUtc);
    }
}

public class PlatformSettingEntryConfiguration : IEntityTypeConfiguration<PlatformSettingEntry>
{
    public void Configure(EntityTypeBuilder<PlatformSettingEntry> builder)
    {
        builder.ToTable("PlatformSettingEntries");

        builder.HasKey(x => x.SettingKey);

        builder.Property(x => x.SettingKey)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.SectionKey)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.ValueType)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.SerializedValue)
            .IsRequired()
            .HasMaxLength(4000);

        builder.Property(x => x.Version)
            .IsRequired()
            .HasDefaultValue(1L);

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.UpdatedByDisplayName)
            .HasMaxLength(200);

        builder.HasOne(x => x.Section)
            .WithMany(s => s.Entries)
            .HasForeignKey(x => x.SectionKey)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.SectionKey);
        builder.HasIndex(x => x.UpdatedAtUtc);
    }
}
