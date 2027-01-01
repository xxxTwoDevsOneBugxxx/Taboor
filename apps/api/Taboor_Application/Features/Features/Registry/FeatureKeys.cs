namespace Taboor_Application.Features.Features.Registry;

/// <summary>
/// Stable, immutable feature keys and category identifiers.
/// Core platform capabilities (Auth, RBAC, Billing/Subscriptions, Audit) are intentionally excluded.
/// </summary>
public static class FeatureKeys
{
    public const string Prefix = "Features.";

    // Available (implemented in apps/api)
    public const string BranchManagement = "Features.BranchManagement";
    public const string ServiceManagement = "Features.ServiceManagement";
    public const string CustomBranding = "Features.CustomBranding";

    // Planned (not yet implemented in apps/api)
    public const string StaffManagement = "Features.StaffManagement";
    public const string QueueManagement = "Features.QueueManagement";
    public const string AppointmentManagement = "Features.AppointmentManagement";
    public const string OnlineBooking = "Features.OnlineBooking";
    public const string PushNotifications = "Features.PushNotifications";
    public const string SmsNotifications = "Features.SmsNotifications";
    public const string AdvancedReports = "Features.AdvancedReports";
    public const string AiAssistant = "Features.AiAssistant";
    public const string DesktopApplication = "Features.DesktopApplication";

    public static readonly IReadOnlyList<string> MigrationAvailableDefaults =
    [
        BranchManagement,
        ServiceManagement,
        CustomBranding
    ];
}

public static class FeatureCategories
{
    public const string Operations = "Operations";
    public const string Scheduling = "Scheduling";
    public const string Communications = "Communications";
    public const string Branding = "Branding";
    public const string Analytics = "Analytics";
    public const string Integrations = "Integrations";
}
