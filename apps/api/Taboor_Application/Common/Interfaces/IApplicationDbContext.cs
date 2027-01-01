using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Settings;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Abstraction for the application's primary database context.
/// Exposes entity DbSets and transaction commit capabilities directly to use case handlers.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<ApplicationUser> ApplicationUsers { get; set; }
    DbSet<ApplicationRole> Roles { get; set; }
    DbSet<IdentityUserRole<string>> UserRoles { get; set; }
    DbSet<IdentityUserClaim<string>> UserClaims { get; set; }
    DbSet<IdentityUserLogin<string>> UserLogins { get; set; }
    DbSet<IdentityUserToken<string>> UserTokens { get; set; }
    DbSet<IdentityRoleClaim<string>> RoleClaims { get; set; }
    DbSet<RefreshToken> RefreshTokens { get; set; }
    DbSet<UserPasswordHistory> UserPasswordHistories { get; set; }
    DbSet<OtpCode> OtpCodes { get; set; }
    DbSet<UserInvitation> UserInvitations { get; set; }
    DbSet<PendingEmailChange> PendingEmailChanges { get; set; }
    DbSet<AuditLog> AuditLogs { get; set; }
    DbSet<Plan> Plans { get; set; }
    DbSet<PlanPrice> PlanPrices { get; set; }
    DbSet<Tenant> Tenants { get; set; }
    DbSet<TenantSubscription> TenantSubscriptions { get; set; }
    DbSet<TenantSubscriptionTermHistory> TenantSubscriptionTermHistories { get; set; }
    DbSet<TenantMember> TenantMembers { get; set; }
    DbSet<Branch> Branches { get; set; }
    DbSet<Service> Services { get; set; }
    DbSet<BranchService> BranchServices { get; set; }
    DbSet<GlobalFeatureFlag> GlobalFeatureFlags { get; set; }
    DbSet<PlanFeatureEntitlement> PlanFeatureEntitlements { get; set; }
    DbSet<TenantSubscriptionFeatureEntitlement> TenantSubscriptionFeatureEntitlements { get; set; }
    DbSet<TenantSubscriptionTermFeatureEntitlement> TenantSubscriptionTermFeatureEntitlements { get; set; }
    DbSet<FeatureOverride> FeatureOverrides { get; set; }
    DbSet<FeatureConfigVersion> FeatureConfigVersions { get; set; }
    DbSet<UserDailyActivity> UserDailyActivities { get; set; }
    DbSet<FeatureDailyUsage> FeatureDailyUsages { get; set; }
    DbSet<AnalyticsCoverageState> AnalyticsCoverageStates { get; set; }
    DbSet<SupportCategory> SupportCategories { get; set; }
    DbSet<SupportTeam> SupportTeams { get; set; }
    DbSet<SupportTeamMember> SupportTeamMembers { get; set; }
    DbSet<SupportTeamCategory> SupportTeamCategories { get; set; }
    DbSet<SupportAgentProfile> SupportAgentProfiles { get; set; }
    DbSet<SupportAgentCategory> SupportAgentCategories { get; set; }
    DbSet<SupportAgentPreference> SupportAgentPreferences { get; set; }
    DbSet<SupportTicket> SupportTickets { get; set; }
    DbSet<SupportTicketMessage> SupportTicketMessages { get; set; }
    DbSet<SupportTicketAttachment> SupportTicketAttachments { get; set; }
    DbSet<SupportTicketReadState> SupportTicketReadStates { get; set; }
    DbSet<SupportTicketLink> SupportTicketLinks { get; set; }
    DbSet<SupportRelatedTicket> SupportRelatedTickets { get; set; }
    DbSet<SupportCannedResponse> SupportCannedResponses { get; set; }
    DbSet<SupportSavedView> SupportSavedViews { get; set; }
    DbSet<SupportTicketCsat> SupportTicketCsats { get; set; }
    DbSet<SupportTemporaryAccessRequest> SupportTemporaryAccessRequests { get; set; }
    DbSet<SupportSettings> SupportSettings { get; set; }
    DbSet<PlatformNotification> PlatformNotifications { get; set; }
    DbSet<NotificationPreference> NotificationPreferences { get; set; }
    DbSet<NotificationDeliveryLog> NotificationDeliveryLogs { get; set; }
    DbSet<PlatformSettingSection> PlatformSettingSections { get; set; }
    DbSet<PlatformSettingEntry> PlatformSettingEntries { get; set; }
    DbSet<EmailTemplate> EmailTemplates { get; set; }
    DbSet<EmailTemplateDraft> EmailTemplateDrafts { get; set; }
    DbSet<EmailTemplateVersion> EmailTemplateVersions { get; set; }
    DbSet<EmailDeliveryLog> EmailDeliveryLogs { get; set; }
    DbSet<PlatformAnnouncement> PlatformAnnouncements { get; set; }
    DbSet<PlatformAnnouncementDelivery> PlatformAnnouncementDeliveries { get; set; }
    DbSet<LegalDocument> LegalDocuments { get; set; }
    DbSet<LegalDocumentVersion> LegalDocumentVersions { get; set; }
    DbSet<LegalDocumentAcceptance> LegalDocumentAcceptances { get; set; }
    DbSet<MobileAppReleasePolicy> MobileAppReleasePolicies { get; set; }
    DbSet<BillingSettings> BillingSettings { get; set; }
    DbSet<BillingNotificationEventConfig> BillingNotificationEventConfigs { get; set; }
    DbSet<BillingDocumentSequence> BillingDocumentSequences { get; set; }
    DbSet<SystemCacheVersion> SystemCacheVersions { get; set; }
    DbSet<PaymentGateway> PaymentGateways { get; set; }
    DbSet<PaymentGatewayCredential> PaymentGatewayCredentials { get; set; }
    DbSet<BillingInvoice> BillingInvoices { get; set; }
    DbSet<BillingInvoiceLineItem> BillingInvoiceLineItems { get; set; }
    DbSet<BillingPayment> BillingPayments { get; set; }
    DbSet<BillingPaymentAttempt> BillingPaymentAttempts { get; set; }
    DbSet<BillingPaymentAllocation> BillingPaymentAllocations { get; set; }
    DbSet<BillingReceipt> BillingReceipts { get; set; }
    DbSet<BillingCreditNote> BillingCreditNotes { get; set; }
    DbSet<BillingRefund> BillingRefunds { get; set; }
    DbSet<TenantAccountCreditBalance> TenantAccountCreditBalances { get; set; }
    DbSet<TenantAccountCreditLedgerEntry> TenantAccountCreditLedgerEntries { get; set; }
    DbSet<WebhookEventLog> WebhookEventLogs { get; set; }
    DbSet<OnlinePaymentLink> OnlinePaymentLinks { get; set; }
    DbSet<TenantPaymentMethod> TenantPaymentMethods { get; set; }
    DbSet<SubscriptionBillingConsent> SubscriptionBillingConsents { get; set; }
    DbSet<ScheduledPlanChange> ScheduledPlanChanges { get; set; }
    DbSet<PriceChangeNotice> PriceChangeNotices { get; set; }
    DbSet<PaymentDispute> PaymentDisputes { get; set; }
    DbSet<PaymentDisputeAccountingHistory> PaymentDisputeAccountingHistories { get; set; }
    DbSet<ReconciliationRun> ReconciliationRuns { get; set; }
    DbSet<ReconciliationDiscrepancy> ReconciliationDiscrepancies { get; set; }
    DbSet<BillingScheduledJob> BillingScheduledJobs { get; set; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IDbContextTransaction> BeginTransactionAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}
