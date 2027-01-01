using Taboor_Application.Common.Security;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Registry;

public interface IHistoryEventRegistry
{
    IReadOnlyList<HistoryEventDefinition> All { get; }
    IReadOnlyList<string> AllModuleKeys { get; }
    IReadOnlyList<string> AllActionKeys { get; }
    HistoryEventDefinition? FindByEventKey(string? eventKey);
    HistoryEventDefinition? FindByLegacyAction(string? action);
    HistoryEventDefinition? Resolve(string? eventKey, string? legacyAction);
}

public sealed class HistoryEventRegistry : IHistoryEventRegistry
{
    private readonly Dictionary<string, HistoryEventDefinition> _byEventKey;
    private readonly Dictionary<string, HistoryEventDefinition> _byLegacyAction;

    public static HistoryEventRegistry Default { get; } = Create(BuildDefaultDefinitions());

    public IReadOnlyList<HistoryEventDefinition> All { get; }
    public IReadOnlyList<string> AllModuleKeys { get; }
    public IReadOnlyList<string> AllActionKeys { get; }

    private HistoryEventRegistry(IEnumerable<HistoryEventDefinition> definitions)
    {
        var list = definitions.ToList();
        var byEvent = new Dictionary<string, HistoryEventDefinition>(StringComparer.OrdinalIgnoreCase);
        var byLegacy = new Dictionary<string, HistoryEventDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in list)
        {
            if (string.IsNullOrWhiteSpace(def.EventKey))
                throw new InvalidOperationException("HistoryEventDefinition.EventKey cannot be empty.");
            if (string.IsNullOrWhiteSpace(def.ActionKey))
                throw new InvalidOperationException($"HistoryEventDefinition '{def.EventKey}' must specify ActionKey.");
            if (string.IsNullOrWhiteSpace(def.ModuleKey))
                throw new InvalidOperationException($"HistoryEventDefinition '{def.EventKey}' must specify ModuleKey.");

            if (!byEvent.TryAdd(def.EventKey, def))
                throw new InvalidOperationException($"Duplicate HistoryEventDefinition EventKey detected: '{def.EventKey}'.");

            if (def.LegacyActions is not null)
            {
                foreach (var legacy in def.LegacyActions)
                {
                    if (string.IsNullOrWhiteSpace(legacy)) continue;
                    if (!byLegacy.TryAdd(legacy, def))
                        throw new InvalidOperationException($"Duplicate LegacyAction mapping '{legacy}' in HistoryEventRegistry.");
                }
            }
        }

        _byEventKey = byEvent;
        _byLegacyAction = byLegacy;
        All = list.AsReadOnly();
        AllModuleKeys = list.Select(d => d.ModuleKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList().AsReadOnly();
        AllActionKeys = list.Select(d => d.ActionKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList().AsReadOnly();
    }

    public static HistoryEventRegistry Create(IEnumerable<HistoryEventDefinition> definitions)
        => new(definitions);

    public HistoryEventDefinition? FindByEventKey(string? eventKey)
        => !string.IsNullOrWhiteSpace(eventKey) && _byEventKey.TryGetValue(eventKey.Trim(), out var def) ? def : null;

    public HistoryEventDefinition? FindByLegacyAction(string? action)
        => !string.IsNullOrWhiteSpace(action) && _byLegacyAction.TryGetValue(action.Trim(), out var def) ? def : null;

    public HistoryEventDefinition? Resolve(string? eventKey, string? legacyAction)
        => FindByEventKey(eventKey) ?? FindByLegacyAction(legacyAction);

    private static IReadOnlyList<HistoryEventDefinition> BuildDefaultDefinitions() =>
    [
        // ── Roles ─────────────────────────────────────────────────────────────
        new(HistoryEventKeys.RoleCreated, HistoryActionKeys.Create, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, false, ["Role.Created"]),
        new(HistoryEventKeys.RoleUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, false, ["Role.Updated"]),
        new(HistoryEventKeys.RolePermissionsUpdated, HistoryActionKeys.Security, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, false, ["Role.PermissionsUpdated"]),
        new(HistoryEventKeys.RoleActivated, HistoryActionKeys.Activate, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, false, ["Role.Activated"]),
        new(HistoryEventKeys.RoleDeactivated, HistoryActionKeys.Deactivate, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, false, ["Role.Deactivated"]),
        new(HistoryEventKeys.RoleDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, false, ["Role.Deleted"]),
        new(HistoryEventKeys.RoleViewed, HistoryActionKeys.View, HistoryModuleKeys.Roles, HistoryScope.Platform, "Role", Permissions.Roles.View, true, ["Role.Viewed"]),

        // ── Users ─────────────────────────────────────────────────────────────
        new(HistoryEventKeys.UserCreated, HistoryActionKeys.Create, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.Created"]),
        new(HistoryEventKeys.UserUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.Updated"]),
        new(HistoryEventKeys.UserRolesUpdated, HistoryActionKeys.Security, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.RolesUpdated"]),
        new(HistoryEventKeys.UserBlocked, HistoryActionKeys.Block, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.Blocked"]),
        new(HistoryEventKeys.UserBlockUpdated, HistoryActionKeys.Block, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.BlockDurationUpdated"]),
        new(HistoryEventKeys.UserUnblocked, HistoryActionKeys.Unblock, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.Unblocked"]),
        new(HistoryEventKeys.UserSoftDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.SoftDeleted"]),
        new(HistoryEventKeys.UserRestored, HistoryActionKeys.Restore, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.Restored"]),
        new(HistoryEventKeys.UserPermanentlyDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.PermanentlyDeleted"]),
        new(HistoryEventKeys.UserPasswordResetRequested, HistoryActionKeys.Security, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.PasswordResetRequested"]),
        new(HistoryEventKeys.UserEmailChanged, HistoryActionKeys.Update, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.EmailChanged"]),
        new(HistoryEventKeys.UserEmailChangeRequested, HistoryActionKeys.Security, HistoryModuleKeys.Users, HistoryScope.Platform, "PendingEmailChange", Permissions.Users.View, false, ["User.EmailChangeRequested"]),
        new(HistoryEventKeys.UserEmailChangeCompleted, HistoryActionKeys.Security, HistoryModuleKeys.Users, HistoryScope.Platform, "PendingEmailChange", Permissions.Users.View, false, ["User.EmailChangeCompleted"]),
        new(HistoryEventKeys.UserSessionRevoked, HistoryActionKeys.Security, HistoryModuleKeys.Users, HistoryScope.Platform, "UserSession", Permissions.Users.View, false, ["User.SessionRevoked"]),
        new(HistoryEventKeys.UserAllSessionsRevoked, HistoryActionKeys.Security, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, false, ["User.AllSessionsRevoked"]),
        new(HistoryEventKeys.UserMembershipAdded, HistoryActionKeys.Membership, HistoryModuleKeys.Users, HistoryScope.Platform, "TenantMember", Permissions.Users.View, false, ["User.MembershipAdded"]),
        new(HistoryEventKeys.UserMembershipUpdated, HistoryActionKeys.Membership, HistoryModuleKeys.Users, HistoryScope.Platform, "TenantMember", Permissions.Users.View, false, ["User.MembershipUpdated"]),
        new(HistoryEventKeys.UserMembershipRemoved, HistoryActionKeys.Membership, HistoryModuleKeys.Users, HistoryScope.Platform, "TenantMember", Permissions.Users.View, false, ["User.MembershipRemoved"]),
        new(HistoryEventKeys.UserInvitationAccepted, HistoryActionKeys.Invite, HistoryModuleKeys.Users, HistoryScope.Platform, "UserInvitation", Permissions.Users.View, false, ["User.InvitationAccepted"]),
        new(HistoryEventKeys.UserInvitationCancelled, HistoryActionKeys.Invite, HistoryModuleKeys.Users, HistoryScope.Platform, "UserInvitation", Permissions.Users.View, false, ["User.InvitationCancelled"]),
        new(HistoryEventKeys.UserInvitationResent, HistoryActionKeys.Invite, HistoryModuleKeys.Users, HistoryScope.Platform, "UserInvitation", Permissions.Users.View, false, ["User.InvitationResent"]),
        new(HistoryEventKeys.UserViewed, HistoryActionKeys.View, HistoryModuleKeys.Users, HistoryScope.Platform, "User", Permissions.Users.View, true, ["User.Viewed"]),

        // ── Plans ─────────────────────────────────────────────────────────────
        new(HistoryEventKeys.PlanCreated, HistoryActionKeys.Create, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.Created"]),
        new(HistoryEventKeys.PlanUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.Updated"]),
        new(HistoryEventKeys.PlanPricingUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.PricingUpdated"]),
        new(HistoryEventKeys.PlanLimitsUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.LimitsUpdated"]),
        new(HistoryEventKeys.PlanActivated, HistoryActionKeys.Activate, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.Activated"]),
        new(HistoryEventKeys.PlanDeactivated, HistoryActionKeys.Deactivate, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.Deactivated"]),
        new(HistoryEventKeys.PlanDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, false, ["Plan.Deleted"]),
        new(HistoryEventKeys.PlanViewed, HistoryActionKeys.View, HistoryModuleKeys.Plans, HistoryScope.Platform, "Plan", Permissions.Plans.View, true, ["Plan.Viewed"]),

        // ── Tenants ───────────────────────────────────────────────────────────
        new(HistoryEventKeys.TenantCreated, HistoryActionKeys.Create, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.Created"]),
        new(HistoryEventKeys.TenantUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.Updated"]),
        new(HistoryEventKeys.TenantActivated, HistoryActionKeys.Activate, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.Activated"]),
        new(HistoryEventKeys.TenantSuspended, HistoryActionKeys.Suspend, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.Suspended"]),
        new(HistoryEventKeys.TenantDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.Deleted"]),
        new(HistoryEventKeys.TenantRestored, HistoryActionKeys.Restore, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.Restored"]),
        new(HistoryEventKeys.TenantPermanentlyDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.PermanentlyDeleted"]),
        new(HistoryEventKeys.TenantMemberAdded, HistoryActionKeys.Membership, HistoryModuleKeys.Tenants, HistoryScope.Platform, "TenantMember", Permissions.Tenants.View, false, ["Tenant.MemberAdded"]),
        new(HistoryEventKeys.TenantMemberInvited, HistoryActionKeys.Invite, HistoryModuleKeys.Tenants, HistoryScope.Platform, "TenantMember", Permissions.Tenants.View, false, ["Tenant.MemberInvited"]),
        new(HistoryEventKeys.TenantMemberUpdated, HistoryActionKeys.Membership, HistoryModuleKeys.Tenants, HistoryScope.Platform, "TenantMember", Permissions.Tenants.View, false, ["Tenant.MemberUpdated"]),
        new(HistoryEventKeys.TenantMemberActivated, HistoryActionKeys.Activate, HistoryModuleKeys.Tenants, HistoryScope.Platform, "TenantMember", Permissions.Tenants.View, false, ["Tenant.MemberActivated"]),
        new(HistoryEventKeys.TenantMemberDeactivated, HistoryActionKeys.Deactivate, HistoryModuleKeys.Tenants, HistoryScope.Platform, "TenantMember", Permissions.Tenants.View, false, ["Tenant.MemberDeactivated"]),
        new(HistoryEventKeys.TenantMemberRemoved, HistoryActionKeys.Membership, HistoryModuleKeys.Tenants, HistoryScope.Platform, "TenantMember", Permissions.Tenants.View, false, ["Tenant.MemberRemoved"]),
        new(HistoryEventKeys.TenantOwnershipTransferred, HistoryActionKeys.Membership, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, false, ["Tenant.OwnershipTransferred"]),
        new(HistoryEventKeys.TenantViewed, HistoryActionKeys.View, HistoryModuleKeys.Tenants, HistoryScope.Platform, "Tenant", Permissions.Tenants.View, true, ["Tenant.Viewed"]),

        // ── Subscriptions ─────────────────────────────────────────────────────
        new(HistoryEventKeys.SubscriptionCreated, HistoryActionKeys.Create, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false, ["Subscription.Created"]),
        new(HistoryEventKeys.TrialCreated, HistoryActionKeys.Create, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.TrialExtended, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.TrialConverted, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionPlanUpgraded, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionPlanDowngraded, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionPlanChanged, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false, ["Subscription.PlanChanged"]),
        new(HistoryEventKeys.SubscriptionRenewedKeepingTerms, HistoryActionKeys.Renew, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false, ["Subscription.RenewedKeepingTerms"]),
        new(HistoryEventKeys.SubscriptionRenewedCurrentTerms, HistoryActionKeys.Renew, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false, ["Subscription.RenewedWithCurrentTerms"]),
        new(HistoryEventKeys.SubscriptionCancellationScheduled, HistoryActionKeys.Cancel, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionCancellationUndone, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionCancellationExecuted, HistoryActionKeys.Cancel, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionCancelled, HistoryActionKeys.Cancel, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false, ["Subscription.Cancelled"]),
        new(HistoryEventKeys.SubscriptionExpired, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.TrialExpired, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionAutoRenewUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, false),
        new(HistoryEventKeys.SubscriptionViewed, HistoryActionKeys.View, HistoryModuleKeys.Subscriptions, HistoryScope.Platform, "TenantSubscription", Permissions.Subscriptions.View, true, ["Subscription.Viewed"]),

        // ── Features & Entitlements ───────────────────────────────────────────
        new(HistoryEventKeys.FeatureGlobalUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Features, HistoryScope.Platform, "GlobalFeatureFlag", Permissions.Features.View, false),
        new(HistoryEventKeys.FeatureGlobalRestricted, HistoryActionKeys.Deactivate, HistoryModuleKeys.Features, HistoryScope.Platform, "GlobalFeatureFlag", Permissions.Features.View, false),
        new(HistoryEventKeys.FeatureGlobalRestored, HistoryActionKeys.Activate, HistoryModuleKeys.Features, HistoryScope.Platform, "GlobalFeatureFlag", Permissions.Features.View, false),
        new(HistoryEventKeys.FeatureGlobalExpired, HistoryActionKeys.Update, HistoryModuleKeys.Features, HistoryScope.Platform, "GlobalFeatureFlag", Permissions.Features.View, false),
        new(HistoryEventKeys.PlanEntitlementsUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Features, HistoryScope.Platform, "Plan", Permissions.Features.View, false),
        new(HistoryEventKeys.TenantFeatureOverrideCreated, HistoryActionKeys.Create, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.TenantFeatureOverrideUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.TenantFeatureOverrideRevoked, HistoryActionKeys.Delete, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.BranchFeatureOverrideCreated, HistoryActionKeys.Create, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.BranchFeatureOverrideUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.BranchFeatureOverrideRevoked, HistoryActionKeys.Delete, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.FeatureOverrideExpired, HistoryActionKeys.Update, HistoryModuleKeys.Features, HistoryScope.Platform, "FeatureOverride", Permissions.Features.View, false),
        new(HistoryEventKeys.FeatureViewed, HistoryActionKeys.View, HistoryModuleKeys.Features, HistoryScope.Platform, "Feature", Permissions.Features.View, true),

        // ── History ───────────────────────────────────────────────────────────
        new(HistoryEventKeys.HistoryViewed, HistoryActionKeys.View, HistoryModuleKeys.History, HistoryScope.Platform, "History", Permissions.History.View, true, ["History.Viewed"]),

        // ── Reports & Exports ─────────────────────────────────────────────────
        new(HistoryEventKeys.ReportsLandingViewed, HistoryActionKeys.View, HistoryModuleKeys.Reports, HistoryScope.Platform, "Reports", Permissions.Reports.View, true),
        new(HistoryEventKeys.ReportViewed, HistoryActionKeys.View, HistoryModuleKeys.Reports, HistoryScope.Platform, "Report", Permissions.Reports.View, true),
        new(HistoryEventKeys.ReportExported, HistoryActionKeys.Create, HistoryModuleKeys.Reports, HistoryScope.Platform, "ExportJob", Permissions.Reports.Export, false),
        new(HistoryEventKeys.ModuleExported, HistoryActionKeys.Create, HistoryModuleKeys.Reports, HistoryScope.Platform, "ExportJob", Permissions.Reports.View, false),

        // ── Support Tickets ───────────────────────────────────────────────────
        new(HistoryEventKeys.SupportTicketCreated, HistoryActionKeys.Create, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketStatusChanged, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketPriorityChanged, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketCategoryChanged, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketAssigned, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketUnassigned, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketTransferred, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketEscalated, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketSlaBreached, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketResolved, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketClosed, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketReopened, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketMerged, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketArchived, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketRelatedChanged, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTicketContentRedacted, HistoryActionKeys.Security, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTicket", Permissions.Support.ViewAll, false),
        new(HistoryEventKeys.SupportTempAccessRequested, HistoryActionKeys.Security, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTemporaryAccess", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTempAccessDecided, HistoryActionKeys.Security, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTemporaryAccess", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTempAccessRevoked, HistoryActionKeys.Security, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTemporaryAccess", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportTempAccessUsed, HistoryActionKeys.Security, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportTemporaryAccess", Permissions.Support.ViewAssigned, false),
        new(HistoryEventKeys.SupportConfigUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Support, HistoryScope.Platform, "SupportSettings", Permissions.Support.ManageSettings, false),

        // ── Platform Settings ─────────────────────────────────────────────────
        new(HistoryEventKeys.PlatformSettingsUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Settings, HistoryScope.Platform, "PlatformSettingSection", Permissions.Settings.ViewHistory, false),
        new(HistoryEventKeys.PlatformSettingsReset, HistoryActionKeys.Restore, HistoryModuleKeys.Settings, HistoryScope.Platform, "PlatformSettingSection", Permissions.Settings.ViewHistory, false),

        // ── Billing Settings & Gateways ──────────────────────────────────────
        new(HistoryEventKeys.BillingSettingsUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingSettings", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingGatewayUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "PaymentGateway", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingGatewayToggled, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "PaymentGateway", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingGatewayDefaultChanged, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "PaymentGateway", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingGatewayCredentialsUpdated, HistoryActionKeys.Security, HistoryModuleKeys.Billing, HistoryScope.Platform, "PaymentGatewayCredential", Permissions.Billing.View, false),

        // ── Billing Financial Documents ──────────────────────────────────────
        new(HistoryEventKeys.BillingInvoiceDraftCreated, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingInvoice", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingInvoiceDraftUpdated, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingInvoice", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingInvoiceDraftDeleted, HistoryActionKeys.Delete, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingInvoice", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingInvoiceIssued, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingInvoice", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingInvoiceVoided, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingInvoice", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingReceiptIssued, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingReceipt", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingCreditNoteIssued, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingCreditNote", Permissions.Billing.View, false),

        // ── Billing Payments ──────────────────────────────────────────────
        new(HistoryEventKeys.BillingPaymentInitiated, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingPayment", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentConfirmed, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingPayment", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentFailed, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingPayment", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentOutcomeUnknown, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingPayment", Permissions.Billing.View, false),

        // ── Billing Manual Operations & Overrides ──────────────────────────
        new(HistoryEventKeys.BillingManualPaymentRecorded, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingPayment", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentLinkCreated, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "OnlinePaymentLink", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingInvoiceComplimentarySettled, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingInvoice", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingSubscriptionActivationOverridden, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantSubscription", Permissions.Billing.View, false),

        // ── Billing Saved Payment Methods ─────────────────────────────────
        new(HistoryEventKeys.BillingPaymentMethodRegistered, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantPaymentMethod", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentMethodDefaultChanged, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantPaymentMethod", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentMethodBackupChanged, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantPaymentMethod", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingPaymentMethodRemoved, HistoryActionKeys.Delete, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantPaymentMethod", Permissions.Billing.View, false),

        // ── Billing Refunds & Account Credits ─────────────────────────────
        new(HistoryEventKeys.BillingRefundExecuted, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "BillingRefund", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingAccountCreditAdjusted, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantAccountCreditBalance", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingAccountCreditApplied, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "TenantAccountCreditBalance", Permissions.Billing.View, false),

        // ── Billing Disputes & Reconciliation ─────────────────────────────
        new(HistoryEventKeys.BillingDisputeOpened, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "PaymentDispute", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingDisputeResolved, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "PaymentDispute", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingReconciliationRun, HistoryActionKeys.Create, HistoryModuleKeys.Billing, HistoryScope.Platform, "ReconciliationRun", Permissions.Billing.View, false),
        new(HistoryEventKeys.BillingReconciliationDiscrepancyResolved, HistoryActionKeys.Update, HistoryModuleKeys.Billing, HistoryScope.Platform, "ReconciliationDiscrepancy", Permissions.Billing.View, false),

        // ── Platform Dashboard ────────────────────────────────────────────────
        new(HistoryEventKeys.DashboardTestPreviewAccessed, HistoryActionKeys.View, HistoryModuleKeys.Billing, HistoryScope.Platform, "PlatformDashboard", Permissions.Billing.View, true)
    ];
}
