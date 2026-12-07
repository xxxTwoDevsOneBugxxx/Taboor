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
    }

    public static class Tenants
    {
        public const string Group = "Tenants";
        public const string View = "Platform.Tenants.View";
        public const string Create = "Platform.Tenants.Create";
        public const string Edit = "Platform.Tenants.Edit";
        public const string Activate = "Platform.Tenants.Activate";
        public const string Suspend = "Platform.Tenants.Suspend";
    }

    public static class Subscriptions
    {
        public const string Group = "Subscriptions";
        public const string ChangePlan = "Platform.Subscriptions.ChangePlan";
        public const string Renew = "Platform.Subscriptions.Renew";
        public const string Cancel = "Platform.Subscriptions.Cancel";
    }
}
