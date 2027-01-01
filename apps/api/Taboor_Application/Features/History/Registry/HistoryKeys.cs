namespace Taboor_Application.Features.History.Registry;

/// <summary>
/// Canonical module keys used for audit history classification, filtering, authorization, and localization.
/// </summary>
public static class HistoryModuleKeys
{
    public const string Roles = "roles";
    public const string Users = "users";
    public const string Plans = "plans";
    public const string Tenants = "tenants";
    public const string Subscriptions = "subscriptions";
    public const string Features = "features";
    public const string History = "history";
    public const string Reports = "reports";
    public const string Support = "support";
    public const string Settings = "settings";
    public const string Billing = "billing";
    public const string System = "system";

    public static readonly IReadOnlyList<string> PlatformModules =
    [
        Roles,
        Users,
        Plans,
        Tenants,
        Subscriptions,
        Features,
        History,
        Reports,
        Support,
        Settings,
        Billing
    ];
}

/// <summary>
/// Canonical action categories used for audit history filtering and localization.
/// </summary>
public static class HistoryActionKeys
{
    public const string Create = "create";
    public const string Update = "update";
    public const string Delete = "delete";
    public const string Activate = "activate";
    public const string Deactivate = "deactivate";
    public const string Block = "block";
    public const string Unblock = "unblock";
    public const string Restore = "restore";
    public const string Suspend = "suspend";
    public const string Renew = "renew";
    public const string Cancel = "cancel";
    public const string View = "view";
    public const string Security = "security";
    public const string Invite = "invite";
    public const string Membership = "membership";
}

/// <summary>
/// Canonical event keys registered in <see cref="HistoryEventRegistry"/>.
/// </summary>
public static class HistoryEventKeys
{
    // Roles
    public const string RoleCreated = "roles.created";
    public const string RoleUpdated = "roles.updated";
    public const string RolePermissionsUpdated = "roles.permissions_updated";
    public const string RoleActivated = "roles.activated";
    public const string RoleDeactivated = "roles.deactivated";
    public const string RoleDeleted = "roles.deleted";
    public const string RoleViewed = "roles.viewed";

    // Users
    public const string UserCreated = "users.created";
    public const string UserUpdated = "users.updated";
    public const string UserRolesUpdated = "users.roles_updated";
    public const string UserBlocked = "users.blocked";
    public const string UserBlockUpdated = "users.block_updated";
    public const string UserUnblocked = "users.unblocked";
    public const string UserSoftDeleted = "users.soft_deleted";
    public const string UserRestored = "users.restored";
    public const string UserPermanentlyDeleted = "users.permanently_deleted";
    public const string UserPasswordResetRequested = "users.password_reset_requested";
    public const string UserEmailChanged = "users.email_changed";
    public const string UserEmailChangeRequested = "users.email_change_requested";
    public const string UserEmailChangeCompleted = "users.email_change_completed";
    public const string UserSessionRevoked = "users.session_revoked";
    public const string UserAllSessionsRevoked = "users.all_sessions_revoked";
    public const string UserMembershipAdded = "users.membership_added";
    public const string UserMembershipUpdated = "users.membership_updated";
    public const string UserMembershipRemoved = "users.membership_removed";
    public const string UserInvitationAccepted = "users.invitation_accepted";
    public const string UserInvitationCancelled = "users.invitation_cancelled";
    public const string UserInvitationResent = "users.invitation_resent";
    public const string UserViewed = "users.viewed";

    // Plans
    public const string PlanCreated = "plans.created";
    public const string PlanUpdated = "plans.updated";
    public const string PlanPricingUpdated = "plans.pricing_updated";
    public const string PlanLimitsUpdated = "plans.limits_updated";
    public const string PlanActivated = "plans.activated";
    public const string PlanDeactivated = "plans.deactivated";
    public const string PlanDeleted = "plans.deleted";
    public const string PlanViewed = "plans.viewed";

    // Tenants
    public const string TenantCreated = "tenants.created";
    public const string TenantUpdated = "tenants.updated";
    public const string TenantActivated = "tenants.activated";
    public const string TenantSuspended = "tenants.suspended";
    public const string TenantDeleted = "tenants.deleted";
    public const string TenantRestored = "tenants.restored";
    public const string TenantPermanentlyDeleted = "tenants.permanently_deleted";
    public const string TenantMemberAdded = "tenants.member_added";
    public const string TenantMemberInvited = "tenants.member_invited";
    public const string TenantMemberUpdated = "tenants.member_updated";
    public const string TenantMemberActivated = "tenants.member_activated";
    public const string TenantMemberDeactivated = "tenants.member_deactivated";
    public const string TenantMemberRemoved = "tenants.member_removed";
    public const string TenantOwnershipTransferred = "tenants.ownership_transferred";
    public const string TenantViewed = "tenants.viewed";

    // Subscriptions
    public const string SubscriptionCreated = "subscriptions.created";
    public const string TrialCreated = "subscriptions.trial_created";
    public const string TrialExtended = "subscriptions.trial_extended";
    public const string TrialConverted = "subscriptions.trial_converted";
    public const string SubscriptionPlanUpgraded = "subscriptions.plan_upgraded";
    public const string SubscriptionPlanDowngraded = "subscriptions.plan_downgraded";
    public const string SubscriptionPlanChanged = "subscriptions.plan_changed";
    public const string SubscriptionRenewedKeepingTerms = "subscriptions.renewed_keeping_terms";
    public const string SubscriptionRenewedCurrentTerms = "subscriptions.renewed_current_terms";
    public const string SubscriptionCancellationScheduled = "subscriptions.cancellation_scheduled";
    public const string SubscriptionCancellationUndone = "subscriptions.cancellation_undone";
    public const string SubscriptionCancellationExecuted = "subscriptions.cancellation_executed";
    public const string SubscriptionCancelled = "subscriptions.cancelled";
    public const string SubscriptionExpired = "subscriptions.expired";
    public const string TrialExpired = "subscriptions.trial_expired";
    public const string SubscriptionAutoRenewUpdated = "subscriptions.auto_renew_updated";
    public const string SubscriptionViewed = "subscriptions.viewed";

    // Features & Entitlements
    public const string FeatureGlobalUpdated = "features.global_updated";
    public const string FeatureGlobalRestricted = "features.global_restricted";
    public const string FeatureGlobalRestored = "features.global_restored";
    public const string FeatureGlobalExpired = "features.global_expired";
    public const string PlanEntitlementsUpdated = "features.plan_entitlements_updated";
    public const string TenantFeatureOverrideCreated = "features.tenant_override_created";
    public const string TenantFeatureOverrideUpdated = "features.tenant_override_updated";
    public const string TenantFeatureOverrideRevoked = "features.tenant_override_revoked";
    public const string BranchFeatureOverrideCreated = "features.branch_override_created";
    public const string BranchFeatureOverrideUpdated = "features.branch_override_updated";
    public const string BranchFeatureOverrideRevoked = "features.branch_override_revoked";
    public const string FeatureOverrideExpired = "features.override_expired";
    public const string FeatureViewed = "features.viewed";

    // History
    public const string HistoryViewed = "history.viewed";

    // Reports & Exports
    public const string ReportsLandingViewed = "reports.landing_viewed";
    public const string ReportViewed = "reports.report_viewed";
    public const string ReportExported = "reports.exported";
    public const string ModuleExported = "exports.module_exported";

    // Support
    public const string SupportTicketCreated = "support.ticket_created";
    public const string SupportTicketStatusChanged = "support.ticket_status_changed";
    public const string SupportTicketPriorityChanged = "support.ticket_priority_changed";
    public const string SupportTicketCategoryChanged = "support.ticket_category_changed";
    public const string SupportTicketAssigned = "support.ticket_assigned";
    public const string SupportTicketUnassigned = "support.ticket_unassigned";
    public const string SupportTicketTransferred = "support.ticket_transferred";
    public const string SupportTicketEscalated = "support.ticket_escalated";
    public const string SupportTicketSlaBreached = "support.ticket_sla_breached";
    public const string SupportTicketResolved = "support.ticket_resolved";
    public const string SupportTicketClosed = "support.ticket_closed";
    public const string SupportTicketReopened = "support.ticket_reopened";
    public const string SupportTicketMerged = "support.ticket_merged";
    public const string SupportTicketArchived = "support.ticket_archived";
    public const string SupportTicketRelatedChanged = "support.ticket_related_changed";
    public const string SupportTicketContentRedacted = "support.ticket_content_redacted";
    public const string SupportTempAccessRequested = "support.temp_access_requested";
    public const string SupportTempAccessDecided = "support.temp_access_decided";
    public const string SupportTempAccessRevoked = "support.temp_access_revoked";
    public const string SupportTempAccessUsed = "support.temp_access_used";
    public const string SupportConfigUpdated = "support.config_updated";

    // Platform Settings
    public const string PlatformSettingsUpdated = "settings.section_updated";
    public const string PlatformSettingsReset = "settings.section_reset";

    // Billing Settings & Gateways
    public const string BillingSettingsUpdated = "billing.settings_updated";
    public const string BillingGatewayUpdated = "billing.gateway_updated";
    public const string BillingGatewayToggled = "billing.gateway_toggled";
    public const string BillingGatewayDefaultChanged = "billing.gateway_default_changed";
    public const string BillingGatewayCredentialsUpdated = "billing.gateway_credentials_updated";

    // Billing Invoices, Receipts & Credit Notes
    public const string BillingInvoiceDraftCreated = "billing.invoice_draft_created";
    public const string BillingInvoiceDraftUpdated = "billing.invoice_draft_updated";
    public const string BillingInvoiceDraftDeleted = "billing.invoice_draft_deleted";
    public const string BillingInvoiceIssued = "billing.invoice_issued";
    public const string BillingInvoiceVoided = "billing.invoice_voided";
    public const string BillingReceiptIssued = "billing.receipt_issued";
    public const string BillingCreditNoteIssued = "billing.credit_note_issued";

    // Billing Payments
    public const string BillingPaymentInitiated = "billing.payment_initiated";
    public const string BillingPaymentConfirmed = "billing.payment_confirmed";
    public const string BillingPaymentFailed = "billing.payment_failed";
    public const string BillingPaymentOutcomeUnknown = "billing.payment_outcome_unknown";

    // Billing Manual Operations & Overrides
    public const string BillingManualPaymentRecorded = "billing.manual_payment_recorded";
    public const string BillingPaymentLinkCreated = "billing.payment_link_created";
    public const string BillingInvoiceComplimentarySettled = "billing.invoice_complimentary_settled";
    public const string BillingSubscriptionActivationOverridden = "billing.subscription_activation_overridden";

    // Billing Saved Payment Methods
    public const string BillingPaymentMethodRegistered = "billing.payment_method_registered";
    public const string BillingPaymentMethodDefaultChanged = "billing.payment_method_default_changed";
    public const string BillingPaymentMethodBackupChanged = "billing.payment_method_backup_changed";
    public const string BillingPaymentMethodRemoved = "billing.payment_method_removed";

    // Billing Refunds & Account Credits
    public const string BillingRefundExecuted = "billing.refund_executed";
    public const string BillingAccountCreditAdjusted = "billing.account_credit_adjusted";
    public const string BillingAccountCreditApplied = "billing.account_credit_applied";

    // Billing Disputes & Reconciliation
    public const string BillingDisputeOpened = "billing.dispute_opened";
    public const string BillingDisputeResolved = "billing.dispute_resolved";
    public const string BillingReconciliationRun = "billing.reconciliation_run";
    public const string BillingReconciliationDiscrepancyResolved = "billing.reconciliation_discrepancy_resolved";

    // Platform Dashboard
    public const string DashboardTestPreviewAccessed = "Dashboard.TestPreviewAccessed";
}
