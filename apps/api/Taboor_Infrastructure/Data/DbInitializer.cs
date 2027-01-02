using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Domain.Entities.Support;

namespace Taboor_Infrastructure.DB;

/// <summary>
/// Seeds the database with initial data (roles and default accounts) when the application starts.
/// </summary>
public static class DbInitializer
{
    /// <summary>
    /// Applies pending migrations and seeds the database with default roles and accounts.
    /// </summary>
    /// <param name="db">The application database context.</param>
    /// <param name="roleManager">The role manager used to create seed roles.</param>
    /// <param name="userManager">The user manager used to create seed users.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task InitializeAsync(
        ApplicationDbContext db,
        RoleManager<ApplicationRole> roleManager,
        UserManager<ApplicationUser> userManager)
    {
        if (db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        {
            await db.Database.EnsureCreatedAsync();
            await EnsureSystemCacheVersionsForSqliteAsync(db);
        }
        else
        {
            await BillingMigrationPreflight.EnsureSafeToMigrateAsync(db);
            if (db.Database.GetPendingMigrations().Any())
            {
                await db.Database.MigrateAsync();
            }
        }

        var permissionsChanged = false;
        await using var tx = await db.Database.BeginTransactionAsync();
        permissionsChanged |= await SeedRolesAsync(roleManager);
        permissionsChanged |= await SeedUsersAsync(userManager);
        permissionsChanged |= await SeedSupportDataAsync(db, roleManager);

        if (permissionsChanged)
        {
            await db.SystemCacheVersions
              .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
              .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Version, x => x.Version + 1)
                .SetProperty(x => x.UpdatedAtUtc, _ => DateTime.UtcNow));
        }

        await tx.CommitAsync();

        // 5. Seed default Paymob Test/Live gateway registry idempotently (unverified capabilities disabled)
        await Taboor_Application.Features.Billing.Gateways.BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);
    }

    private static async Task EnsureSystemCacheVersionsForSqliteAsync(ApplicationDbContext db)
    {
        var existing = await db.SystemCacheVersions.AsNoTracking().Select(x => x.CacheKey).ToListAsync();
        var added = false;
        if (!existing.Contains(SystemCacheVersion.PlatformPermissionsKey, StringComparer.Ordinal))
        {
            db.SystemCacheVersions.Add(SystemCacheVersion.Create(SystemCacheVersion.PlatformPermissionsKey, 1));
            added = true;
        }
        if (!existing.Contains(SystemCacheVersion.BillingSettingsKey, StringComparer.Ordinal))
        {
            db.SystemCacheVersions.Add(SystemCacheVersion.Create(SystemCacheVersion.BillingSettingsKey, 1));
            added = true;
        }
        if (added)
        {
            await db.SaveChangesAsync();
        }
    }

    private static async Task<bool> SeedRolesAsync(RoleManager<ApplicationRole> roleManager)
    {
        var changed = false;
        var systemRoleDefinitions = new (string Name, string Description)[]
        {
    (SD.PlatformAdmin, "Full platform administration access."),
    (SD.Business, "Business tenant workspace access."),
    (SD.Customer, "Mobile end-user customer access.")
        };

        foreach (var def in systemRoleDefinitions)
        {
            var existing = await roleManager.FindByNameAsync(def.Name);
            if (existing == null)
            {
                var role = ApplicationRole.CreateSystem(def.Name, def.Description);
                if ((await roleManager.CreateAsync(role)).Succeeded)
                {
                    changed = true;
                }
                existing = role;
            }
            else if (!existing.IsSystemRole || !existing.IsActive || string.IsNullOrWhiteSpace(existing.Description))
            {
                existing.MarkAsSystemRole(def.Description);
                if ((await roleManager.UpdateAsync(existing)).Succeeded)
                {
                    changed = true;
                }
            }

            if (SD.IsPlatformAdminRoleName(existing.Name))
            {
                changed |= await EnsurePlatformAdminPermissionsAsync(roleManager, existing);
            }
        }

        // Protect any existing legacy admin alias roles without creating new ones
        foreach (var legacyName in new[] { SD.LegacyAdmin, SD.LegacyPlatformAdmin })
        {
            var legacyRole = await roleManager.FindByNameAsync(legacyName);
            if (legacyRole != null)
            {
                if (!legacyRole.IsSystemRole || !legacyRole.IsActive)
                {
                    legacyRole.MarkAsSystemRole("Legacy platform administrator role.");
                    if ((await roleManager.UpdateAsync(legacyRole)).Succeeded)
                    {
                        changed = true;
                    }
                }

                changed |= await EnsurePlatformAdminPermissionsAsync(roleManager, legacyRole);
            }
        }

        return changed;
    }

    private static async Task<bool> EnsurePlatformAdminPermissionsAsync(
        RoleManager<ApplicationRole> roleManager,
        ApplicationRole adminRole)
    {
        var changed = false;
        var existingClaims = await roleManager.GetClaimsAsync(adminRole);
        var existingPermissionValues = existingClaims
          .Where(c => c.Type == Permissions.ClaimType)
          .Select(c => c.Value)
          .ToHashSet(StringComparer.Ordinal);

        foreach (var permissionKey in PermissionRegistry.Default.AllKeys)
        {
            if (!existingPermissionValues.Contains(permissionKey))
            {
                if ((await roleManager.AddClaimAsync(adminRole, new Claim(Permissions.ClaimType, permissionKey))).Succeeded)
                {
                    changed = true;
                }
            }
        }

        return changed;
    }

    private static async Task<bool> SeedUsersAsync(UserManager<ApplicationUser> userManager)
    {
        var changed = false;
        var seedUsers = new (string Email, string Password, string FullName, string PhoneNumber, string Role)[]
        {
            ("admin@taboor.com", "Admin@123", "Taboor Admin", "01000000001", SD.PlatformAdmin),
            ("customer@taboor.com", "Customer@123", "Taboor Customer", "01000000002", SD.Business),
            ("user@taboor.com", "User@123", "Taboor User", "01000000003", SD.Customer)
        };

        foreach (var seed in seedUsers)
        {
            if (await userManager.FindByEmailAsync(seed.Email) != null)
            {
                continue;
            }

            var user = new ApplicationUser
            {
                UserName = seed.Email,
                Email = seed.Email,
                FullName = seed.FullName,
                PhoneNumber = seed.PhoneNumber,
                EmailConfirmed = true,
                PreferredLanguage = "ar",
                CreatedAt = DateTime.UtcNow
            };

            var result = await userManager.CreateAsync(user, seed.Password);
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(user, seed.Role);
                changed = true;
            }
        }

        return changed;
    }

    private static async Task<bool> SeedSupportDataAsync(
        ApplicationDbContext db,
        RoleManager<ApplicationRole> roleManager)
    {
        var permissionsChanged = false;
        // 1. Seed 3 customizable Support Roles (only if they don't already exist)
        var supportRoleSpecs = new (string Name, string Description, string[] Permissions)[]
        {
    (
      "Support Agent",
      "Handles assigned and unassigned support tickets, replies, and escalations.",
      [
        Permissions.Support.ViewAssigned,
        Permissions.Support.ViewUnassigned,
        Permissions.Support.ReplyPublic,
        Permissions.Support.CreateInternalNote,
        Permissions.Support.SelfAssign,
        Permissions.Support.Unassign,
        Permissions.Support.ChangeStatus,
        Permissions.Support.Escalate,
        Permissions.Support.RequestTempAccess,
        Permissions.Support.ManageRelatedTickets
      ]
    ),
    (
      "Support Supervisor",
      "Supervises support teams, assigns tickets, prioritizes, merges, and views support reports.",
      [
        Permissions.Support.ViewAssigned,
        Permissions.Support.ViewAll,
        Permissions.Support.ViewUnassigned,
        Permissions.Support.CreateOnBehalf,
        Permissions.Support.ReplyPublic,
        Permissions.Support.CreateInternalNote,
        Permissions.Support.Assign,
        Permissions.Support.SelfAssign,
        Permissions.Support.Unassign,
        Permissions.Support.ChangeStatus,
        Permissions.Support.ChangePriority,
        Permissions.Support.ChangeCategory,
        Permissions.Support.Escalate,
        Permissions.Support.ViewReports,
        Permissions.Support.Export,
        Permissions.Support.RequestTempAccess,
        Permissions.Support.MergeTickets,
        Permissions.Support.ManageRelatedTickets,
        Permissions.Support.ManageCannedResponses
      ]
    ),
    (
      "Support Manager",
      "Full management of support tickets, categories, teams, agents, SLA settings, and redaction.",
      PermissionRegistry.Default.All
        .Where(p => p.Group == Permissions.Support.Group)
        .Select(p => p.Key)
        .ToArray()
    )
        };

        foreach (var (name, desc, permKeys) in supportRoleSpecs)
        {
            if (await roleManager.RoleExistsAsync(name))
            {
                continue;
            }

            var role = ApplicationRole.CreateCustom(name, desc);
            var createRes = await roleManager.CreateAsync(role);
            if (createRes.Succeeded)
            {
                permissionsChanged = true;
                foreach (var pk in permKeys)
                {
                    await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, pk));
                }
            }
        }

        // 2. Default Support Settings singleton
        if (!await db.SupportSettings.AnyAsync())
        {
            db.SupportSettings.Add(SupportSettings.CreateDefault());
        }

        // 3. Seed 10 Support Categories idempotently
        var existingCatCodes = (await db.SupportCategories.AsNoTracking().Select(c => c.Code).ToListAsync())
          .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seedCategories = new (string Code, string En, string Ar, int Order, bool Mobile, bool Business, bool Platform)[]
        {
    ("account_auth", "Account & Authentication", "الحساب والمصادقة", 1, true, true, true),
    ("technical", "Technical Issues", "مشاكل تقنية", 2, true, true, true),
    ("billing", "Billing & Payments", "الفواتير والمدفوعات", 3, false, true, true),
    ("subscriptions", "Subscriptions & Plans", "الاشتراكات والباقات", 4, false, true, true),
    ("queue_appointments", "Queue & Appointments", "الطوابير والمواعيد", 5, true, true, true),
    ("business_management", "Business Management", "إدارة النشاط التجاري", 6, false, true, true),
    ("feature_requests", "Feature Requests", "طلبات الميزات", 7, true, true, true),
    ("complaints", "Complaints", "الشكاوى", 8, true, true, true),
    ("general", "General Inquiry", "استفسار عام", 9, true, true, true),
    ("other", "Other", "أخرى", 10, true, true, true)
        };

        foreach (var (code, en, ar, order, mob, biz, plat) in seedCategories)
        {
            if (!existingCatCodes.Contains(code))
            {
                db.SupportCategories.Add(SupportCategory.Create(code, en, ar, null, null, order, mob, biz, plat));
            }
        }

        // 4. Seed 5 Support Teams idempotently
        var existingTeamCodes = (await db.SupportTeams.AsNoTracking().Select(t => t.Code).ToListAsync())
          .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seedTeams = new (string Code, string En, string Ar)[]
        {
    ("general", "General Support", "الدعم العام"),
    ("technical", "Technical Support", "الدعم التقني"),
    ("billing", "Billing Support", "دعم الفواتير"),
    ("business", "Business Support", "دعم الشركات"),
    ("management", "Management", "الإدارة")
        };

        foreach (var (code, en, ar) in seedTeams)
        {
            if (!existingTeamCodes.Contains(code))
            {
                db.SupportTeams.Add(SupportTeam.Create(code, en, ar, null, null));
            }
        }

        await db.SaveChangesAsync();
        return permissionsChanged;
    }
}
