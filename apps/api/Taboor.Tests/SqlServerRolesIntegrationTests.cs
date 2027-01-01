using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public sealed class SqlServerLocalDbFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databaseName = $"Taboor_Test_{Guid.NewGuid():N}";
    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    public async Task InitializeAsync()
    {
        // Trigger host build + Program.cs DbInitializer migration & seeding on isolated LocalDB
        using var _ = CreateClient();
        await Task.CompletedTask;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                ["JWT:Key"] = "IntegrationTestSuperSecretJwtKey_1234567890_Taboor!",
                ["JWT:Issuer"] = "https://taboor.test",
                ["JWT:Audience"] = "https://taboor.test",
                ["JWT:AccessTokenExpiryMinutes"] = "15",
                ["Dashboard:Origin"] = "https://localhost:3000"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();

            services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseSqlServer(ConnectionString);
            });
        });
    }

    public async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Taboor_Domain.Entities.ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<Taboor_Application.ServiceInterfaces.ITokenService>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"Test user '{email}' not found.");
        var jwt = await tokenService.GenerateAccessToken(user);

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    public Task<HttpClient> CreateAdminClientAsync() => CreateClientForEmailAsync("admin@taboor.com");

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        SqlConnection.ClearAllPools();
        try
        {
            await using var conn = new SqlConnection("Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True");
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                IF DB_ID(N'{_databaseName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{_databaseName}];
                END
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Best-effort cleanup of ephemeral LocalDB test database
        }
    }
}

[Collection("SqlServerLocalDb")]
public class SqlServerRolesIntegrationTests : IClassFixture<SqlServerLocalDbFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory;

    public SqlServerRolesIntegrationTests(SqlServerLocalDbFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SqlServerLocalDb_AtomicPermissionReplacement_AndRollbackOnFailure()
    {
        using var client = await _factory.CreateAdminClientAsync();

        var createResp = await client.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "SqlAtomicRole",
            permissions = new[] { Permissions.Roles.View, Permissions.Plans.View }
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        // Atomic replacement with new set
        var replaceResp = await client.PutAsJsonAsync($"/api/platform/roles/{roleId}/permissions", new
        {
            permissions = new[] { Permissions.Tenants.View }
        });
        Assert.Equal(HttpStatusCode.OK, replaceResp.StatusCode);

        // Failed update (invalid permission key) must leave existing permission intact
        var failedResp = await client.PutAsJsonAsync($"/api/platform/roles/{roleId}/permissions", new
        {
            permissions = new[] { Permissions.Roles.Create, "Platform.DoesNotExist" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, failedResp.StatusCode);

        var afterFail = await client.GetFromJsonAsync<ApiResponse<RoleDetailDto>>($"/api/platform/roles/{roleId}", JsonOptions);
        Assert.Single(afterFail!.Data!.Permissions);
        Assert.Equal(Permissions.Tenants.View, afterFail.Data.Permissions[0]);

        // Verify explicit SQL Server transaction rollback leaves DB unchanged
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        db.RoleClaims.Add(new Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>
        {
            RoleId = roleId,
            ClaimType = Permissions.ClaimType,
            ClaimValue = Permissions.Roles.Delete
        });
        await db.SaveChangesAsync();
        await tx.RollbackAsync();

        db.ChangeTracker.Clear();
        var persistedClaims = await db.RoleClaims
            .Where(rc => rc.RoleId == roleId && rc.ClaimType == Permissions.ClaimType)
            .Select(rc => rc.ClaimValue)
            .ToListAsync();
        Assert.Equal(new[] { Permissions.Tenants.View }, persistedClaims);
    }

    [Fact]
    public async Task SqlServerLocalDb_ConcurrentDuplicateCreationAndSensitiveOperations_RemainConsistent()
    {
        using var client1 = await _factory.CreateAdminClientAsync();
        using var client2 = await _factory.CreateAdminClientAsync();

        // Concurrent duplicate role creation with different casing -> at most 1 succeeds (201), other rejected (409)
        var t1 = client1.PostAsJsonAsync("/api/platform/roles", new { name = "ConcurrentRole" });
        var t2 = client2.PostAsJsonAsync("/api/platform/roles", new { name = "concurrentrole" });
        var results = await Task.WhenAll(t1, t2);

        var statusCodes = results.Select(r => r.StatusCode).ToList();
        Assert.Equal(1, statusCodes.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(1, statusCodes.Count(s => s == HttpStatusCode.Conflict || s == HttpStatusCode.BadRequest));

        // Concurrent deactivation on same role -> 1 succeeds (200), other gets 409 Conflict
        var created = results.First(r => r.StatusCode == HttpStatusCode.Created);
        var roleId = (await created.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        var d1 = client1.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null);
        var d2 = client2.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null);
        var deactResults = await Task.WhenAll(d1, d2);

        var deactCodes = deactResults.Select(r => r.StatusCode).ToList();
        Assert.Equal(1, deactCodes.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(1, deactCodes.Count(s => s == HttpStatusCode.Conflict || s == HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task SqlServerLocalDb_ConcurrentMutualLastAdminRemoval_AllowsOnlyOneAndBlocksSecond()
    {
        using var isolatedFactory = new SqlServerLocalDbFactory();
        await isolatedFactory.InitializeAsync();
        using var setupClient = await isolatedFactory.CreateAdminClientAsync();

        var roleAResp = await setupClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "AdminPeerA",
            permissions = new[] { Permissions.Roles.View, Permissions.Roles.ManagePermissions }
        });
        var roleAId = (await roleAResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        var roleBResp = await setupClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "AdminPeerB",
            permissions = new[] { Permissions.Roles.View, Permissions.Roles.ManagePermissions }
        });
        var roleBId = (await roleBResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        using (var scope = isolatedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Taboor_Domain.Entities.ApplicationUser>>();

            var peerA = new Taboor_Domain.Entities.ApplicationUser
            {
                UserName = "peera@taboor.test",
                Email = "peera@taboor.test",
                FullName = "Peer A",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var peerB = new Taboor_Domain.Entities.ApplicationUser
            {
                UserName = "peerb@taboor.test",
                Email = "peerb@taboor.test",
                FullName = "Peer B",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            await userManager.CreateAsync(peerA, "Pass@123");
            await userManager.CreateAsync(peerB, "Pass@123");
            await userManager.AddToRoleAsync(peerA, "AdminPeerA");
            await userManager.AddToRoleAsync(peerB, "AdminPeerB");

            // Remove PlatformAdmin user-role links in this isolated LocalDB so PeerA and PeerB are the only admins
            var adminRoleIds = await db.Roles
                .Where(r => r.Name == "PlatformAdmin" || r.Name == "Admin")
                .Select(r => r.Id)
                .ToListAsync();
            var links = await db.UserRoles.Where(ur => adminRoleIds.Contains(ur.RoleId)).ToListAsync();
            db.UserRoles.RemoveRange(links);
            await db.SaveChangesAsync();
        }

        using var clientA = await isolatedFactory.CreateClientForEmailAsync("peera@taboor.test");
        using var clientB = await isolatedFactory.CreateClientForEmailAsync("peerb@taboor.test");

        // Admin A tries to strip ManagePermissions from Admin B while Admin B simultaneously strips it from Admin A
        var taskA = clientA.PutAsJsonAsync($"/api/platform/roles/{roleBId}/permissions", new
        {
            permissions = new[] { Permissions.Roles.View }
        });
        var taskB = clientB.PutAsJsonAsync($"/api/platform/roles/{roleAId}/permissions", new
        {
            permissions = new[] { Permissions.Roles.View }
        });

        var responses = await Task.WhenAll(taskA, taskB);
        var codes = responses.Select(r => r.StatusCode).ToList();

        Assert.Equal(1, codes.Count(c => c == HttpStatusCode.OK));
        Assert.Equal(1, codes.Count(c => c == HttpStatusCode.Conflict));
    }
}
