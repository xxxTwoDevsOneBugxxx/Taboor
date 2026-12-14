using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;

namespace Taboor_Infrastructure.Configurations;

public sealed class SupportCategoryConfiguration : IEntityTypeConfiguration<SupportCategory>
{
    public void Configure(EntityTypeBuilder<SupportCategory> builder)
    {
        builder.ToTable("SupportCategories");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.NameEn).IsRequired().HasMaxLength(120);
        builder.Property(x => x.NameAr).IsRequired().HasMaxLength(120);
        builder.Property(x => x.DescriptionEn).HasMaxLength(400);
        builder.Property(x => x.DescriptionAr).HasMaxLength(400);
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => new { x.IsActive, x.DisplayOrder });
    }
}

public sealed class SupportTeamConfiguration : IEntityTypeConfiguration<SupportTeam>
{
    public void Configure(EntityTypeBuilder<SupportTeam> builder)
    {
        builder.ToTable("SupportTeams");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.NameEn).IsRequired().HasMaxLength(120);
        builder.Property(x => x.NameAr).IsRequired().HasMaxLength(120);
        builder.Property(x => x.DescriptionEn).HasMaxLength(400);
        builder.Property(x => x.DescriptionAr).HasMaxLength(400);
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasMany(x => x.Members).WithOne().HasForeignKey(m => m.TeamId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Categories).WithOne().HasForeignKey(c => c.TeamId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SupportTeamMemberConfiguration : IEntityTypeConfiguration<SupportTeamMember>
{
    public void Configure(EntityTypeBuilder<SupportTeamMember> builder)
    {
        builder.ToTable("SupportTeamMembers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AgentUserId).IsRequired().HasMaxLength(450);
        builder.HasIndex(x => new { x.TeamId, x.AgentUserId }).IsUnique();
        builder.HasIndex(x => x.AgentUserId);
    }
}

public sealed class SupportTeamCategoryConfiguration : IEntityTypeConfiguration<SupportTeamCategory>
{
    public void Configure(EntityTypeBuilder<SupportTeamCategory> builder)
    {
        builder.ToTable("SupportTeamCategories");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.TeamId, x.CategoryId }).IsUnique();
    }
}

public sealed class SupportAgentProfileConfiguration : IEntityTypeConfiguration<SupportAgentProfile>
{
    public void Configure(EntityTypeBuilder<SupportAgentProfile> builder)
    {
        builder.ToTable("SupportAgentProfiles");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.UserId).HasMaxLength(450);
        builder.Property(x => x.PresenceStatus).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.PreferredPresenceStatus).IsRequired().HasConversion<string>().HasMaxLength(20).HasDefaultValue(SupportPresenceStatus.Available);
        builder.HasIndex(x => new { x.IsEligible, x.PresenceStatus });
        builder.HasMany(x => x.Specializations).WithOne().HasForeignKey(s => s.AgentUserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SupportAgentCategoryConfiguration : IEntityTypeConfiguration<SupportAgentCategory>
{
    public void Configure(EntityTypeBuilder<SupportAgentCategory> builder)
    {
        builder.ToTable("SupportAgentCategories");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AgentUserId).IsRequired().HasMaxLength(450);
        builder.HasIndex(x => new { x.AgentUserId, x.CategoryId }).IsUnique();
    }
}

public sealed class SupportAgentPreferenceConfiguration : IEntityTypeConfiguration<SupportAgentPreference>
{
    public void Configure(EntityTypeBuilder<SupportAgentPreference> builder)
    {
        builder.ToTable("SupportAgentPreferences");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.UserId).HasMaxLength(450);
        builder.Property(x => x.PreferredView).IsRequired().HasConversion<string>().HasMaxLength(16);
    }
}

public sealed class SupportTicketConfiguration : IEntityTypeConfiguration<SupportTicket>
{
    public void Configure(EntityTypeBuilder<SupportTicket> builder)
    {
        builder.ToTable("SupportTickets");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TicketNumber).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Subject).IsRequired().HasMaxLength(500);
        builder.Property(x => x.Description).IsRequired();
        builder.Property(x => x.OwnerUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.CreatedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.AssignedAgentId).HasMaxLength(450);
        builder.Property(x => x.Source).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Priority).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.LastReopenReason).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => x.TicketNumber).IsUnique();
        builder.HasIndex(x => new { x.OwnerUserId, x.Status, x.LastActivityAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.Status, x.LastActivityAtUtc });
        builder.HasIndex(x => new { x.AssignedAgentId, x.Status, x.LastActivityAtUtc });
        builder.HasIndex(x => new { x.AssignedTeamId, x.Status, x.LastActivityAtUtc });
        builder.HasIndex(x => new { x.IsArchived, x.Status, x.Priority, x.LastActivityAtUtc });
        builder.HasIndex(x => new { x.Status, x.AutoCloseAtUtc });
        builder.HasIndex(x => new { x.Status, x.ClosedAtUtc, x.IsArchived });
        builder.HasIndex(x => new { x.Status, x.FirstResponseBreached, x.FirstResponseDueAtUtc });
        builder.HasIndex(x => new { x.Status, x.ResolutionBreached, x.ResolutionDueAtUtc });

        builder.HasOne<SupportCategory>()
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SupportTicketMessageConfiguration : IEntityTypeConfiguration<SupportTicketMessage>
{
    public void Configure(EntityTypeBuilder<SupportTicketMessage> builder)
    {
        builder.ToTable("SupportTicketMessages");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.SenderUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.MessageType).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.Body).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.RedactedByUserId).HasMaxLength(450);
        builder.Property(x => x.RedactionReason).HasMaxLength(500);

        builder.HasIndex(x => new { x.TicketId, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.TicketId, x.MessageType, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.TicketId, x.SenderUserId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.HasMany(x => x.Attachments)
            .WithOne()
            .HasForeignKey(a => a.MessageId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class SupportTicketAttachmentConfiguration : IEntityTypeConfiguration<SupportTicketAttachment>
{
    public void Configure(EntityTypeBuilder<SupportTicketAttachment> builder)
    {
        builder.ToTable("SupportTicketAttachments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UploadedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.OriginalFileName).IsRequired().HasMaxLength(260);
        builder.Property(x => x.StorageKey).IsRequired().HasMaxLength(260);
        builder.Property(x => x.ContentType).IsRequired().HasMaxLength(150);
        builder.Property(x => x.AttachmentType).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.ScanStatus).IsRequired().HasConversion<string>().HasMaxLength(24);

        builder.HasIndex(x => x.TicketId);
        builder.HasIndex(x => x.MessageId);
        builder.HasIndex(x => new { x.IsExpired, x.ExpiresAtUtc });
    }
}

public sealed class SupportTicketReadStateConfiguration : IEntityTypeConfiguration<SupportTicketReadState>
{
    public void Configure(EntityTypeBuilder<SupportTicketReadState> builder)
    {
        builder.ToTable("SupportTicketReadStates");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).IsRequired().HasMaxLength(450);
        builder.HasIndex(x => new { x.TicketId, x.UserId }).IsUnique();
        builder.HasIndex(x => x.UserId);
    }
}

public sealed class SupportTicketLinkConfiguration : IEntityTypeConfiguration<SupportTicketLink>
{
    public void Configure(EntityTypeBuilder<SupportTicketLink> builder)
    {
        builder.ToTable("SupportTicketLinks");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EntityType).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.EntityId).IsRequired().HasMaxLength(128);
        builder.Property(x => x.DisplayLabel).IsRequired().HasMaxLength(250);
        builder.Property(x => x.CreatedByUserId).IsRequired().HasMaxLength(450);
        builder.HasIndex(x => new { x.TicketId, x.EntityType, x.EntityId }).IsUnique();
    }
}

public sealed class SupportRelatedTicketConfiguration : IEntityTypeConfiguration<SupportRelatedTicket>
{
    public void Configure(EntityTypeBuilder<SupportRelatedTicket> builder)
    {
        builder.ToTable("SupportRelatedTickets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RelationType).IsRequired().HasMaxLength(32);
        builder.Property(x => x.CreatedByUserId).IsRequired().HasMaxLength(450);
        builder.HasIndex(x => new { x.TicketId, x.RelatedTicketId }).IsUnique();
    }
}

public sealed class SupportCannedResponseConfiguration : IEntityTypeConfiguration<SupportCannedResponse>
{
    public void Configure(EntityTypeBuilder<SupportCannedResponse> builder)
    {
        builder.ToTable("SupportCannedResponses");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.OwnerUserId).HasMaxLength(450);
        builder.Property(x => x.TitleEn).IsRequired().HasMaxLength(160);
        builder.Property(x => x.TitleAr).IsRequired().HasMaxLength(160);
        builder.Property(x => x.BodyEn).IsRequired();
        builder.Property(x => x.BodyAr).IsRequired();
        builder.HasIndex(x => new { x.OwnerUserId, x.IsActive });
    }
}

public sealed class SupportSavedViewConfiguration : IEntityTypeConfiguration<SupportSavedView>
{
    public void Configure(EntityTypeBuilder<SupportSavedView> builder)
    {
        builder.ToTable("SupportSavedViews");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.OwnerUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(100);
        builder.Property(x => x.FiltersJson).IsRequired();
        builder.Property(x => x.PreferredView).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(x => x.OwnerUserId);
    }
}

public sealed class SupportTicketCsatConfiguration : IEntityTypeConfiguration<SupportTicketCsat>
{
    public void Configure(EntityTypeBuilder<SupportTicketCsat> builder)
    {
        builder.ToTable("SupportTicketCsats");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.OwnerUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.Comment).HasMaxLength(1000);
        builder.HasIndex(x => x.TicketId).IsUnique();
        builder.HasIndex(x => x.SubmittedAtUtc);
    }
}

public sealed class SupportTemporaryAccessRequestConfiguration : IEntityTypeConfiguration<SupportTemporaryAccessRequest>
{
    public void Configure(EntityTypeBuilder<SupportTemporaryAccessRequest> builder)
    {
        builder.ToTable("SupportTemporaryAccessRequests");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RequestingAgentId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.RequestedScopes).IsRequired().HasMaxLength(500);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.ReviewedByUserId).HasMaxLength(450);
        builder.Property(x => x.RevokedByUserId).HasMaxLength(450);
        builder.Property(x => x.ReviewNote).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => new { x.TicketId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.Status, x.ExpiresAtUtc });
        builder.HasIndex(x => new { x.RequestingAgentId, x.TenantId, x.Status, x.ExpiresAtUtc });
    }
}

public sealed class SupportSettingsConfiguration : IEntityTypeConfiguration<SupportSettings>
{
    public void Configure(EntityTypeBuilder<SupportSettings> builder)
    {
        builder.ToTable("SupportSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TimezoneId).IsRequired().HasMaxLength(64);
        builder.Property(x => x.WorkingHoursJson).IsRequired();
        builder.Property(x => x.HolidaysJson).IsRequired();
        builder.Property(x => x.SlaTargetsJson).IsRequired();
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();
    }
}

public sealed class PlatformNotificationConfiguration : IEntityTypeConfiguration<PlatformNotification>
{
    public void Configure(EntityTypeBuilder<PlatformNotification> builder)
    {
        builder.ToTable("PlatformNotifications");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RecipientUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.EventType).IsRequired().HasMaxLength(80);
        builder.Property(x => x.TitleEn).IsRequired().HasMaxLength(200);
        builder.Property(x => x.TitleAr).IsRequired().HasMaxLength(200);
        builder.Property(x => x.BodyEn).IsRequired().HasMaxLength(600);
        builder.Property(x => x.BodyAr).IsRequired().HasMaxLength(600);
        builder.Property(x => x.DeepLink).HasMaxLength(300);
        builder.Property(x => x.ModuleKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.EntityType).HasMaxLength(64);
        builder.Property(x => x.EntityId).HasMaxLength(128);
        builder.Property(x => x.DeduplicationKey).HasMaxLength(160);

        builder.HasIndex(x => new { x.RecipientUserId, x.IsRead, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.RecipientUserId, x.DeduplicationKey })
            .IsUnique()
            .HasFilter("[DeduplicationKey] IS NOT NULL");
    }
}

public sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("NotificationPreferences");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.EventType).IsRequired().HasMaxLength(80);
        builder.HasIndex(x => new { x.UserId, x.EventType }).IsUnique();
    }
}

public sealed class NotificationDeliveryLogConfiguration : IEntityTypeConfiguration<NotificationDeliveryLog>
{
    public void Configure(EntityTypeBuilder<NotificationDeliveryLog> builder)
    {
        builder.ToTable("NotificationDeliveryLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Channel).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });
        builder.HasIndex(x => x.NotificationId);
    }
}
