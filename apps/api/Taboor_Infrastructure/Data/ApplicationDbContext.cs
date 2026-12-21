using System.Data;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Settings;
using Taboor_Domain.Entities.Support;

namespace Taboor_Infrastructure.DB
{
    /// <summary>
    /// The Entity Framework Core database context for the Taboor application.
    /// Implements IApplicationDbContext to expose database sets to use case handlers.
    /// </summary>
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>, IApplicationDbContext, IDataProtectionKeyContext
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ApplicationDbContext"/> class.
        /// </summary>
        /// <param name="options">The database context options.</param>
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
        public DbSet<ApplicationUser> ApplicationUsers { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<UserPasswordHistory> UserPasswordHistories { get; set; }
        public DbSet<OtpCode> OtpCodes { get; set; }
        public DbSet<UserInvitation> UserInvitations { get; set; }
        public DbSet<PendingEmailChange> PendingEmailChanges { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<Plan> Plans { get; set; }
        public DbSet<PlanPrice> PlanPrices { get; set; }
        public DbSet<Tenant> Tenants { get; set; }
        public DbSet<TenantSubscription> TenantSubscriptions { get; set; }
        public DbSet<TenantSubscriptionTermHistory> TenantSubscriptionTermHistories { get; set; }
        public DbSet<TenantMember> TenantMembers { get; set; }
        public DbSet<Branch> Branches { get; set; }
        public DbSet<Service> Services { get; set; }
        public DbSet<BranchService> BranchServices { get; set; }
        public DbSet<GlobalFeatureFlag> GlobalFeatureFlags { get; set; }
        public DbSet<PlanFeatureEntitlement> PlanFeatureEntitlements { get; set; }
        public DbSet<TenantSubscriptionFeatureEntitlement> TenantSubscriptionFeatureEntitlements { get; set; }
        public DbSet<TenantSubscriptionTermFeatureEntitlement> TenantSubscriptionTermFeatureEntitlements { get; set; }
        public DbSet<FeatureOverride> FeatureOverrides { get; set; }
        public DbSet<FeatureConfigVersion> FeatureConfigVersions { get; set; }
        public DbSet<UserDailyActivity> UserDailyActivities { get; set; }
        public DbSet<FeatureDailyUsage> FeatureDailyUsages { get; set; }
        public DbSet<AnalyticsCoverageState> AnalyticsCoverageStates { get; set; }
        public DbSet<SupportCategory> SupportCategories { get; set; }
        public DbSet<SupportTeam> SupportTeams { get; set; }
        public DbSet<SupportTeamMember> SupportTeamMembers { get; set; }
        public DbSet<SupportTeamCategory> SupportTeamCategories { get; set; }
        public DbSet<SupportAgentProfile> SupportAgentProfiles { get; set; }
        public DbSet<SupportAgentCategory> SupportAgentCategories { get; set; }
        public DbSet<SupportAgentPreference> SupportAgentPreferences { get; set; }
        public DbSet<SupportTicket> SupportTickets { get; set; }
        public DbSet<SupportTicketMessage> SupportTicketMessages { get; set; }
        public DbSet<SupportTicketAttachment> SupportTicketAttachments { get; set; }
        public DbSet<SupportTicketReadState> SupportTicketReadStates { get; set; }
        public DbSet<SupportTicketLink> SupportTicketLinks { get; set; }
        public DbSet<SupportRelatedTicket> SupportRelatedTickets { get; set; }
        public DbSet<SupportCannedResponse> SupportCannedResponses { get; set; }
        public DbSet<SupportSavedView> SupportSavedViews { get; set; }
        public DbSet<SupportTicketCsat> SupportTicketCsats { get; set; }
        public DbSet<SupportTemporaryAccessRequest> SupportTemporaryAccessRequests { get; set; }
        public DbSet<SupportSettings> SupportSettings { get; set; }
        public DbSet<PlatformNotification> PlatformNotifications { get; set; }
        public DbSet<NotificationPreference> NotificationPreferences { get; set; }
        public DbSet<NotificationDeliveryLog> NotificationDeliveryLogs { get; set; }
        public DbSet<PlatformSettingSection> PlatformSettingSections { get; set; }
        public DbSet<PlatformSettingEntry> PlatformSettingEntries { get; set; }
        public DbSet<EmailTemplate> EmailTemplates { get; set; }
        public DbSet<EmailTemplateDraft> EmailTemplateDrafts { get; set; }
        public DbSet<EmailTemplateVersion> EmailTemplateVersions { get; set; }
        public DbSet<EmailDeliveryLog> EmailDeliveryLogs { get; set; }
        public DbSet<PlatformAnnouncement> PlatformAnnouncements { get; set; }
        public DbSet<PlatformAnnouncementDelivery> PlatformAnnouncementDeliveries { get; set; }
        public DbSet<LegalDocument> LegalDocuments { get; set; }
        public DbSet<LegalDocumentVersion> LegalDocumentVersions { get; set; }
        public DbSet<LegalDocumentAcceptance> LegalDocumentAcceptances { get; set; }
        public DbSet<MobileAppReleasePolicy> MobileAppReleasePolicies { get; set; }
        public DbSet<BillingSettings> BillingSettings { get; set; }
        public DbSet<BillingNotificationEventConfig> BillingNotificationEventConfigs { get; set; }
        public DbSet<BillingDocumentSequence> BillingDocumentSequences { get; set; }
        public DbSet<SystemCacheVersion> SystemCacheVersions { get; set; }
        public DbSet<PaymentGateway> PaymentGateways { get; set; }
        public DbSet<PaymentGatewayCredential> PaymentGatewayCredentials { get; set; }
        public DbSet<BillingInvoice> BillingInvoices { get; set; }
        public DbSet<BillingInvoiceLineItem> BillingInvoiceLineItems { get; set; }
        public DbSet<BillingPayment> BillingPayments { get; set; }
        public DbSet<BillingPaymentAttempt> BillingPaymentAttempts { get; set; }
        public DbSet<BillingPaymentAllocation> BillingPaymentAllocations { get; set; }
        public DbSet<BillingReceipt> BillingReceipts { get; set; }
        public DbSet<BillingCreditNote> BillingCreditNotes { get; set; }
        public DbSet<BillingRefund> BillingRefunds { get; set; }
        public DbSet<TenantAccountCreditBalance> TenantAccountCreditBalances { get; set; }
        public DbSet<TenantAccountCreditLedgerEntry> TenantAccountCreditLedgerEntries { get; set; }
        public DbSet<WebhookEventLog> WebhookEventLogs { get; set; }
        public DbSet<OnlinePaymentLink> OnlinePaymentLinks { get; set; }
        public DbSet<TenantPaymentMethod> TenantPaymentMethods { get; set; }
        public DbSet<SubscriptionBillingConsent> SubscriptionBillingConsents { get; set; }
        public DbSet<ScheduledPlanChange> ScheduledPlanChanges { get; set; }
        public DbSet<PriceChangeNotice> PriceChangeNotices { get; set; }
        public DbSet<PaymentDispute> PaymentDisputes { get; set; }
    public DbSet<PaymentDisputeAccountingHistory> PaymentDisputeAccountingHistories { get; set; }
        public DbSet<ReconciliationRun> ReconciliationRuns { get; set; }
        public DbSet<ReconciliationDiscrepancy> ReconciliationDiscrepancies { get; set; }
        public DbSet<BillingScheduledJob> BillingScheduledJobs { get; set; }

        public Task<IDbContextTransaction> BeginTransactionAsync(
            IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
            CancellationToken cancellationToken = default)
            => Database.BeginTransactionAsync(isolationLevel, cancellationToken);

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            EnforceBillingDocumentImmutability();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            EnforceBillingDocumentImmutability();
            return base.SaveChangesAsync(cancellationToken);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            EnforceBillingDocumentImmutability();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void EnforceBillingDocumentImmutability()
        {
            var allowedPostIssueInvoiceProperties = new HashSet<string>(StringComparer.Ordinal)
            {
                nameof(BillingInvoice.Status),
                nameof(BillingInvoice.AmountPaid),
                nameof(BillingInvoice.OutstandingBalance),
                nameof(BillingInvoice.PaidAtUtc),
                nameof(BillingInvoice.VoidedAtUtc),
                nameof(BillingInvoice.VoidReason),
                nameof(BillingInvoice.VoidedByUserId),
                nameof(BillingInvoice.UpdatedAtUtc),
                nameof(BillingInvoice.ConcurrencyStamp),
                nameof(BillingInvoice.FundedEntitlementId)
            };

            foreach (var entry in ChangeTracker.Entries<BillingReceipt>())
            {
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Issued receipts are immutable and cannot be modified or deleted.");
            }

            foreach (var entry in ChangeTracker.Entries<BillingCreditNote>())
            {
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Issued credit notes are immutable and cannot be modified or deleted.");
            }

            foreach (var entry in ChangeTracker.Entries<BillingInvoice>())
            {
                if (entry.State == EntityState.Deleted)
                {
                    var deletedOriginalStatus = entry.OriginalValues.GetValue<InvoiceStatus>(nameof(BillingInvoice.Status));
                    if (deletedOriginalStatus != InvoiceStatus.Draft)
                    {
                        throw new InvalidOperationException("Issued or voided invoices are immutable and cannot be deleted.");
                    }
                    continue;
                }

                if (entry.State != EntityState.Modified)
                    continue;

                var originalStatus = entry.OriginalValues.GetValue<InvoiceStatus>(nameof(BillingInvoice.Status));
                if (originalStatus == InvoiceStatus.Draft)
                    continue;

                foreach (var prop in entry.Properties)
                {
                    if (!prop.IsModified)
                        continue;

                    if (prop.Metadata.Name == nameof(BillingInvoice.FundedEntitlementId) && prop.OriginalValue is not null)
                    {
                        throw new InvalidOperationException(
                            "Issued invoice property 'FundedEntitlementId' is write-once and cannot be modified once bound.");
                    }

                    if (!allowedPostIssueInvoiceProperties.Contains(prop.Metadata.Name))
                    {
                        throw new InvalidOperationException(
                            $"Issued invoice property '{prop.Metadata.Name}' is immutable and cannot be modified.");
                    }
                }
            }

            foreach (var entry in ChangeTracker.Entries<BillingInvoiceLineItem>())
            {
                if (entry.State is not (EntityState.Modified or EntityState.Deleted))
                    continue;

                var invoiceId = entry.Entity.InvoiceId;
                var trackedInvoice = ChangeTracker.Entries<BillingInvoice>()
                    .FirstOrDefault(e => e.Entity.Id == invoiceId);

                var parentStatus = trackedInvoice is not null
                    ? trackedInvoice.OriginalValues.GetValue<InvoiceStatus>(nameof(BillingInvoice.Status))
                    : BillingInvoices.AsNoTracking()
                        .Where(i => i.Id == invoiceId)
                        .Select(i => i.Status)
                        .FirstOrDefault();

                if (parentStatus != InvoiceStatus.Draft)
                {
                    throw new InvalidOperationException("Line items on issued or voided invoices cannot be modified or deleted.");
                }
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Rename ASP.NET Core Identity tables to clean domain names
            modelBuilder.Entity<ApplicationUser>(b => b.ToTable("Users"));
            modelBuilder.Entity<ApplicationRole>(b => b.ToTable("Roles"));
            modelBuilder.Entity<IdentityUserRole<string>>(b => b.ToTable("UserRoles"));
            modelBuilder.Entity<IdentityUserClaim<string>>(b => b.ToTable("UserClaims"));
            modelBuilder.Entity<IdentityRoleClaim<string>>(b => b.ToTable("RoleClaims"));
            modelBuilder.Entity<IdentityUserLogin<string>>(b => b.ToTable("UserLogins"));
            modelBuilder.Entity<IdentityUserToken<string>>(b => b.ToTable("UserTokens"));

            modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        }
    }
}
