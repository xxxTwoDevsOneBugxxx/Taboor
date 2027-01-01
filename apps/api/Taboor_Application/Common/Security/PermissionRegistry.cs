using System.Collections.ObjectModel;

namespace Taboor_Application.Common.Security;

/// <summary>
/// Centralized, immutable registry of all supported platform permissions.
/// Adding a new permission requires only adding a constant to <see cref="Permissions"/>,
/// registering its <see cref="PermissionDefinition"/> here, and adding localization entries.
/// No database migration is required.
/// </summary>
public sealed class PermissionRegistry
{
    private readonly IReadOnlyList<PermissionDefinition> _all;
    private readonly IReadOnlyDictionary<string, PermissionDefinition> _byKey;
    private readonly IReadOnlySet<string> _allKeys;

    private PermissionRegistry(IEnumerable<PermissionDefinition> definitions)
    {
        var list = new List<PermissionDefinition>();
        var map = new Dictionary<string, PermissionDefinition>(StringComparer.Ordinal);

        foreach (var def in definitions)
        {
            if (string.IsNullOrWhiteSpace(def.Key))
            {
                throw new InvalidOperationException("Permission key cannot be null or whitespace.");
            }

            if (string.IsNullOrWhiteSpace(def.Group))
            {
                throw new InvalidOperationException($"Permission '{def.Key}' must specify a group.");
            }

            if (string.IsNullOrWhiteSpace(def.TranslationKey))
            {
                throw new InvalidOperationException($"Permission '{def.Key}' must specify a translation key.");
            }

            if (!def.Key.StartsWith(Permissions.PlatformPrefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Platform permission '{def.Key}' must start with '{Permissions.PlatformPrefix}'.");
            }

            if (!map.TryAdd(def.Key, def))
            {
                throw new InvalidOperationException($"Duplicate permission key detected: '{def.Key}'.");
            }

            list.Add(def);
        }

        _all = new ReadOnlyCollection<PermissionDefinition>(list);
        _byKey = new ReadOnlyDictionary<string, PermissionDefinition>(map);
        _allKeys = map.Keys.ToHashSet(StringComparer.Ordinal);
    }

    public static PermissionRegistry Default { get; } = Create(
    [
        // Dashboard
        new(
            Permissions.Dashboard.View,
            Permissions.Dashboard.Group,
            "Permissions.Dashboard.View.Name",
            "Groups.Dashboard",
            "Permissions.Dashboard.View.Description"),

        // Roles Management
        new(
            Permissions.Roles.View,
            Permissions.Roles.Group,
            "Permissions.Roles.View.Name",
            "Groups.Roles",
            "Permissions.Roles.View.Description"),
        new(
            Permissions.Roles.Create,
            Permissions.Roles.Group,
            "Permissions.Roles.Create.Name",
            "Groups.Roles",
            "Permissions.Roles.Create.Description"),
        new(
            Permissions.Roles.Edit,
            Permissions.Roles.Group,
            "Permissions.Roles.Edit.Name",
            "Groups.Roles",
            "Permissions.Roles.Edit.Description"),
        new(
            Permissions.Roles.Delete,
            Permissions.Roles.Group,
            "Permissions.Roles.Delete.Name",
            "Groups.Roles",
            "Permissions.Roles.Delete.Description"),
        new(
            Permissions.Roles.Activate,
            Permissions.Roles.Group,
            "Permissions.Roles.Activate.Name",
            "Groups.Roles",
            "Permissions.Roles.Activate.Description"),
        new(
            Permissions.Roles.Deactivate,
            Permissions.Roles.Group,
            "Permissions.Roles.Deactivate.Name",
            "Groups.Roles",
            "Permissions.Roles.Deactivate.Description"),
        new(
            Permissions.Roles.ManagePermissions,
            Permissions.Roles.Group,
            "Permissions.Roles.ManagePermissions.Name",
            "Groups.Roles",
            "Permissions.Roles.ManagePermissions.Description"),
        new(
            Permissions.Roles.ViewAssignedUsers,
            Permissions.Roles.Group,
            "Permissions.Roles.ViewAssignedUsers.Name",
            "Groups.Roles",
            "Permissions.Roles.ViewAssignedUsers.Description"),
        new(
            Permissions.Roles.Export,
            Permissions.Roles.Group,
            "Permissions.Roles.Export.Name",
            "Groups.Roles",
            "Permissions.Roles.Export.Description"),

        // Plans Management
        new(
            Permissions.Plans.View,
            Permissions.Plans.Group,
            "Permissions.Plans.View.Name",
            "Groups.Plans",
            "Permissions.Plans.View.Description"),
        new(
            Permissions.Plans.Create,
            Permissions.Plans.Group,
            "Permissions.Plans.Create.Name",
            "Groups.Plans",
            "Permissions.Plans.Create.Description"),
        new(
            Permissions.Plans.Edit,
            Permissions.Plans.Group,
            "Permissions.Plans.Edit.Name",
            "Groups.Plans",
            "Permissions.Plans.Edit.Description"),
        new(
            Permissions.Plans.Delete,
            Permissions.Plans.Group,
            "Permissions.Plans.Delete.Name",
            "Groups.Plans",
            "Permissions.Plans.Delete.Description"),
        new(
            Permissions.Plans.Activate,
            Permissions.Plans.Group,
            "Permissions.Plans.Activate.Name",
            "Groups.Plans",
            "Permissions.Plans.Activate.Description"),
        new(
            Permissions.Plans.Deactivate,
            Permissions.Plans.Group,
            "Permissions.Plans.Deactivate.Name",
            "Groups.Plans",
            "Permissions.Plans.Deactivate.Description"),
        new(
            Permissions.Plans.ViewSubscribers,
            Permissions.Plans.Group,
            "Permissions.Plans.ViewSubscribers.Name",
            "Groups.Plans",
            "Permissions.Plans.ViewSubscribers.Description"),
        new(
            Permissions.Plans.ViewActivity,
            Permissions.Plans.Group,
            "Permissions.Plans.ViewActivity.Name",
            "Groups.Plans",
            "Permissions.Plans.ViewActivity.Description"),
        new(
            Permissions.Plans.ManagePricing,
            Permissions.Plans.Group,
            "Permissions.Plans.ManagePricing.Name",
            "Groups.Plans",
            "Permissions.Plans.ManagePricing.Description"),
        new(
            Permissions.Plans.ManageLimits,
            Permissions.Plans.Group,
            "Permissions.Plans.ManageLimits.Name",
            "Groups.Plans",
            "Permissions.Plans.ManageLimits.Description"),
        new(
            Permissions.Plans.Export,
            Permissions.Plans.Group,
            "Permissions.Plans.Export.Name",
            "Groups.Plans",
            "Permissions.Plans.Export.Description"),

        // Tenants Management
        new(
            Permissions.Tenants.View,
            Permissions.Tenants.Group,
            "Permissions.Tenants.View.Name",
            "Groups.Tenants",
            "Permissions.Tenants.View.Description"),
        new(
            Permissions.Tenants.Create,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Create.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Create.Description"),
        new(
            Permissions.Tenants.Edit,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Edit.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Edit.Description"),
        new(
            Permissions.Tenants.Activate,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Activate.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Activate.Description"),
        new(
            Permissions.Tenants.Suspend,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Suspend.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Suspend.Description"),
        new(
            Permissions.Tenants.Delete,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Delete.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Delete.Description"),
        new(
            Permissions.Tenants.Restore,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Restore.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Restore.Description"),
        new(
            Permissions.Tenants.PermanentDelete,
            Permissions.Tenants.Group,
            "Permissions.Tenants.PermanentDelete.Name",
            "Groups.Tenants",
            "Permissions.Tenants.PermanentDelete.Description"),
        new(
            Permissions.Tenants.ViewMembers,
            Permissions.Tenants.Group,
            "Permissions.Tenants.ViewMembers.Name",
            "Groups.Tenants",
            "Permissions.Tenants.ViewMembers.Description"),
        new(
            Permissions.Tenants.ManageMembers,
            Permissions.Tenants.Group,
            "Permissions.Tenants.ManageMembers.Name",
            "Groups.Tenants",
            "Permissions.Tenants.ManageMembers.Description"),
        new(
            Permissions.Tenants.ManageOwnership,
            Permissions.Tenants.Group,
            "Permissions.Tenants.ManageOwnership.Name",
            "Groups.Tenants",
            "Permissions.Tenants.ManageOwnership.Description"),
        new(
            Permissions.Tenants.ViewSensitiveData,
            Permissions.Tenants.Group,
            "Permissions.Tenants.ViewSensitiveData.Name",
            "Groups.Tenants",
            "Permissions.Tenants.ViewSensitiveData.Description"),
        new(
            Permissions.Tenants.ViewUsage,
            Permissions.Tenants.Group,
            "Permissions.Tenants.ViewUsage.Name",
            "Groups.Tenants",
            "Permissions.Tenants.ViewUsage.Description"),
        new(
            Permissions.Tenants.ViewActivity,
            Permissions.Tenants.Group,
            "Permissions.Tenants.ViewActivity.Name",
            "Groups.Tenants",
            "Permissions.Tenants.ViewActivity.Description"),
        new(
            Permissions.Tenants.Export,
            Permissions.Tenants.Group,
            "Permissions.Tenants.Export.Name",
            "Groups.Tenants",
            "Permissions.Tenants.Export.Description"),

        // Subscriptions Management
        new(
            Permissions.Subscriptions.View,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.View.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.View.Description"),
        new(
            Permissions.Subscriptions.Create,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.Create.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.Create.Description"),
        new(
            Permissions.Subscriptions.Renew,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.Renew.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.Renew.Description"),
        new(
            Permissions.Subscriptions.ChangePlan,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.ChangePlan.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.ChangePlan.Description"),
        new(
            Permissions.Subscriptions.Cancel,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.Cancel.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.Cancel.Description"),
        new(
            Permissions.Subscriptions.UndoCancellation,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.UndoCancellation.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.UndoCancellation.Description"),
        new(
            Permissions.Subscriptions.ExtendTrial,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.ExtendTrial.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.ExtendTrial.Description"),
        new(
            Permissions.Subscriptions.ConvertTrial,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.ConvertTrial.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.ConvertTrial.Description"),
        new(
            Permissions.Subscriptions.ViewHistory,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.ViewHistory.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.ViewHistory.Description"),
        new(
            Permissions.Subscriptions.ViewActivity,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.ViewActivity.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.ViewActivity.Description"),
        new(
            Permissions.Subscriptions.ViewUsage,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.ViewUsage.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.ViewUsage.Description"),
        new(
            Permissions.Subscriptions.Export,
            Permissions.Subscriptions.Group,
            "Permissions.Subscriptions.Export.Name",
            "Groups.Subscriptions",
            "Permissions.Subscriptions.Export.Description"),

        // Billing
        new(
            Permissions.Billing.View,
            Permissions.Billing.Group,
            "Permissions.Billing.View.Name",
            "Groups.Billing",
            "Permissions.Billing.View.Description"),
        new(
            Permissions.Billing.Collect,
            Permissions.Billing.Group,
            "Permissions.Billing.Collect.Name",
            "Groups.Billing",
            "Permissions.Billing.Collect.Description"),
        new(
            Permissions.Billing.Refund,
            Permissions.Billing.Group,
            "Permissions.Billing.Refund.Name",
            "Groups.Billing",
            "Permissions.Billing.Refund.Description"),
        new(
            Permissions.Billing.ManageInvoices,
            Permissions.Billing.Group,
            "Permissions.Billing.ManageInvoices.Name",
            "Groups.Billing",
            "Permissions.Billing.ManageInvoices.Description"),
        new(
            Permissions.Billing.Override,
            Permissions.Billing.Group,
            "Permissions.Billing.Override.Name",
            "Groups.Billing",
            "Permissions.Billing.Override.Description"),
        new(
            Permissions.Billing.ManageGateways,
            Permissions.Billing.Group,
            "Permissions.Billing.ManageGateways.Name",
            "Groups.Billing",
            "Permissions.Billing.ManageGateways.Description"),
        new(
            Permissions.Billing.ManageSettings,
            Permissions.Billing.Group,
            "Permissions.Billing.ManageSettings.Name",
            "Groups.Billing",
            "Permissions.Billing.ManageSettings.Description"),
        new(
            Permissions.Billing.Reconcile,
            Permissions.Billing.Group,
            "Permissions.Billing.Reconcile.Name",
            "Groups.Billing",
            "Permissions.Billing.Reconcile.Description"),
        new(
            Permissions.Billing.RestoreEntitlement,
            Permissions.Billing.Group,
            "Permissions.Billing.RestoreEntitlement.Name",
            "Groups.Billing",
            "Permissions.Billing.RestoreEntitlement.Description"),
        new(
            Permissions.Billing.Export,
            Permissions.Billing.Group,
            "Permissions.Billing.Export.Name",
            "Groups.Billing",
            "Permissions.Billing.Export.Description"),

        // Users Management
        new(Permissions.Users.View, Permissions.Users.Group, "Permissions.Users.View.Name", "Groups.Users", "Permissions.Users.View.Description"),
        new(Permissions.Users.Create, Permissions.Users.Group, "Permissions.Users.Create.Name", "Groups.Users", "Permissions.Users.Create.Description"),
        new(Permissions.Users.Edit, Permissions.Users.Group, "Permissions.Users.Edit.Name", "Groups.Users", "Permissions.Users.Edit.Description"),
        new(Permissions.Users.ChangeEmail, Permissions.Users.Group, "Permissions.Users.ChangeEmail.Name", "Groups.Users", "Permissions.Users.ChangeEmail.Description"),
        new(Permissions.Users.ManageRoles, Permissions.Users.Group, "Permissions.Users.ManageRoles.Name", "Groups.Users", "Permissions.Users.ManageRoles.Description"),
        new(Permissions.Users.ManageMemberships, Permissions.Users.Group, "Permissions.Users.ManageMemberships.Name", "Groups.Users", "Permissions.Users.ManageMemberships.Description"),
        new(Permissions.Users.ResendInvitation, Permissions.Users.Group, "Permissions.Users.ResendInvitation.Name", "Groups.Users", "Permissions.Users.ResendInvitation.Description"),
        new(Permissions.Users.CancelInvitation, Permissions.Users.Group, "Permissions.Users.CancelInvitation.Name", "Groups.Users", "Permissions.Users.CancelInvitation.Description"),
        new(Permissions.Users.Block, Permissions.Users.Group, "Permissions.Users.Block.Name", "Groups.Users", "Permissions.Users.Block.Description"),
        new(Permissions.Users.Unblock, Permissions.Users.Group, "Permissions.Users.Unblock.Name", "Groups.Users", "Permissions.Users.Unblock.Description"),
        new(Permissions.Users.ResetPassword, Permissions.Users.Group, "Permissions.Users.ResetPassword.Name", "Groups.Users", "Permissions.Users.ResetPassword.Description"),
        new(Permissions.Users.ViewSessions, Permissions.Users.Group, "Permissions.Users.ViewSessions.Name", "Groups.Users", "Permissions.Users.ViewSessions.Description"),
        new(Permissions.Users.RevokeSessions, Permissions.Users.Group, "Permissions.Users.RevokeSessions.Name", "Groups.Users", "Permissions.Users.RevokeSessions.Description"),
        new(Permissions.Users.Delete, Permissions.Users.Group, "Permissions.Users.Delete.Name", "Groups.Users", "Permissions.Users.Delete.Description"),
        new(Permissions.Users.ViewDeleted, Permissions.Users.Group, "Permissions.Users.ViewDeleted.Name", "Groups.Users", "Permissions.Users.ViewDeleted.Description"),
        new(Permissions.Users.Restore, Permissions.Users.Group, "Permissions.Users.Restore.Name", "Groups.Users", "Permissions.Users.Restore.Description"),
        new(Permissions.Users.PermanentDelete, Permissions.Users.Group, "Permissions.Users.PermanentDelete.Name", "Groups.Users", "Permissions.Users.PermanentDelete.Description"),
        new(Permissions.Users.ViewActivity, Permissions.Users.Group, "Permissions.Users.ViewActivity.Name", "Groups.Users", "Permissions.Users.ViewActivity.Description"),
        new(Permissions.Users.Export, Permissions.Users.Group, "Permissions.Users.Export.Name", "Groups.Users", "Permissions.Users.Export.Description"),

        // History & Audit Logs
        new(Permissions.History.View, Permissions.History.Group, "Permissions.History.View.Name", "Groups.History", "Permissions.History.View.Description"),
        new(Permissions.History.ViewSensitiveData, Permissions.History.Group, "Permissions.History.ViewSensitiveData.Name", "Groups.History", "Permissions.History.ViewSensitiveData.Description"),
        new(Permissions.History.Export, Permissions.History.Group, "Permissions.History.Export.Name", "Groups.History", "Permissions.History.Export.Description"),

        // Feature Flags & Entitlements
        new(Permissions.Features.View, Permissions.Features.Group, "Permissions.Features.View.Name", "Groups.Features", "Permissions.Features.View.Description"),
        new(Permissions.Features.ManageGlobalFlags, Permissions.Features.Group, "Permissions.Features.ManageGlobalFlags.Name", "Groups.Features", "Permissions.Features.ManageGlobalFlags.Description"),
        new(Permissions.Features.ManagePlanEntitlements, Permissions.Features.Group, "Permissions.Features.ManagePlanEntitlements.Name", "Groups.Features", "Permissions.Features.ManagePlanEntitlements.Description"),
        new(Permissions.Features.ManageTenantOverrides, Permissions.Features.Group, "Permissions.Features.ManageTenantOverrides.Name", "Groups.Features", "Permissions.Features.ManageTenantOverrides.Description"),
        new(Permissions.Features.ManageBranchOverrides, Permissions.Features.Group, "Permissions.Features.ManageBranchOverrides.Name", "Groups.Features", "Permissions.Features.ManageBranchOverrides.Description"),
        new(Permissions.Features.ViewAffectedTenants, Permissions.Features.Group, "Permissions.Features.ViewAffectedTenants.Name", "Groups.Features", "Permissions.Features.ViewAffectedTenants.Description"),
        new(Permissions.Features.ViewActivity, Permissions.Features.Group, "Permissions.Features.ViewActivity.Name", "Groups.Features", "Permissions.Features.ViewActivity.Description"),
        new(Permissions.Features.Export, Permissions.Features.Group, "Permissions.Features.Export.Name", "Groups.Features", "Permissions.Features.Export.Description"),

        // Reports & Exports
        new(Permissions.Reports.View, Permissions.Reports.Group, "Permissions.Reports.View.Name", "Groups.Reports", "Permissions.Reports.View.Description"),
        new(Permissions.Reports.ViewTenants, Permissions.Reports.Group, "Permissions.Reports.ViewTenants.Name", "Groups.Reports", "Permissions.Reports.ViewTenants.Description"),
        new(Permissions.Reports.ViewSubscriptions, Permissions.Reports.Group, "Permissions.Reports.ViewSubscriptions.Name", "Groups.Reports", "Permissions.Reports.ViewSubscriptions.Description"),
        new(Permissions.Reports.ViewPlans, Permissions.Reports.Group, "Permissions.Reports.ViewPlans.Name", "Groups.Reports", "Permissions.Reports.ViewPlans.Description"),
        new(Permissions.Reports.ViewUsers, Permissions.Reports.Group, "Permissions.Reports.ViewUsers.Name", "Groups.Reports", "Permissions.Reports.ViewUsers.Description"),
        new(Permissions.Reports.ViewFeatures, Permissions.Reports.Group, "Permissions.Reports.ViewFeatures.Name", "Groups.Reports", "Permissions.Reports.ViewFeatures.Description"),
        new(Permissions.Reports.ViewCommercial, Permissions.Reports.Group, "Permissions.Reports.ViewCommercial.Name", "Groups.Reports", "Permissions.Reports.ViewCommercial.Description"),
        new(Permissions.Reports.Export, Permissions.Reports.Group, "Permissions.Reports.Export.Name", "Groups.Reports", "Permissions.Reports.Export.Description"),

        // Support Tickets & Real-Time Customer Support
        new(Permissions.Support.ViewAssigned, Permissions.Support.Group, "Permissions.Support.ViewAssigned.Name", "Groups.Support", "Permissions.Support.ViewAssigned.Description"),
        new(Permissions.Support.ViewAll, Permissions.Support.Group, "Permissions.Support.ViewAll.Name", "Groups.Support", "Permissions.Support.ViewAll.Description"),
        new(Permissions.Support.ViewUnassigned, Permissions.Support.Group, "Permissions.Support.ViewUnassigned.Name", "Groups.Support", "Permissions.Support.ViewUnassigned.Description"),
        new(Permissions.Support.CreateOnBehalf, Permissions.Support.Group, "Permissions.Support.CreateOnBehalf.Name", "Groups.Support", "Permissions.Support.CreateOnBehalf.Description"),
        new(Permissions.Support.ReplyPublic, Permissions.Support.Group, "Permissions.Support.ReplyPublic.Name", "Groups.Support", "Permissions.Support.ReplyPublic.Description"),
        new(Permissions.Support.CreateInternalNote, Permissions.Support.Group, "Permissions.Support.CreateInternalNote.Name", "Groups.Support", "Permissions.Support.CreateInternalNote.Description"),
        new(Permissions.Support.Assign, Permissions.Support.Group, "Permissions.Support.Assign.Name", "Groups.Support", "Permissions.Support.Assign.Description"),
        new(Permissions.Support.SelfAssign, Permissions.Support.Group, "Permissions.Support.SelfAssign.Name", "Groups.Support", "Permissions.Support.SelfAssign.Description"),
        new(Permissions.Support.Unassign, Permissions.Support.Group, "Permissions.Support.Unassign.Name", "Groups.Support", "Permissions.Support.Unassign.Description"),
        new(Permissions.Support.ChangeStatus, Permissions.Support.Group, "Permissions.Support.ChangeStatus.Name", "Groups.Support", "Permissions.Support.ChangeStatus.Description"),
        new(Permissions.Support.ChangePriority, Permissions.Support.Group, "Permissions.Support.ChangePriority.Name", "Groups.Support", "Permissions.Support.ChangePriority.Description"),
        new(Permissions.Support.ChangeCategory, Permissions.Support.Group, "Permissions.Support.ChangeCategory.Name", "Groups.Support", "Permissions.Support.ChangeCategory.Description"),
        new(Permissions.Support.ManageCategories, Permissions.Support.Group, "Permissions.Support.ManageCategories.Name", "Groups.Support", "Permissions.Support.ManageCategories.Description"),
        new(Permissions.Support.ManageTeams, Permissions.Support.Group, "Permissions.Support.ManageTeams.Name", "Groups.Support", "Permissions.Support.ManageTeams.Description"),
        new(Permissions.Support.ManageAgents, Permissions.Support.Group, "Permissions.Support.ManageAgents.Name", "Groups.Support", "Permissions.Support.ManageAgents.Description"),
        new(Permissions.Support.ManageSettings, Permissions.Support.Group, "Permissions.Support.ManageSettings.Name", "Groups.Support", "Permissions.Support.ManageSettings.Description"),
        new(Permissions.Support.Escalate, Permissions.Support.Group, "Permissions.Support.Escalate.Name", "Groups.Support", "Permissions.Support.Escalate.Description"),
        new(Permissions.Support.ViewReports, Permissions.Support.Group, "Permissions.Support.ViewReports.Name", "Groups.Support", "Permissions.Support.ViewReports.Description"),
        new(Permissions.Support.Export, Permissions.Support.Group, "Permissions.Support.Export.Name", "Groups.Support", "Permissions.Support.Export.Description"),
        new(Permissions.Support.RequestTempAccess, Permissions.Support.Group, "Permissions.Support.RequestTempAccess.Name", "Groups.Support", "Permissions.Support.RequestTempAccess.Description"),
        new(Permissions.Support.MergeTickets, Permissions.Support.Group, "Permissions.Support.MergeTickets.Name", "Groups.Support", "Permissions.Support.MergeTickets.Description"),
        new(Permissions.Support.ManageRelatedTickets, Permissions.Support.Group, "Permissions.Support.ManageRelatedTickets.Name", "Groups.Support", "Permissions.Support.ManageRelatedTickets.Description"),
        new(Permissions.Support.RedactContent, Permissions.Support.Group, "Permissions.Support.RedactContent.Name", "Groups.Support", "Permissions.Support.RedactContent.Description"),
        new(Permissions.Support.ManageCannedResponses, Permissions.Support.Group, "Permissions.Support.ManageCannedResponses.Name", "Groups.Support", "Permissions.Support.ManageCannedResponses.Description"),

        // Platform Settings
        new(Permissions.Settings.View, Permissions.Settings.Group, "Permissions.Settings.View.Name", "Groups.Settings", "Permissions.Settings.View.Description"),
        new(Permissions.Settings.Manage, Permissions.Settings.Group, "Permissions.Settings.Manage.Name", "Groups.Settings", "Permissions.Settings.Manage.Description"),
        new(Permissions.Settings.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.RestoreDefaults.Description"),
        new(Permissions.Settings.ViewHistory, Permissions.Settings.Group, "Permissions.Settings.ViewHistory.Name", "Groups.Settings", "Permissions.Settings.ViewHistory.Description"),
        new(Permissions.Settings.General.View, Permissions.Settings.Group, "Permissions.Settings.General.View.Name", "Groups.Settings", "Permissions.Settings.General.View.Description"),
        new(Permissions.Settings.General.Manage, Permissions.Settings.Group, "Permissions.Settings.General.Manage.Name", "Groups.Settings", "Permissions.Settings.General.Manage.Description"),
        new(Permissions.Settings.General.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.General.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.General.RestoreDefaults.Description"),
        new(Permissions.Settings.Localization.View, Permissions.Settings.Group, "Permissions.Settings.Localization.View.Name", "Groups.Settings", "Permissions.Settings.Localization.View.Description"),
        new(Permissions.Settings.Localization.Manage, Permissions.Settings.Group, "Permissions.Settings.Localization.Manage.Name", "Groups.Settings", "Permissions.Settings.Localization.Manage.Description"),
        new(Permissions.Settings.Localization.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.Localization.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.Localization.RestoreDefaults.Description"),
        new(Permissions.Settings.Authentication.View, Permissions.Settings.Group, "Permissions.Settings.Authentication.View.Name", "Groups.Settings", "Permissions.Settings.Authentication.View.Description"),
        new(Permissions.Settings.Authentication.Manage, Permissions.Settings.Group, "Permissions.Settings.Authentication.Manage.Name", "Groups.Settings", "Permissions.Settings.Authentication.Manage.Description"),
        new(Permissions.Settings.Authentication.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.Authentication.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.Authentication.RestoreDefaults.Description"),
        new(Permissions.Settings.Security.View, Permissions.Settings.Group, "Permissions.Settings.Security.View.Name", "Groups.Settings", "Permissions.Settings.Security.View.Description"),
        new(Permissions.Settings.Security.Manage, Permissions.Settings.Group, "Permissions.Settings.Security.Manage.Name", "Groups.Settings", "Permissions.Settings.Security.Manage.Description"),
        new(Permissions.Settings.Security.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.Security.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.Security.RestoreDefaults.Description"),
        new(Permissions.Settings.Email.View, Permissions.Settings.Group, "Permissions.Settings.Email.View.Name", "Groups.Settings", "Permissions.Settings.Email.View.Description"),
        new(Permissions.Settings.Email.Manage, Permissions.Settings.Group, "Permissions.Settings.Email.Manage.Name", "Groups.Settings", "Permissions.Settings.Email.Manage.Description"),
        new(Permissions.Settings.Email.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.Email.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.Email.RestoreDefaults.Description"),
        new(Permissions.Settings.Email.ViewTemplates, Permissions.Settings.Group, "Permissions.Settings.Email.ViewTemplates.Name", "Groups.Settings", "Permissions.Settings.Email.ViewTemplates.Description"),
        new(Permissions.Settings.Email.EditTemplates, Permissions.Settings.Group, "Permissions.Settings.Email.EditTemplates.Name", "Groups.Settings", "Permissions.Settings.Email.EditTemplates.Description"),
        new(Permissions.Settings.Email.PublishTemplates, Permissions.Settings.Group, "Permissions.Settings.Email.PublishTemplates.Name", "Groups.Settings", "Permissions.Settings.Email.PublishTemplates.Description"),
        new(Permissions.Settings.Email.ViewTemplateHistory, Permissions.Settings.Group, "Permissions.Settings.Email.ViewTemplateHistory.Name", "Groups.Settings", "Permissions.Settings.Email.ViewTemplateHistory.Description"),
        new(Permissions.Settings.Email.RestoreTemplateVersion, Permissions.Settings.Group, "Permissions.Settings.Email.RestoreTemplateVersion.Name", "Groups.Settings", "Permissions.Settings.Email.RestoreTemplateVersion.Description"),
        new(Permissions.Settings.Email.SendTest, Permissions.Settings.Group, "Permissions.Settings.Email.SendTest.Name", "Groups.Settings", "Permissions.Settings.Email.SendTest.Description"),
        new(Permissions.Settings.Email.TestConnection, Permissions.Settings.Group, "Permissions.Settings.Email.TestConnection.Name", "Groups.Settings", "Permissions.Settings.Email.TestConnection.Description"),
        new(Permissions.Settings.Email.ViewDeliveryLogs, Permissions.Settings.Group, "Permissions.Settings.Email.ViewDeliveryLogs.Name", "Groups.Settings", "Permissions.Settings.Email.ViewDeliveryLogs.Description"),
        new(Permissions.Settings.Email.ViewRecipientDetails, Permissions.Settings.Group, "Permissions.Settings.Email.ViewRecipientDetails.Name", "Groups.Settings", "Permissions.Settings.Email.ViewRecipientDetails.Description"),

        // Platform Settings — Notifications
        new(Permissions.Settings.Notifications.View, Permissions.Settings.Group, "Permissions.Settings.Notifications.View.Name", "Groups.Settings", "Permissions.Settings.Notifications.View.Description"),
        new(Permissions.Settings.Notifications.Manage, Permissions.Settings.Group, "Permissions.Settings.Notifications.Manage.Name", "Groups.Settings", "Permissions.Settings.Notifications.Manage.Description"),
        new(Permissions.Settings.Notifications.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.Notifications.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.Notifications.RestoreDefaults.Description"),

        // Platform Settings — Announcements
        new(Permissions.Settings.Announcements.View, Permissions.Settings.Group, "Permissions.Settings.Announcements.View.Name", "Groups.Settings", "Permissions.Settings.Announcements.View.Description"),
        new(Permissions.Settings.Announcements.Manage, Permissions.Settings.Group, "Permissions.Settings.Announcements.Manage.Name", "Groups.Settings", "Permissions.Settings.Announcements.Manage.Description"),
        new(Permissions.Settings.Announcements.Publish, Permissions.Settings.Group, "Permissions.Settings.Announcements.Publish.Name", "Groups.Settings", "Permissions.Settings.Announcements.Publish.Description"),
        new(Permissions.Settings.Announcements.Schedule, Permissions.Settings.Group, "Permissions.Settings.Announcements.Schedule.Name", "Groups.Settings", "Permissions.Settings.Announcements.Schedule.Description"),
        new(Permissions.Settings.Announcements.ViewDeliveries, Permissions.Settings.Group, "Permissions.Settings.Announcements.ViewDeliveries.Name", "Groups.Settings", "Permissions.Settings.Announcements.ViewDeliveries.Description"),

        // Platform Settings — Maintenance Mode
        new(Permissions.Settings.Maintenance.View, Permissions.Settings.Group, "Permissions.Settings.Maintenance.View.Name", "Groups.Settings", "Permissions.Settings.Maintenance.View.Description"),
        new(Permissions.Settings.Maintenance.Manage, Permissions.Settings.Group, "Permissions.Settings.Maintenance.Manage.Name", "Groups.Settings", "Permissions.Settings.Maintenance.Manage.Description"),
        new(Permissions.Settings.Maintenance.RestoreDefaults, Permissions.Settings.Group, "Permissions.Settings.Maintenance.RestoreDefaults.Name", "Groups.Settings", "Permissions.Settings.Maintenance.RestoreDefaults.Description"),

        // Platform Settings — Legal Documents
        new(Permissions.Settings.Legal.View, Permissions.Settings.Group, "Permissions.Settings.Legal.View.Name", "Groups.Settings", "Permissions.Settings.Legal.View.Description"),
        new(Permissions.Settings.Legal.Manage, Permissions.Settings.Group, "Permissions.Settings.Legal.Manage.Name", "Groups.Settings", "Permissions.Settings.Legal.Manage.Description"),
        new(Permissions.Settings.Legal.Publish, Permissions.Settings.Group, "Permissions.Settings.Legal.Publish.Name", "Groups.Settings", "Permissions.Settings.Legal.Publish.Description"),
        new(Permissions.Settings.Legal.ViewHistory, Permissions.Settings.Group, "Permissions.Settings.Legal.ViewHistory.Name", "Groups.Settings", "Permissions.Settings.Legal.ViewHistory.Description"),
        new(Permissions.Settings.Legal.RestoreVersion, Permissions.Settings.Group, "Permissions.Settings.Legal.RestoreVersion.Name", "Groups.Settings", "Permissions.Settings.Legal.RestoreVersion.Description"),

        // Platform Settings — System Health
        new(Permissions.Settings.SystemHealth.View, Permissions.Settings.Group, "Permissions.Settings.SystemHealth.View.Name", "Groups.Settings", "Permissions.Settings.SystemHealth.View.Description"),
        new(Permissions.Settings.SystemHealth.RunDiagnostics, Permissions.Settings.Group, "Permissions.Settings.SystemHealth.RunDiagnostics.Name", "Groups.Settings", "Permissions.Settings.SystemHealth.RunDiagnostics.Description"),

        // Platform Settings — Mobile App Policies
        new(Permissions.Settings.MobileApp.View, Permissions.Settings.Group, "Permissions.Settings.MobileApp.View.Name", "Groups.Settings", "Permissions.Settings.MobileApp.View.Description"),
        new(Permissions.Settings.MobileApp.Manage, Permissions.Settings.Group, "Permissions.Settings.MobileApp.Manage.Name", "Groups.Settings", "Permissions.Settings.MobileApp.Manage.Description"),
        new(Permissions.Settings.MobileApp.Activate, Permissions.Settings.Group, "Permissions.Settings.MobileApp.Activate.Name", "Groups.Settings", "Permissions.Settings.MobileApp.Activate.Description"),
        new(Permissions.Settings.MobileApp.Schedule, Permissions.Settings.Group, "Permissions.Settings.MobileApp.Schedule.Name", "Groups.Settings", "Permissions.Settings.MobileApp.Schedule.Description")
    ]);

    public static PermissionRegistry Create(IEnumerable<PermissionDefinition> definitions) =>
        new(definitions);

    public IReadOnlyList<PermissionDefinition> All => _all;

    public IReadOnlySet<string> AllKeys => _allKeys;

    public bool IsValid(string? key) =>
        !string.IsNullOrWhiteSpace(key) && _byKey.ContainsKey(key);

    public bool IsPlatformPermission(string? key) =>
        !string.IsNullOrWhiteSpace(key)
        && key.StartsWith(Permissions.PlatformPrefix, StringComparison.Ordinal)
        && _byKey.ContainsKey(key);

    public PermissionDefinition? FindByKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && _byKey.TryGetValue(key, out var def) ? def : null;

    public IReadOnlyList<IGrouping<string, PermissionDefinition>> GetGrouped() =>
        _all.GroupBy(p => p.Group, StringComparer.Ordinal).ToList();
}
