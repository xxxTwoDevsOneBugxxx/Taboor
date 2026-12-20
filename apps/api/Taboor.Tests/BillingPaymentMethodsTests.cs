using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.PaymentMethods.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class BillingPaymentMethodsUnitTests
{
    [Fact]
    public void TenantPaymentMethod_EnforcesMaskedMetadataAndInvariants()
    {
        Assert.Throws<ArgumentException>(() =>
            TenantPaymentMethod.Create(Guid.NewGuid(), BillingEnvironment.Test, "paymob", "tok_1", "Visa", "123", 12, 2028));
        Assert.Throws<InvalidOperationException>(() =>
            TenantPaymentMethod.Create(Guid.NewGuid(), BillingEnvironment.Test, "paymob", "tok_1", "Visa", "4242", 12, 2028, isDefault: true, isBackup: true));
        Assert.Throws<InvalidOperationException>(() =>
            TenantPaymentMethod.Create(Guid.NewGuid(), BillingEnvironment.Test, "paymob", "tok_1", "Visa", "4242", 12, 2028, isBackup: false, backupAuthorized: true));

        var method = TenantPaymentMethod.Create(
            Guid.NewGuid(), BillingEnvironment.Test, "Paymob", "tok_secret_ref", "MasterCard", "2346", 12, 2028, isDefault: true);

        Assert.Equal("paymob", method.ProviderKey);
        Assert.True(method.IsDefault);
        Assert.False(method.IsExpired(new DateTime(2028, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        Assert.True(method.IsExpired(new DateTime(2029, 1, 1, 0, 0, 0, DateTimeKind.Utc)));

        method.Remove();
        Assert.False(method.IsActive);
        Assert.False(method.IsDefault);
    }
}

[Collection("SqlServerLocalDb")]
public class BillingPaymentMethodsIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"PayMethRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Payment methods test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Payment Methods Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    [Fact]
    public async Task PaymentMethods_CapabilityGate_DefaultSwitching_Backup_AndSoftRemove_WorkCorrectly()
    {
        Guid tenantId;
        Guid m1Id;
        Guid m2Id;
        const string secretToken = "tok_internal_never_expose_in_dto";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"PMClinic {suffix}", $"pmm-{suffix}", $"pmm-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;

            var m1 = TenantPaymentMethod.Create(tenantId, BillingEnvironment.Test, "paymob", secretToken, "Visa", "4242", 10, 2029, isDefault: true);
            var m2 = TenantPaymentMethod.Create(tenantId, BillingEnvironment.Test, "paymob", "tok_second_ref", "MasterCard", "5555", 11, 2029);
            db.TenantPaymentMethods.AddRange(m1, m2);
            await db.SaveChangesAsync();
            m1Id = m1.Id;
            m2Id = m2.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "pm-admin@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Collect);

        // 1. Registering via API fails while Paymob tokenization is unconfirmed (SupportsTokenization == false)
        var blockedReg = await client.PostAsJsonAsync(
            $"/api/platform/billing/tenants/{tenantId}/payment-methods",
            new
            {
                ProviderKey = "paymob",
                ProviderTokenReference = "tok_new",
                CardBrand = "Visa",
                Last4 = "1111",
                ExpMonth = 12,
                ExpYear = 2029
            });
        Assert.Equal(HttpStatusCode.Conflict, blockedReg.StatusCode);

        // 2. List never exposes ProviderTokenReference
        var listResp = await client.GetAsync($"/api/platform/billing/tenants/{tenantId}/payment-methods");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var listJson = await listResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secretToken, listJson);
        Assert.Contains("4242", listJson);

        // 3. Switch default atomically to m2
        var defResp = await client.PatchAsync($"/api/platform/billing/tenants/{tenantId}/payment-methods/{m2Id}/default", null);
        Assert.Equal(HttpStatusCode.OK, defResp.StatusCode);

        // 4. Configure m1 as authorized backup
        var backupResp = await client.PatchAsJsonAsync(
            $"/api/platform/billing/tenants/{tenantId}/payment-methods/{m1Id}/backup",
            new { IsBackup = true, BackupAuthorized = true });
        Assert.Equal(HttpStatusCode.OK, backupResp.StatusCode);

        // 5. Soft remove m1
        var delResp = await client.DeleteAsync($"/api/platform/billing/tenants/{tenantId}/payment-methods/{m1Id}");
        Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var m1Db = await verifyDb.TenantPaymentMethods.AsNoTracking().FirstAsync(m => m.Id == m1Id);
        var m2Db = await verifyDb.TenantPaymentMethods.AsNoTracking().FirstAsync(m => m.Id == m2Id);
        Assert.False(m1Db.IsActive);
        Assert.False(m1Db.IsBackup);
        Assert.True(m2Db.IsDefault);
    }
}
