using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHistoryAndAuditLogsInfrastructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActionKey",
                table: "AuditLogs",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "BranchId",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EventKey",
                table: "AuditLogs",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "InteractionId",
                table: "AuditLogs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModuleKey",
                table: "AuditLogs",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "AuditLogs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResourceNameSnapshot",
                table: "AuditLogs",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RetentionExpiresAt",
                table: "AuditLogs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RetentionPolicyVersion",
                table: "AuditLogs",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Scope",
                table: "AuditLogs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                table: "AuditLogs",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_EntityType_EntityId_CreatedAt",
                table: "AuditLogs",
                columns: new[] { "EntityType", "EntityId", "CreatedAt" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_RetentionExpiresAt",
                table: "AuditLogs",
                column: "RetentionExpiresAt",
                filter: "[RetentionExpiresAt] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Scope_ActionKey_CreatedAt_Id",
                table: "AuditLogs",
                columns: new[] { "Scope", "ActionKey", "CreatedAt", "Id" },
                descending: new[] { false, false, true, false });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Scope_ActorUserId_CreatedAt",
                table: "AuditLogs",
                columns: new[] { "Scope", "ActorUserId", "CreatedAt" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Scope_CreatedAt_Id",
                table: "AuditLogs",
                columns: new[] { "Scope", "CreatedAt", "Id" },
                descending: new[] { false, true, false })
                .Annotation("SqlServer:Include", new[] { "ActorUserId", "ActorNameSnapshot", "ActorEmailSnapshot", "EventKey", "ActionKey", "ModuleKey", "EntityType", "EntityId", "ResourceNameSnapshot", "TargetUserId", "TenantId", "Outcome", "Action" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Scope_ModuleKey_CreatedAt_Id",
                table: "AuditLogs",
                columns: new[] { "Scope", "ModuleKey", "CreatedAt", "Id" },
                descending: new[] { false, false, true, false });

            migrationBuilder.CreateIndex(
                name: "UX_AuditLogs_Interaction_View",
                table: "AuditLogs",
                columns: new[] { "ActorUserId", "InteractionId", "ActionKey" },
                unique: true,
                filter: "[ActorUserId] IS NOT NULL AND [InteractionId] IS NOT NULL AND [ActionKey] = 'view'");

            // Provenance-strict legacy backfill: preserves all existing IDs, timestamps, actors, and JSON payloads.
            // Only deterministically known pre-Phase-4 Platform operations (verified by Action + EntityType provenance)
            // are promoted to Scope = 1 (Platform). Tenant.* prefixes and ambiguous rows remain Scope = 0 (Unknown).
            migrationBuilder.Sql(@"
UPDATE [AuditLogs]
SET
    [EventKey] = CASE
        WHEN [Action] = 'User.Created' AND [EntityType] = 'User' THEN 'users.created'
        WHEN [Action] = 'User.Updated' AND [EntityType] = 'User' THEN 'users.updated'
        WHEN [Action] = 'User.RolesUpdated' AND [EntityType] = 'User' THEN 'users.roles_updated'
        WHEN [Action] = 'User.Blocked' AND [EntityType] = 'User' THEN 'users.blocked'
        WHEN [Action] = 'User.BlockDurationUpdated' AND [EntityType] = 'User' THEN 'users.block_updated'
        WHEN [Action] = 'User.Unblocked' AND [EntityType] = 'User' THEN 'users.unblocked'
        WHEN [Action] = 'User.SoftDeleted' AND [EntityType] = 'User' THEN 'users.soft_deleted'
        WHEN [Action] = 'User.Restored' AND [EntityType] = 'User' THEN 'users.restored'
        WHEN [Action] = 'User.PermanentlyDeleted' AND [EntityType] = 'User' THEN 'users.permanently_deleted'
        WHEN [Action] = 'User.PasswordResetRequested' AND [EntityType] = 'User' THEN 'users.password_reset_requested'
        WHEN [Action] = 'User.EmailChanged' AND [EntityType] = 'User' THEN 'users.email_changed'
        WHEN [Action] = 'User.EmailChangeRequested' AND [EntityType] = 'PendingEmailChange' THEN 'users.email_change_requested'
        WHEN [Action] = 'User.EmailChangeCompleted' AND [EntityType] = 'PendingEmailChange' THEN 'users.email_change_completed'
        WHEN [Action] = 'User.SessionRevoked' AND [EntityType] = 'UserSession' THEN 'users.session_revoked'
        WHEN [Action] = 'User.AllSessionsRevoked' AND [EntityType] = 'User' THEN 'users.all_sessions_revoked'
        WHEN [Action] = 'User.MembershipAdded' AND [EntityType] = 'TenantMember' THEN 'users.membership_added'
        WHEN [Action] = 'User.MembershipUpdated' AND [EntityType] = 'TenantMember' THEN 'users.membership_updated'
        WHEN [Action] = 'User.MembershipRemoved' AND [EntityType] = 'TenantMember' THEN 'users.membership_removed'
        WHEN [Action] = 'User.InvitationAccepted' AND [EntityType] = 'UserInvitation' THEN 'users.invitation_accepted'
        WHEN [Action] = 'User.InvitationCancelled' AND [EntityType] = 'UserInvitation' THEN 'users.invitation_cancelled'
        WHEN [Action] = 'User.InvitationResent' AND [EntityType] = 'UserInvitation' THEN 'users.invitation_resent'
        WHEN [Action] = 'Plan.Created' AND [EntityType] = 'Plan' THEN 'plans.created'
        WHEN [Action] = 'Plan.Updated' AND [EntityType] = 'Plan' THEN 'plans.updated'
        WHEN [Action] = 'Plan.PricingUpdated' AND [EntityType] = 'Plan' THEN 'plans.pricing_updated'
        WHEN [Action] = 'Plan.LimitsUpdated' AND [EntityType] = 'Plan' THEN 'plans.limits_updated'
        WHEN [Action] = 'Plan.Activated' AND [EntityType] = 'Plan' THEN 'plans.activated'
        WHEN [Action] = 'Plan.Deactivated' AND [EntityType] = 'Plan' THEN 'plans.deactivated'
        WHEN [Action] = 'Plan.Deleted' AND [EntityType] = 'Plan' THEN 'plans.deleted'
        WHEN [Action] = 'Subscription.PlanChanged' AND [EntityType] = 'Plan' THEN 'subscriptions.plan_changed'
        WHEN [Action] = 'Subscription.RenewedKeepingTerms' AND [EntityType] = 'Plan' THEN 'subscriptions.renewed_keeping_terms'
        WHEN [Action] = 'Subscription.RenewedWithCurrentTerms' AND [EntityType] = 'Plan' THEN 'subscriptions.renewed_current_terms'
        ELSE [EventKey]
    END,
    [ActionKey] = CASE
        WHEN [Action] = 'User.Created' AND [EntityType] = 'User' THEN 'create'
        WHEN [Action] = 'User.Updated' AND [EntityType] = 'User' THEN 'update'
        WHEN [Action] = 'User.RolesUpdated' AND [EntityType] = 'User' THEN 'security'
        WHEN [Action] IN ('User.Blocked', 'User.BlockDurationUpdated') AND [EntityType] = 'User' THEN 'block'
        WHEN [Action] = 'User.Unblocked' AND [EntityType] = 'User' THEN 'unblock'
        WHEN [Action] IN ('User.SoftDeleted', 'User.PermanentlyDeleted') AND [EntityType] = 'User' THEN 'delete'
        WHEN [Action] = 'User.Restored' AND [EntityType] = 'User' THEN 'restore'
        WHEN [Action] IN ('User.PasswordResetRequested', 'User.AllSessionsRevoked') AND [EntityType] = 'User' THEN 'security'
        WHEN [Action] = 'User.EmailChanged' AND [EntityType] = 'User' THEN 'update'
        WHEN [Action] IN ('User.EmailChangeRequested', 'User.EmailChangeCompleted') AND [EntityType] = 'PendingEmailChange' THEN 'security'
        WHEN [Action] = 'User.SessionRevoked' AND [EntityType] = 'UserSession' THEN 'security'
        WHEN [Action] IN ('User.MembershipAdded', 'User.MembershipUpdated', 'User.MembershipRemoved') AND [EntityType] = 'TenantMember' THEN 'membership'
        WHEN [Action] IN ('User.InvitationAccepted', 'User.InvitationCancelled', 'User.InvitationResent') AND [EntityType] = 'UserInvitation' THEN 'invite'
        WHEN [Action] = 'Plan.Created' AND [EntityType] = 'Plan' THEN 'create'
        WHEN [Action] IN ('Plan.Updated', 'Plan.PricingUpdated', 'Plan.LimitsUpdated') AND [EntityType] = 'Plan' THEN 'update'
        WHEN [Action] = 'Plan.Activated' AND [EntityType] = 'Plan' THEN 'activate'
        WHEN [Action] = 'Plan.Deactivated' AND [EntityType] = 'Plan' THEN 'deactivate'
        WHEN [Action] = 'Plan.Deleted' AND [EntityType] = 'Plan' THEN 'delete'
        WHEN [Action] = 'Subscription.PlanChanged' AND [EntityType] = 'Plan' THEN 'update'
        WHEN [Action] IN ('Subscription.RenewedKeepingTerms', 'Subscription.RenewedWithCurrentTerms') AND [EntityType] = 'Plan' THEN 'renew'
        ELSE [ActionKey]
    END,
    [ModuleKey] = CASE
        WHEN [Action] LIKE 'User.%' AND [EntityType] IN ('User', 'UserInvitation', 'PendingEmailChange', 'UserSession', 'TenantMember') THEN 'users'
        WHEN [Action] LIKE 'Plan.%' AND [EntityType] = 'Plan' THEN 'plans'
        WHEN [Action] IN ('Subscription.PlanChanged', 'Subscription.RenewedKeepingTerms', 'Subscription.RenewedWithCurrentTerms') AND [EntityType] = 'Plan' THEN 'subscriptions'
        ELSE [ModuleKey]
    END,
    [Scope] = CASE
        WHEN ([Action] IN (
                'User.Created', 'User.Updated', 'User.RolesUpdated', 'User.Blocked', 'User.BlockDurationUpdated', 'User.Unblocked',
                'User.SoftDeleted', 'User.Restored', 'User.PermanentlyDeleted', 'User.PasswordResetRequested', 'User.EmailChanged', 'User.AllSessionsRevoked'
            ) AND [EntityType] = 'User')
            OR ([Action] IN ('User.EmailChangeRequested', 'User.EmailChangeCompleted') AND [EntityType] = 'PendingEmailChange')
            OR ([Action] = 'User.SessionRevoked' AND [EntityType] = 'UserSession')
            OR ([Action] IN ('User.MembershipAdded', 'User.MembershipUpdated', 'User.MembershipRemoved') AND [EntityType] = 'TenantMember')
            OR ([Action] IN ('User.InvitationAccepted', 'User.InvitationCancelled', 'User.InvitationResent') AND [EntityType] = 'UserInvitation')
            OR ([Action] IN ('Plan.Created', 'Plan.Updated', 'Plan.PricingUpdated', 'Plan.LimitsUpdated', 'Plan.Activated', 'Plan.Deactivated', 'Plan.Deleted') AND [EntityType] = 'Plan')
            OR ([Action] IN ('Subscription.PlanChanged', 'Subscription.RenewedKeepingTerms', 'Subscription.RenewedWithCurrentTerms') AND [EntityType] = 'Plan')
        THEN 1
        ELSE 0
    END
WHERE [EventKey] = '' AND [Scope] = 0;

IF OBJECT_ID(N'[Users]', N'U') IS NOT NULL
BEGIN
    UPDATE al
    SET al.[ResourceNameSnapshot] = COALESCE(u.[FullName], u.[Email])
    FROM [AuditLogs] al
    INNER JOIN [Users] u ON al.[TargetUserId] = u.[Id]
    WHERE al.[ResourceNameSnapshot] IS NULL AND al.[ModuleKey] = 'users' AND al.[Scope] = 1;
END

IF OBJECT_ID(N'[Plans]', N'U') IS NOT NULL
BEGIN
    UPDATE al
    SET al.[ResourceNameSnapshot] = p.[Name]
    FROM [AuditLogs] al
    INNER JOIN [Plans] p ON al.[EntityType] = 'Plan' AND TRY_CAST(al.[EntityId] AS INT) = p.[Id]
    WHERE al.[ResourceNameSnapshot] IS NULL AND al.[ModuleKey] = 'plans' AND al.[Scope] = 1;
END
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_EntityType_EntityId_CreatedAt",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_RetentionExpiresAt",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Scope_ActionKey_CreatedAt_Id",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Scope_ActorUserId_CreatedAt",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Scope_CreatedAt_Id",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Scope_ModuleKey_CreatedAt_Id",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "UX_AuditLogs_Interaction_View",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "ActionKey",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "EventKey",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "InteractionId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "ModuleKey",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "ResourceNameSnapshot",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "RetentionExpiresAt",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "RetentionPolicyVersion",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                table: "AuditLogs");
        }
    }
}
