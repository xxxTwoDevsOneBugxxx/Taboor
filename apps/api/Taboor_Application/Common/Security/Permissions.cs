namespace Taboor_Application.Common.Security;

/// <summary>
/// Centralized, stable, code-defined platform permission keys and claim type constant.
/// All platform permissions use the "Platform." prefix to maintain strict separation
/// from future tenant-scoped permissions.
/// </summary>
public static class Permissions
{
    public const string ClaimType = "permission";
    public const string PlatformPrefix = "Platform.";

    public static class Dashboard
    {
        public const string Group = "Dashboard";
        public const string View = "Platform.Dashboard.View";
    }

    public static class Roles
    {
        public const string Group = "Roles";
        public const string View = "Platform.Roles.View";
        public const string Create = "Platform.Roles.Create";
        public const string Edit = "Platform.Roles.Edit";
        public const string Delete = "Platform.Roles.Delete";
        public const string Activate = "Platform.Roles.Activate";
        public const string Deactivate = "Platform.Roles.Deactivate";
        public const string ManagePermissions = "Platform.Roles.ManagePermissions";
        public const string ViewAssignedUsers = "Platform.Roles.ViewAssignedUsers";
        public const string Export = "Platform.Roles.Export";
    }

    public static class Plans
    {
        public const string Group = "Plans";
        public const string View = "Platform.Plans.View";
        public const string Create = "Platform.Plans.Create";
        public const string Edit = "Platform.Plans.Edit";
        public const string Delete = "Platform.Plans.Delete";
        public const string Activate = "Platform.Plans.Activate";
        public const string Deactivate = "Platform.Plans.Deactivate";
        public const string ViewSubscribers = "Platform.Plans.ViewSubscribers";
        public const string ViewActivity = "Platform.Plans.ViewActivity";
        public const string ManagePricing = "Platform.Plans.ManagePricing";
        public const string ManageLimits = "Platform.Plans.ManageLimits";
        public const string Export = "Platform.Plans.Export";
    }

    public static class Tenants
    {
        public const string Group = "Tenants";
        public const string View = "Platform.Tenants.View";
        public const string Create = "Platform.Tenants.Create";
        public const string Edit = "Platform.Tenants.Edit";
        public const string Activate = "Platform.Tenants.Activate";
        public const string Suspend = "Platform.Tenants.Suspend";
        public const string Delete = "Platform.Tenants.Delete";
        public const string Restore = "Platform.Tenants.Restore";
        public const string PermanentDelete = "Platform.Tenants.PermanentDelete";
        public const string ViewMembers = "Platform.Tenants.ViewMembers";
        public const string ManageMembers = "Platform.Tenants.ManageMembers";
        public const string ManageOwnership = "Platform.Tenants.ManageOwnership";
        public const string ViewSensitiveData = "Platform.Tenants.ViewSensitiveData";
        public const string ViewUsage = "Platform.Tenants.ViewUsage";
        public const string ViewActivity = "Platform.Tenants.ViewActivity";
        public const string Export = "Platform.Tenants.Export";
    }

    public static class Subscriptions
    {
        public const string Group = "Subscriptions";
        public const string View = "Platform.Subscriptions.View";
        public const string Create = "Platform.Subscriptions.Create";
        public const string Renew = "Platform.Subscriptions.Renew";
        public const string ChangePlan = "Platform.Subscriptions.ChangePlan";
        public const string Cancel = "Platform.Subscriptions.Cancel";
        public const string UndoCancellation = "Platform.Subscriptions.UndoCancellation";
        public const string ExtendTrial = "Platform.Subscriptions.ExtendTrial";
        public const string ConvertTrial = "Platform.Subscriptions.ConvertTrial";
        public const string ViewHistory = "Platform.Subscriptions.ViewHistory";
        public const string ViewActivity = "Platform.Subscriptions.ViewActivity";
        public const string ViewUsage = "Platform.Subscriptions.ViewUsage";
        public const string Export = "Platform.Subscriptions.Export";
    }

    public static class Billing
    {
        public const string Group = "Billing";
        public const string View = "Platform.Billing.View";
        public const string Collect = "Platform.Billing.Collect";
        public const string Refund = "Platform.Billing.Refund";
        public const string ManageInvoices = "Platform.Billing.ManageInvoices";
        public const string Override = "Platform.Billing.Override";
        public const string ManageGateways = "Platform.Billing.ManageGateways";
        public const string ManageSettings = "Platform.Billing.ManageSettings";
        public const string Reconcile = "Platform.Billing.Reconcile";
        public const string RestoreEntitlement = "Platform.Billing.RestoreEntitlement";
        public const string Export = "Platform.Billing.Export";
    }

    public static class Users
    {
        public const string Group = "Users";
        public const string View = "Platform.Users.View";
        public const string Create = "Platform.Users.Create";
        public const string Edit = "Platform.Users.Edit";
        public const string ChangeEmail = "Platform.Users.ChangeEmail";
        public const string ManageRoles = "Platform.Users.ManageRoles";
        public const string ManageMemberships = "Platform.Users.ManageMemberships";
        public const string ResendInvitation = "Platform.Users.ResendInvitation";
        public const string CancelInvitation = "Platform.Users.CancelInvitation";
        public const string Block = "Platform.Users.Block";
        public const string Unblock = "Platform.Users.Unblock";
        public const string ResetPassword = "Platform.Users.ResetPassword";
        public const string ViewSessions = "Platform.Users.ViewSessions";
        public const string RevokeSessions = "Platform.Users.RevokeSessions";
        public const string Delete = "Platform.Users.Delete";
        public const string ViewDeleted = "Platform.Users.ViewDeleted";
        public const string Restore = "Platform.Users.Restore";
        public const string PermanentDelete = "Platform.Users.PermanentDelete";
        public const string ViewActivity = "Platform.Users.ViewActivity";
        public const string Export = "Platform.Users.Export";
    }

    public static class History
    {
        public const string Group = "History";
        public const string View = "Platform.History.View";
        public const string ViewSensitiveData = "Platform.History.ViewSensitiveData";
        public const string Export = "Platform.History.Export";
    }

    public static class Features
    {
        public const string Group = "Features";
        public const string View = "Platform.Features.View";
        public const string ManageGlobalFlags = "Platform.Features.ManageGlobalFlags";
        public const string ManagePlanEntitlements = "Platform.Features.ManagePlanEntitlements";
        public const string ManageTenantOverrides = "Platform.Features.ManageTenantOverrides";
        public const string ManageBranchOverrides = "Platform.Features.ManageBranchOverrides";
        public const string ViewAffectedTenants = "Platform.Features.ViewAffectedTenants";
        public const string ViewActivity = "Platform.Features.ViewActivity";
        public const string Export = "Platform.Features.Export";
    }

    public static class Reports
    {
        public const string Group = "Reports";
        public const string View = "Platform.Reports.View";
        public const string ViewTenants = "Platform.Reports.ViewTenants";
        public const string ViewSubscriptions = "Platform.Reports.ViewSubscriptions";
        public const string ViewPlans = "Platform.Reports.ViewPlans";
        public const string ViewUsers = "Platform.Reports.ViewUsers";
        public const string ViewFeatures = "Platform.Reports.ViewFeatures";
        public const string ViewCommercial = "Platform.Reports.ViewCommercial";
        public const string Export = "Platform.Reports.Export";
    }

    public static class Support
    {
        public const string Group = "Support";
        public const string ViewAssigned = "Platform.Support.ViewAssigned";
        public const string ViewAll = "Platform.Support.ViewAll";
        public const string ViewUnassigned = "Platform.Support.ViewUnassigned";
        public const string CreateOnBehalf = "Platform.Support.CreateOnBehalf";
        public const string ReplyPublic = "Platform.Support.ReplyPublic";
        public const string CreateInternalNote = "Platform.Support.CreateInternalNote";
        public const string Assign = "Platform.Support.Assign";
        public const string SelfAssign = "Platform.Support.SelfAssign";
        public const string Unassign = "Platform.Support.Unassign";
        public const string ChangeStatus = "Platform.Support.ChangeStatus";
        public const string ChangePriority = "Platform.Support.ChangePriority";
        public const string ChangeCategory = "Platform.Support.ChangeCategory";
        public const string ManageCategories = "Platform.Support.ManageCategories";
        public const string ManageTeams = "Platform.Support.ManageTeams";
        public const string ManageAgents = "Platform.Support.ManageAgents";
        public const string ManageSettings = "Platform.Support.ManageSettings";
        public const string Escalate = "Platform.Support.Escalate";
        public const string ViewReports = "Platform.Support.ViewReports";
        public const string Export = "Platform.Support.Export";
        public const string RequestTempAccess = "Platform.Support.RequestTempAccess";
        public const string MergeTickets = "Platform.Support.MergeTickets";
        public const string ManageRelatedTickets = "Platform.Support.ManageRelatedTickets";
        public const string RedactContent = "Platform.Support.RedactContent";
        public const string ManageCannedResponses = "Platform.Support.ManageCannedResponses";
    }

    public static class Settings
    {
        public const string Group = "Settings";
        public const string View = "Platform.Settings.View";
        public const string Manage = "Platform.Settings.Manage";
        public const string RestoreDefaults = "Platform.Settings.RestoreDefaults";
        public const string ViewHistory = "Platform.Settings.ViewHistory";

        public static class General
        {
            public const string View = "Platform.Settings.General.View";
            public const string Manage = "Platform.Settings.General.Manage";
            public const string RestoreDefaults = "Platform.Settings.General.RestoreDefaults";
        }

        public static class Localization
        {
            public const string View = "Platform.Settings.Localization.View";
            public const string Manage = "Platform.Settings.Localization.Manage";
            public const string RestoreDefaults = "Platform.Settings.Localization.RestoreDefaults";
        }

        public static class Authentication
        {
            public const string View = "Platform.Settings.Authentication.View";
            public const string Manage = "Platform.Settings.Authentication.Manage";
            public const string RestoreDefaults = "Platform.Settings.Authentication.RestoreDefaults";
        }

        public static class Security
        {
            public const string View = "Platform.Settings.Security.View";
            public const string Manage = "Platform.Settings.Security.Manage";
            public const string RestoreDefaults = "Platform.Settings.Security.RestoreDefaults";
        }

        public static class Email
        {
            public const string View = "Platform.Settings.Email.View";
            public const string Manage = "Platform.Settings.Email.Manage";
            public const string RestoreDefaults = "Platform.Settings.Email.RestoreDefaults";
            public const string ViewTemplates = "Platform.Settings.Email.ViewTemplates";
            public const string EditTemplates = "Platform.Settings.Email.EditTemplates";
            public const string PublishTemplates = "Platform.Settings.Email.PublishTemplates";
            public const string ViewTemplateHistory = "Platform.Settings.Email.ViewTemplateHistory";
            public const string RestoreTemplateVersion = "Platform.Settings.Email.RestoreTemplateVersion";
            public const string SendTest = "Platform.Settings.Email.SendTest";
            public const string TestConnection = "Platform.Settings.Email.TestConnection";
            public const string ViewDeliveryLogs = "Platform.Settings.Email.ViewDeliveryLogs";
            public const string ViewRecipientDetails = "Platform.Settings.Email.ViewRecipientDetails";
        }

        public static class Notifications
        {
            public const string View = "Platform.Settings.Notifications.View";
            public const string Manage = "Platform.Settings.Notifications.Manage";
            public const string RestoreDefaults = "Platform.Settings.Notifications.RestoreDefaults";
        }

        public static class Announcements
        {
            public const string View = "Platform.Settings.Announcements.View";
            public const string Manage = "Platform.Settings.Announcements.Manage";
            public const string Publish = "Platform.Settings.Announcements.Publish";
            public const string Schedule = "Platform.Settings.Announcements.Schedule";
            public const string ViewDeliveries = "Platform.Settings.Announcements.ViewDeliveries";
        }

        public static class Maintenance
        {
            public const string View = "Platform.Settings.Maintenance.View";
            public const string Manage = "Platform.Settings.Maintenance.Manage";
            public const string RestoreDefaults = "Platform.Settings.Maintenance.RestoreDefaults";
        }

        public static class Legal
        {
            public const string View = "Platform.Settings.Legal.View";
            public const string Manage = "Platform.Settings.Legal.Manage";
            public const string Publish = "Platform.Settings.Legal.Publish";
            public const string ViewHistory = "Platform.Settings.Legal.ViewHistory";
            public const string RestoreVersion = "Platform.Settings.Legal.RestoreVersion";
        }

        public static class SystemHealth
        {
            public const string View = "Platform.Settings.SystemHealth.View";
            public const string RunDiagnostics = "Platform.Settings.SystemHealth.RunDiagnostics";
        }

        public static class MobileApp
        {
            public const string View = "Platform.Settings.MobileApp.View";
            public const string Manage = "Platform.Settings.MobileApp.Manage";
            public const string Activate = "Platform.Settings.MobileApp.Activate";
            public const string Schedule = "Platform.Settings.MobileApp.Schedule";
        }
    }
}
