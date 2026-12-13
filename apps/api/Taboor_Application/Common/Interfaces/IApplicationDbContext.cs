using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Taboor_Domain.Entities;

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

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IDbContextTransaction> BeginTransactionAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}
