using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Infrastructure.Configurations;

public sealed class PlatformAnnouncementConfiguration : IEntityTypeConfiguration<PlatformAnnouncement>
{
    public void Configure(EntityTypeBuilder<PlatformAnnouncement> builder)
    {
        builder.ToTable("PlatformAnnouncements");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TitleEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ContentEn).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.ContentAr).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.TargetCompanyIdsJson).HasMaxLength(4000);
        builder.Property(x => x.TargetPlanIdsJson).HasMaxLength(4000);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(64);
        builder.Property(x => x.CreatedByDisplayName).HasMaxLength(200);
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(64);
        builder.Property(x => x.UpdatedByDisplayName).HasMaxLength(200);
        builder.Property(x => x.PublishedByUserId).HasMaxLength(64);
        builder.Property(x => x.PublishedByDisplayName).HasMaxLength(200);
        builder.Property(x => x.ConcurrencyStamp).HasMaxLength(64).IsRequired().IsConcurrencyToken();
        builder.HasIndex(x => new { x.Status, x.ScheduledAtUtc });
        builder.HasIndex(x => x.CreatedAtUtc);
    }
}

public sealed class PlatformAnnouncementDeliveryConfiguration : IEntityTypeConfiguration<PlatformAnnouncementDelivery>
{
    public void Configure(EntityTypeBuilder<PlatformAnnouncementDelivery> builder)
    {
        builder.ToTable("PlatformAnnouncementDeliveries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RecipientUserId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(32).IsRequired();
        builder.HasOne(x => x.Announcement)
            .WithMany(a => a.Deliveries)
            .HasForeignKey(x => x.AnnouncementId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.AnnouncementId, x.RecipientUserId, x.Channel }).IsUnique();
    }
}

public sealed class LegalDocumentConfiguration : IEntityTypeConfiguration<LegalDocument>
{
    public void Configure(EntityTypeBuilder<LegalDocument> builder)
    {
        builder.ToTable("LegalDocuments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.DraftTitleEn).HasMaxLength(200);
        builder.Property(x => x.DraftTitleAr).HasMaxLength(200);
        builder.Property(x => x.DraftHtmlEn);
        builder.Property(x => x.DraftHtmlAr);
        builder.Property(x => x.DraftSummary).HasMaxLength(500);
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(64);
        builder.Property(x => x.UpdatedByDisplayName).HasMaxLength(200);
        builder.Property(x => x.ConcurrencyStamp).HasMaxLength(64).IsRequired().IsConcurrencyToken();
        builder.HasIndex(x => x.Category).IsUnique();
    }
}

public sealed class LegalDocumentVersionConfiguration : IEntityTypeConfiguration<LegalDocumentVersion>
{
    public void Configure(EntityTypeBuilder<LegalDocumentVersion> builder)
    {
        builder.ToTable("LegalDocumentVersions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TitleEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.HtmlEn).IsRequired();
        builder.Property(x => x.HtmlAr).IsRequired();
        builder.Property(x => x.Summary).HasMaxLength(500);
        builder.Property(x => x.PublishedByUserId).HasMaxLength(64);
        builder.Property(x => x.PublishedByDisplayName).HasMaxLength(200);
        builder.HasOne(x => x.LegalDocument)
            .WithMany(d => d.Versions)
            .HasForeignKey(x => x.LegalDocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.Category, x.VersionNumber }).IsUnique();
    }
}

public sealed class LegalDocumentAcceptanceConfiguration : IEntityTypeConfiguration<LegalDocumentAcceptance>
{
    public void Configure(EntityTypeBuilder<LegalDocumentAcceptance> builder)
    {
        builder.ToTable("LegalDocumentAcceptances");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(64);
        builder.HasIndex(x => new { x.UserId, x.LegalDocumentVersionId }).IsUnique();
        builder.HasIndex(x => new { x.Category, x.VersionNumber });
    }
}

public sealed class MobileAppReleasePolicyConfiguration : IEntityTypeConfiguration<MobileAppReleasePolicy>
{
    public void Configure(EntityTypeBuilder<MobileAppReleasePolicy> builder)
    {
        builder.ToTable("MobileAppReleasePolicies");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.LatestVersion).HasMaxLength(64).IsRequired();
        builder.Property(x => x.MinimumSupportedVersion).HasMaxLength(64).IsRequired();
        builder.Property(x => x.StoreUrl).HasMaxLength(500).IsRequired();
        builder.Property(x => x.ReleaseNotesEn).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.ReleaseNotesAr).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.UpdateMessageEn).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.UpdateMessageAr).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.StoreConfirmedByUserId).HasMaxLength(64);
        builder.Property(x => x.StoreConfirmedByDisplayName).HasMaxLength(200);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(64);
        builder.Property(x => x.CreatedByDisplayName).HasMaxLength(200);
        builder.Property(x => x.ConcurrencyStamp).HasMaxLength(64).IsRequired().IsConcurrencyToken();
        builder.HasIndex(x => new { x.Platform, x.Status, x.ScheduledAtUtc });
        builder.HasIndex(x => new { x.Platform, x.CreatedAtUtc });
    }
}
