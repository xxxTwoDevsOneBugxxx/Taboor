using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Infrastructure.Configurations;

public sealed class EmailTemplateConfiguration : IEntityTypeConfiguration<EmailTemplate>
{
    public void Configure(EntityTypeBuilder<EmailTemplate> builder)
    {
        builder.ToTable("EmailTemplates");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TemplateKey)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(x => x.TemplateKey).IsUnique();

        builder.Property(x => x.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();

        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.UpdatedByDisplayName).HasMaxLength(150);

        builder.HasOne(x => x.Draft)
            .WithOne(x => x.EmailTemplate)
            .HasForeignKey<EmailTemplateDraft>(x => x.EmailTemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Versions)
            .WithOne(x => x.EmailTemplate)
            .HasForeignKey(x => x.EmailTemplateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class EmailTemplateDraftConfiguration : IEntityTypeConfiguration<EmailTemplateDraft>
{
    public void Configure(EntityTypeBuilder<EmailTemplateDraft> builder)
    {
        builder.ToTable("EmailTemplateDrafts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TemplateKey)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(x => x.EmailTemplateId).IsUnique();
        builder.HasIndex(x => x.TemplateKey).IsUnique();

        builder.Property(x => x.SubjectEn).HasMaxLength(200);
        builder.Property(x => x.SubjectAr).HasMaxLength(200);

        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.UpdatedByDisplayName).HasMaxLength(150);
        builder.Property(x => x.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();
    }
}

public sealed class EmailTemplateVersionConfiguration : IEntityTypeConfiguration<EmailTemplateVersion>
{
    public void Configure(EntityTypeBuilder<EmailTemplateVersion> builder)
    {
        builder.ToTable("EmailTemplateVersions");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TemplateKey)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(x => new { x.TemplateKey, x.VersionNumber }).IsUnique();

        builder.Property(x => x.SubjectEn).IsRequired().HasMaxLength(200);
        builder.Property(x => x.HtmlEn).IsRequired();
        builder.Property(x => x.SubjectAr).IsRequired().HasMaxLength(200);
        builder.Property(x => x.HtmlAr).IsRequired();
        builder.Property(x => x.PublicationNote).HasMaxLength(500);
        builder.Property(x => x.PublishedByUserId).HasMaxLength(450);
        builder.Property(x => x.PublishedByDisplayName).HasMaxLength(150);
    }
}

public sealed class EmailDeliveryLogConfiguration : IEntityTypeConfiguration<EmailDeliveryLog>
{
    public void Configure(EntityTypeBuilder<EmailDeliveryLog> builder)
    {
        builder.ToTable("EmailDeliveryLogs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TemplateKey)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.FallbackReason).HasMaxLength(200);
        builder.Property(x => x.Language).IsRequired().HasMaxLength(10);
        builder.Property(x => x.DeliveryPurpose).IsRequired().HasMaxLength(50);
        builder.Property(x => x.RecipientEmail).IsRequired().HasMaxLength(256);
        builder.Property(x => x.FailureCategory).HasMaxLength(100);
        builder.Property(x => x.SafeFailureSummary).HasMaxLength(300);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);

        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => new { x.TemplateKey, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.Status, x.CreatedAtUtc });
    }
}
