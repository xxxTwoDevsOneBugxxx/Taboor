using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.DB
{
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
      }
      else if (db.Database.GetPendingMigrations().Any())
      {
        await db.Database.MigrateAsync();
      }

      await SeedRolesAsync(roleManager);
      await SeedUsersAsync(userManager);
    }

    private static async Task SeedRolesAsync(RoleManager<ApplicationRole> roleManager)
    {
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
          await roleManager.CreateAsync(role);
          existing = role;
        }
        else if (!existing.IsSystemRole || !existing.IsActive || string.IsNullOrWhiteSpace(existing.Description))
        {
          existing.MarkAsSystemRole(def.Description);
          await roleManager.UpdateAsync(existing);
        }

        if (SD.IsPlatformAdminRoleName(existing.Name))
        {
          await EnsurePlatformAdminPermissionsAsync(roleManager, existing);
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
            await roleManager.UpdateAsync(legacyRole);
          }

          await EnsurePlatformAdminPermissionsAsync(roleManager, legacyRole);
        }
      }
    }

    private static async Task EnsurePlatformAdminPermissionsAsync(
        RoleManager<ApplicationRole> roleManager,
        ApplicationRole adminRole)
    {
      var existingClaims = await roleManager.GetClaimsAsync(adminRole);
      var existingPermissionValues = existingClaims
        .Where(c => c.Type == Permissions.ClaimType)
        .Select(c => c.Value)
        .ToHashSet(StringComparer.Ordinal);

      foreach (var permissionKey in PermissionRegistry.Default.AllKeys)
      {
        if (!existingPermissionValues.Contains(permissionKey))
        {
          await roleManager.AddClaimAsync(adminRole, new Claim(Permissions.ClaimType, permissionKey));
        }
      }
    }

    private static async Task SeedUsersAsync(UserManager<ApplicationUser> userManager)
    {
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
        }
      }
    }
  }
}