using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Settings;
using Taboor_Domain.Entities.Support;

namespace Taboor_Infrastructure.DB
{
    /// <summary>
    /// The Entity Framework Core database context for the Taboor application.
    /// Implements IApplicationDbContext to expose database sets to use case handlers.
    /// </summary>
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>, IApplicationDbContext
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ApplicationDbContext"/> class.
        /// </summary>
        /// <param name="options">The database context options.</param>
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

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

        public Task<IDbContextTransaction> BeginTransactionAsync(
            IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
            CancellationToken cancellationToken = default)
            => Database.BeginTransactionAsync(isolationLevel, cancellationToken);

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
