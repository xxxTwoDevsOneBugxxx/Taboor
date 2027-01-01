using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ActorUserId).HasMaxLength(450);
        builder.Property(x => x.ActorEmailSnapshot).HasMaxLength(256);
        builder.Property(x => x.ActorNameSnapshot).HasMaxLength(200);
        builder.Property(x => x.Action).IsRequired().HasMaxLength(100);
        builder.Property(x => x.EntityType).IsRequired().HasMaxLength(100);
        builder.Property(x => x.EntityId).IsRequired().HasMaxLength(200);
        builder.Property(x => x.TargetUserId).HasMaxLength(450);
        builder.Property(x => x.IpAddress).HasMaxLength(64);
        builder.Property(x => x.CorrelationId).HasMaxLength(128);
        builder.Property(x => x.Outcome).IsRequired().HasMaxLength(32);

        builder.Property(x => x.EventKey).HasMaxLength(120);
        builder.Property(x => x.ActionKey).HasMaxLength(40);
        builder.Property(x => x.ModuleKey).HasMaxLength(60);
        builder.Property(x => x.ResourceNameSnapshot).HasMaxLength(256);
        builder.Property(x => x.Scope).HasConversion<int>().HasDefaultValue(HistoryScope.Unknown);
        builder.Property(x => x.UserAgent).HasMaxLength(512);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.RetentionPolicyVersion).HasDefaultValue(1);
        builder.Property(x => x.InteractionId).HasMaxLength(128);

        builder.HasIndex(x => new { x.TargetUserId, x.CreatedAt });
        builder.HasIndex(x => new { x.ActorUserId, x.CreatedAt });
        builder.HasIndex(x => x.Action);
        builder.HasIndex(x => x.CreatedAt);

        builder.HasIndex(x => new { x.Scope, x.CreatedAt, x.Id })
            .HasDatabaseName("IX_AuditLogs_Scope_CreatedAt_Id")
            .IsDescending(false, true, false)
            .IncludeProperties(x => new
            {
                x.ActorUserId,
                x.ActorNameSnapshot,
                x.ActorEmailSnapshot,
                x.EventKey,
                x.ActionKey,
                x.ModuleKey,
                x.EntityType,
                x.EntityId,
                x.ResourceNameSnapshot,
                x.TargetUserId,
                x.TenantId,
                x.Outcome,
                x.Action
            });

        builder.HasIndex(x => new { x.Scope, x.ModuleKey, x.CreatedAt, x.Id })
            .HasDatabaseName("IX_AuditLogs_Scope_ModuleKey_CreatedAt_Id")
            .IsDescending(false, false, true, false);

        builder.HasIndex(x => new { x.Scope, x.ActionKey, x.CreatedAt, x.Id })
            .HasDatabaseName("IX_AuditLogs_Scope_ActionKey_CreatedAt_Id")
            .IsDescending(false, false, true, false);

        builder.HasIndex(x => new { x.Scope, x.ActorUserId, x.CreatedAt })
            .HasDatabaseName("IX_AuditLogs_Scope_ActorUserId_CreatedAt")
            .IsDescending(false, false, true);

        builder.HasIndex(x => new { x.EntityType, x.EntityId, x.CreatedAt })
            .HasDatabaseName("IX_AuditLogs_EntityType_EntityId_CreatedAt")
            .IsDescending(false, false, true);

        builder.HasIndex(x => x.RetentionExpiresAt)
            .HasDatabaseName("IX_AuditLogs_RetentionExpiresAt")
            .HasFilter("[RetentionExpiresAt] IS NOT NULL");

        builder.HasIndex(x => new { x.ActorUserId, x.InteractionId, x.ActionKey })
            .IsUnique()
            .HasDatabaseName("UX_AuditLogs_Interaction_View")
            .HasFilter("[ActorUserId] IS NOT NULL AND [InteractionId] IS NOT NULL AND [ActionKey] = 'view'");
    }
}
