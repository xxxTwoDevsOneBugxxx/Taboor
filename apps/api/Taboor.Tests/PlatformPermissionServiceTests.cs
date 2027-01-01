using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_API.Authorization;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;

namespace Taboor.Tests;

public class PlatformPermissionServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<ApplicationDbContext> _dbOptions;

    public PlatformPermissionServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;
    }

    public async Task InitializeAsync()
    {
        await using var db = new ApplicationDbContext(_dbOptions);
        await db.Database.EnsureCreatedAsync();
        db.SystemCacheVersions.Add(Taboor_Domain.Entities.Billing.SystemCacheVersion.Create(
            Taboor_Domain.Entities.Billing.SystemCacheVersion.PlatformPermissionsKey, 1));
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task GetEffectivePermissions_ExcludesBlockedLockedOutAndInactiveRoles_AndAggregatesActiveRoles()
    {
        await using var db = new ApplicationDbContext(_dbOptions);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new PlatformPermissionService(db, cache);

        var activeRole1 = ApplicationRole.CreateCustom("Role1");
        activeRole1.NormalizedName = "ROLE1";
        var activeRole2 = ApplicationRole.CreateCustom("Role2");
        activeRole2.NormalizedName = "ROLE2";
        var inactiveRole = ApplicationRole.CreateCustom("InactiveRole");
        inactiveRole.NormalizedName = "INACTIVEROLE";
        inactiveRole.Deactivate();

        db.Roles.AddRange(activeRole1, activeRole2, inactiveRole);

        var activeUser = new ApplicationUser
        {
            Id = "user-active",
            UserName = "active@taboor.test",
            Email = "active@taboor.test",
            FullName = "Active User",
            CreatedAt = DateTime.UtcNow
        };
        var blockedUser = new ApplicationUser
        {
            Id = "user-blocked",
            UserName = "blocked@taboor.test",
            Email = "blocked@taboor.test",
            FullName = "Blocked User",
            IsBlocked = true,
            CreatedAt = DateTime.UtcNow
        };
        var lockedUser = new ApplicationUser
        {
            Id = "user-locked",
            UserName = "locked@taboor.test",
            Email = "locked@taboor.test",
            FullName = "Locked User",
            LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(30),
            CreatedAt = DateTime.UtcNow
        };

        db.Users.AddRange(activeUser, blockedUser, lockedUser);
        db.UserRoles.AddRange(
            new IdentityUserRole<string> { UserId = activeUser.Id, RoleId = activeRole1.Id },
            new IdentityUserRole<string> { UserId = activeUser.Id, RoleId = activeRole2.Id },
            new IdentityUserRole<string> { UserId = activeUser.Id, RoleId = inactiveRole.Id },
            new IdentityUserRole<string> { UserId = blockedUser.Id, RoleId = activeRole1.Id },
            new IdentityUserRole<string> { UserId = lockedUser.Id, RoleId = activeRole1.Id }
        );
        db.RoleClaims.AddRange(
            new IdentityRoleClaim<string> { RoleId = activeRole1.Id, ClaimType = Permissions.ClaimType, ClaimValue = Permissions.Roles.View },
            new IdentityRoleClaim<string> { RoleId = activeRole2.Id, ClaimType = Permissions.ClaimType, ClaimValue = Permissions.Plans.View },
            new IdentityRoleClaim<string> { RoleId = activeRole2.Id, ClaimType = Permissions.ClaimType, ClaimValue = "Tenant.Ignored.Perm" },
            new IdentityRoleClaim<string> { RoleId = inactiveRole.Id, ClaimType = Permissions.ClaimType, ClaimValue = Permissions.Roles.Delete }
        );
        await db.SaveChangesAsync();

        var effective = await service.GetEffectivePermissionsAsync(activeUser.Id);
        Assert.Equal(2, effective.Count);
        Assert.Contains(Permissions.Roles.View, effective);
        Assert.Contains(Permissions.Plans.View, effective);
        Assert.DoesNotContain(Permissions.Roles.Delete, effective);
        Assert.DoesNotContain("Tenant.Ignored.Perm", effective);

        Assert.Empty(await service.GetEffectivePermissionsAsync(blockedUser.Id));
        Assert.Empty(await service.GetEffectivePermissionsAsync(lockedUser.Id));
        Assert.Empty(await service.GetEffectivePermissionsAsync(""));
        Assert.False(await service.HasPermissionAsync("", Permissions.Roles.View));
        Assert.False(await service.HasPermissionAsync(activeUser.Id, ""));
        Assert.False(await service.IsPlatformAdminAsync(""));
        Assert.False(await service.IsPlatformAdminAsync(activeUser.Id));
    }

    [Fact]
    public async Task CacheInvalidation_ImmediatelyReflectsUpdatedRolePermissions()
    {
        await using var db = new ApplicationDbContext(_dbOptions);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new PlatformPermissionService(db, cache);

        var role = ApplicationRole.CreateCustom("CachedRole");
        role.NormalizedName = "CACHEDROLE";
        var user = new ApplicationUser
        {
            Id = "user-cached",
            UserName = "cached@taboor.test",
            Email = "cached@taboor.test",
            FullName = "Cached User",
            CreatedAt = DateTime.UtcNow
        };
        db.Roles.Add(role);
        db.Users.Add(user);
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = role.Id });
        var claim = new IdentityRoleClaim<string>
        {
            RoleId = role.Id,
            ClaimType = Permissions.ClaimType,
            ClaimValue = Permissions.Tenants.View
        };
        db.RoleClaims.Add(claim);
        await db.SaveChangesAsync();

        // Populate cache
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Tenants.View));

        // Remove claim in DB without invalidating yet -> still cached
        db.RoleClaims.Remove(claim);
        await db.SaveChangesAsync();
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Tenants.View));

        // Invalidate -> immediately reflects DB removal
        await service.IncrementVersionAsync();
        service.InvalidateLocalCache();
        Assert.False(await service.HasPermissionAsync(user.Id, Permissions.Tenants.View));
    }

    [Fact]
    public async Task PlatformAdminRole_GrantsAllRegistryPermissions()
    {
        await using var db = new ApplicationDbContext(_dbOptions);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new PlatformPermissionService(db, cache);

        var adminRole = ApplicationRole.CreateSystem(SD.PlatformAdmin);
        adminRole.NormalizedName = SD.PlatformAdmin.ToUpperInvariant();
        var admin = new ApplicationUser
        {
            Id = "platform-admin",
            UserName = "pa@taboor.test",
            Email = "pa@taboor.test",
            FullName = "Platform Admin",
            CreatedAt = DateTime.UtcNow
        };
        db.Roles.Add(adminRole);
        db.Users.Add(admin);
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = admin.Id, RoleId = adminRole.Id });
        await db.SaveChangesAsync();

        Assert.True(await service.IsPlatformAdminAsync(admin.Id));
        var effective = await service.GetEffectivePermissionsAsync(admin.Id);
        Assert.Equal(PermissionRegistry.Default.AllKeys.Count, effective.Count);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_EvaluatesAuthenticationUserIdAndPermission()
    {
        await using var db = new ApplicationDbContext(_dbOptions);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new PlatformPermissionService(db, cache);

        var role = ApplicationRole.CreateCustom("HandlerRole");
        role.NormalizedName = "HANDLERROLE";
        var user = new ApplicationUser
        {
            Id = "handler-user",
            UserName = "handler@taboor.test",
            Email = "handler@taboor.test",
            FullName = "Handler User",
            CreatedAt = DateTime.UtcNow
        };
        db.Roles.Add(role);
        db.Users.Add(user);
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = role.Id });
        db.RoleClaims.Add(new IdentityRoleClaim<string>
        {
            RoleId = role.Id,
            ClaimType = Permissions.ClaimType,
            ClaimValue = Permissions.Roles.View
        });
        await db.SaveChangesAsync();

        var handler = new PermissionAuthorizationHandler(service);
        var requirement = new PermissionRequirement(Permissions.Roles.View);

        // Unauthenticated
        var anonContext = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(new ClaimsIdentity()), null);
        await handler.HandleAsync(anonContext);
        Assert.False(anonContext.HasSucceeded);

        // Missing NameIdentifier
        var noIdIdentity = new ClaimsIdentity([new Claim(ClaimTypes.Email, "a@b.com")], "Bearer");
        var noIdContext = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(noIdIdentity), null);
        await handler.HandleAsync(noIdContext);
        Assert.False(noIdContext.HasSucceeded);

        // Authorized user
        var validIdentity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "Bearer");
        var validContext = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(validIdentity), null);
        await handler.HandleAsync(validContext);
        Assert.True(validContext.HasSucceeded);
    }
}
