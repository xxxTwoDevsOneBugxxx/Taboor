using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings;
using Taboor_Application.Features.Billing.Settings.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Taboor_Infrastructure.Services.Billing;
using Xunit;

namespace Taboor.Tests;

public class BillingSettingsAndGatewaysUnitTests
{
    [Fact]
    public void BillingSettings_CreateDefault_PreservesExplicitSafeDefaults_AndUnapprovedMaxRetriesIsNull()
    {
        var settings = BillingSettings.CreateDefault();

        Assert.Equal(BillingSettings.DefaultSingletonKey, settings.SingletonKey);
        Assert.Equal(BillingEnvironment.Test, settings.ActiveEnvironment);
        Assert.Equal("EGP", settings.DefaultCurrency);
        Assert.Equal("EGP", settings.SupportedCurrenciesCsv);
        Assert.False(settings.TaxEnabled);
        Assert.Equal(0m, settings.TaxRatePercent);
        Assert.True(settings.IsTaxInclusive);
        Assert.Equal(7, settings.DefaultPaymentDueDays);
        Assert.Equal(3, settings.GracePeriodDays);
        Assert.Equal(24, settings.PaymentRetryIntervalHours);
        Assert.Null(settings.MaxPaymentRetryAttempts);
        Assert.False(settings.HasConfiguredRetryPolicy);
        Assert.Equal(30, settings.PriceChangeNoticeMinimumDays);
        Assert.Equal("7,1", settings.RenewalReminderDaysCsv);
        Assert.Equal("3,1", settings.TrialEndingReminderDaysCsv);
        Assert.Equal(24, settings.GracePeriodReminderHours);
        Assert.Equal(1, settings.Version);
        Assert.True(settings.IsManualMethodEnabled(ManualPaymentMethod.Cash));
        Assert.True(settings.IsManualMethodEnabled(ManualPaymentMethod.BankTransfer));
        Assert.True(settings.IsManualMethodEnabled(ManualPaymentMethod.InstaPay));
        Assert.True(settings.IsManualMethodEnabled(ManualPaymentMethod.MobileWallet));
        Assert.True(settings.IsManualMethodEnabled(ManualPaymentMethod.Other));
    }

    [Fact]
    public void UpdateBillingSettingsValidator_EnforcesCurrencyTaxPriceNoticeRetryAndMandatoryNotifications()
    {
        var validator = new UpdateBillingSettingsValidator();

        var valid = CreateValidUpdateCommand("stamp-1");
        Assert.True(validator.Validate(valid).IsValid);

        var nonEgp = valid with { DefaultCurrency = "USD", SupportedCurrencies = ["USD"] };
        Assert.False(validator.Validate(nonEgp).IsValid);

        var taxEnabledZeroRate = valid with { TaxEnabled = true, TaxRatePercent = 0m };
        Assert.False(validator.Validate(taxEnabledZeroRate).IsValid);

        var shortPriceNotice = valid with { PriceChangeNoticeMinimumDays = 29 };
        Assert.False(validator.Validate(shortPriceNotice).IsValid);

        var invalidEmail = valid with { SupportBillingEmail = "not-an-email" };
        Assert.False(validator.Validate(invalidEmail).IsValid);

        var negativeRetries = valid with { MaxPaymentRetryAttempts = -1 };
        Assert.False(validator.Validate(negativeRetries).IsValid);

        var excessiveRetries = valid with { MaxPaymentRetryAttempts = 21 };
        Assert.False(validator.Validate(excessiveRetries).IsValid);

        var silenceMandatoryNotification = valid with
        {
            NotificationEvents =
            [
                new UpdateBillingNotificationEventRequest(BillingNotificationEvents.InvoiceIssued, false, false, false)
            ]
        };
        Assert.False(validator.Validate(silenceMandatoryNotification).IsValid);

        var unknownNotification = valid with
        {
            NotificationEvents =
            [
                new UpdateBillingNotificationEventRequest("billing.nonexistent_event", true, true, false)
            ]
        };
        Assert.False(validator.Validate(unknownNotification).IsValid);
    }

    [Fact]
    public void UpdatePaymentGatewayCredentialsValidator_RejectsConflictingOrEmptyUpdates()
    {
        var validator = new UpdatePaymentGatewayCredentialsValidator();
        var gatewayId = Guid.NewGuid();

        var empty = new UpdatePaymentGatewayCredentialsCommand(
            gatewayId, null, false, null, false, null, false, "stamp");
        Assert.False(validator.Validate(empty).IsValid);

        var conflict = new UpdatePaymentGatewayCredentialsCommand(
            gatewayId, "pk_test_1234", true, null, false, null, false, "stamp");
        Assert.False(validator.Validate(conflict).IsValid);

        var valid = new UpdatePaymentGatewayCredentialsCommand(
            gatewayId, "api_key_1234", false, null, true, null, false, "stamp");
        Assert.True(validator.Validate(valid).IsValid);
    }

    [Fact]
    public void PaymentGatewayCredential_FormatMask_NeverExposesAnySecretCharacters()
    {
        Assert.Null(PaymentGatewayCredential.FormatMask(false));
        Assert.Equal("••••••••", PaymentGatewayCredential.FormatMask(true));
    }

    [Fact]
    public void DataProtectionBillingCredentialProtector_PersistsKeysAcrossProviderRestarts_AndIsolatesAppAndPurpose()
    {
        var tempKeyDir = Path.Combine(Path.GetTempPath(), $"Taboor_DP_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempKeyDir);

        try
        {
            const string syntheticSecret = "syn_secret_value_for_key_persistence_check";
            string encrypted;

            // Provider A encrypts and is disposed
            var servicesA = new ServiceCollection();
            servicesA.AddDataProtection()
                .SetApplicationName("Taboor")
                .PersistKeysToFileSystem(new DirectoryInfo(tempKeyDir));

            using (var providerA = servicesA.BuildServiceProvider())
            {
                var protectorA = new DataProtectionBillingCredentialProtector(
                    providerA.GetRequiredService<IDataProtectionProvider>());
                encrypted = protectorA.Protect(syntheticSecret);
                Assert.NotEqual(syntheticSecret, encrypted);
            }

            // Provider B initializes independently from the same directory + application identity
            var servicesB = new ServiceCollection();
            servicesB.AddDataProtection()
                .SetApplicationName("Taboor")
                .PersistKeysToFileSystem(new DirectoryInfo(tempKeyDir));

            using (var providerB = servicesB.BuildServiceProvider())
            {
                var protectorB = new DataProtectionBillingCredentialProtector(
                    providerB.GetRequiredService<IDataProtectionProvider>());
                var decrypted = protectorB.Unprotect(encrypted);
                Assert.Equal(syntheticSecret, decrypted);

                // Wrong purpose cannot decrypt
                var wrongPurpose = providerB.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("Taboor.Other.Purpose.v1");
                Assert.ThrowsAny<CryptographicException>(() => wrongPurpose.Unprotect(encrypted));
            }

            // Provider C with different application identity cannot decrypt
            var servicesC = new ServiceCollection();
            servicesC.AddDataProtection()
                .SetApplicationName("DifferentApp")
                .PersistKeysToFileSystem(new DirectoryInfo(tempKeyDir));

            using (var providerC = servicesC.BuildServiceProvider())
            {
                var protectorC = new DataProtectionBillingCredentialProtector(
                    providerC.GetRequiredService<IDataProtectionProvider>());
                Assert.ThrowsAny<CryptographicException>(() => protectorC.Unprotect(encrypted));
            }
        }
        finally
        {
            if (Directory.Exists(tempKeyDir))
            {
                Directory.Delete(tempKeyDir, recursive: true);
            }
        }
    }

    internal static UpdateBillingSettingsCommand CreateValidUpdateCommand(string concurrencyStamp) =>
        new(
            ActiveEnvironment: BillingEnvironment.Test,
            AllowManualBilling: true,
            AllowComplimentarySubscriptions: true,
            DefaultCurrency: "EGP",
            SupportedCurrencies: ["EGP"],
            TaxEnabled: false,
            TaxRatePercent: 0m,
            IsTaxInclusive: true,
            TaxLabelEn: null,
            TaxLabelAr: null,
            TaxRegistrationNumber: null,
            LegalBusinessNameEn: "Taboor Co.",
            LegalBusinessNameAr: "شركة طابور",
            BillingAddressEn: "Cairo, Egypt",
            BillingAddressAr: "القاهرة، مصر",
            CommercialRegistrationNumber: null,
            SupportBillingEmail: "billing@taboor.test",
            SupportBillingPhone: "+201000000000",
            InvoiceNumberPrefix: "INV",
            ReceiptNumberPrefix: "RCP",
            CreditNoteNumberPrefix: "CN",
            RefundNumberPrefix: "RFN",
            IncludeYearInDocumentNumber: true,
            DocumentSequencePadding: 6,
            DefaultPaymentDueDays: null,
            AllowPartialPayments: true,
            GracePeriodDays: 3,
            PaymentRetryIntervalHours: 24,
            MaxPaymentRetryAttempts: null,
            EnableCashPayments: true,
            EnableBankTransferPayments: true,
            EnableInstaPayPayments: true,
            EnableMobileWalletPayments: false,
            EnableOtherManualPayments: true,
            BankTransferInstructionsEn: "Transfer to IBAN",
            BankTransferInstructionsAr: "التحويل إلى الحساب البنكي",
            InstaPayInstructionsEn: null,
            InstaPayInstructionsAr: null,
            MobileWalletInstructionsEn: null,
            MobileWalletInstructionsAr: null,
            RenewalReminderDays: [7, 1],
            TrialEndingReminderDays: [3, 1],
            GracePeriodReminderHours: 24,
            PriceChangeNoticeMinimumDays: 30,
            ConcurrencyStamp: concurrencyStamp);
}

[Collection("SqlServerLocalDb")]
public class BillingSettingsAndGatewaysIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<(HttpClient Client, string RoleId)> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        string roleId;
        using (var scope = _factory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var roleName = $"BillingRole_{Guid.NewGuid():N}"[..24];
            var role = ApplicationRole.CreateCustom(roleName, "Billing test role");
            await roleManager.CreateAsync(role);
            roleId = role.Id;

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Billing Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        var client = await _factory.CreateClientForEmailAsync(email);
        return (client, roleId);
    }

    [Fact]
    public async Task BillingEndpoints_EnforceAuthentication_LeastPrivilege_AndImmediateRevocation()
    {
        var anonClient = _factory.CreateClient();
        var anonResp = await anonClient.GetAsync("/api/platform/billing/settings");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        var (noBillingClient, _) = await CreateClientWithPermissionsAsync(
            $"nobill-{Guid.NewGuid():N}@taboor.local",
            Permissions.Plans.View);
        Assert.Equal(HttpStatusCode.Forbidden, (await noBillingClient.GetAsync("/api/platform/billing/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noBillingClient.GetAsync("/api/platform/billing/gateways")).StatusCode);

        var (viewerClient, _) = await CreateClientWithPermissionsAsync(
            $"bill-view-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View);

        var getSettings = await viewerClient.GetAsync("/api/platform/billing/settings");
        Assert.Equal(HttpStatusCode.OK, getSettings.StatusCode);

        var getGateways = await viewerClient.GetAsync("/api/platform/billing/gateways");
        Assert.Equal(HttpStatusCode.OK, getGateways.StatusCode);

        var settingsEnvelope = await getSettings.Content.ReadFromJsonAsync<ApiResponse<BillingSettingsDto>>(JsonOptions);
        Assert.NotNull(settingsEnvelope?.Data);

        var forbiddenUpdate = await viewerClient.PutAsJsonAsync(
            "/api/platform/billing/settings",
            BillingSettingsAndGatewaysUnitTests.CreateValidUpdateCommand(settingsEnvelope!.Data!.ConcurrencyStamp),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenUpdate.StatusCode);

        var (settingsManager, settingsRoleId) = await CreateClientWithPermissionsAsync(
            $"bill-settings-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View,
            Permissions.Billing.ManageSettings);

        var gatewaysEnvelope = await getGateways.Content.ReadFromJsonAsync<ApiResponse<List<PaymentGatewayDto>>>(JsonOptions);
        var testGateway = gatewaysEnvelope!.Data!.First(g => g.Environment == BillingEnvironment.Test);

        var forbiddenGatewayToggle = await settingsManager.PatchAsJsonAsync(
            $"/api/platform/billing/gateways/{testGateway.Id}/toggle",
            new { isEnabled = true, concurrencyStamp = testGateway.ConcurrencyStamp },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenGatewayToggle.StatusCode);

        // Live activation requires BOTH ManageSettings and ManageGateways
        var forbiddenActivateLive = await settingsManager.PostAsJsonAsync(
            "/api/platform/billing/settings/activate-live",
            new { confirmationReason = "Testing dual permission check", concurrencyStamp = settingsEnvelope.Data.ConcurrencyStamp },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenActivateLive.StatusCode);

        // Permission revocation takes effect immediately after cache invalidation
        using (var scope = _factory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var permService = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var role = await roleManager.FindByIdAsync(settingsRoleId);
            await roleManager.RemoveClaimAsync(role!, new Claim(Permissions.ClaimType, Permissions.Billing.ManageSettings));
            await permService.IncrementVersionAsync();
            permService.InvalidateLocalCache();
        }

        var revokedResp = await settingsManager.PutAsJsonAsync(
            "/api/platform/billing/settings",
            BillingSettingsAndGatewaysUnitTests.CreateValidUpdateCommand(settingsEnvelope.Data.ConcurrencyStamp),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, revokedResp.StatusCode);
    }

    [Fact]
    public async Task BillingSettings_BlocksAccidentalAndUnverifiedLiveActivation_AndUpdatesNotificationsSafely()
    {
        var (fullBillingAdmin, _) = await CreateClientWithPermissionsAsync(
            $"bill-full-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View,
            Permissions.Billing.ManageSettings,
            Permissions.Billing.ManageGateways);

        var initialResp = await fullBillingAdmin.GetAsync("/api/platform/billing/settings");
        Assert.Equal(HttpStatusCode.OK, initialResp.StatusCode);
        var initial = (await initialResp.Content.ReadFromJsonAsync<ApiResponse<BillingSettingsDto>>(JsonOptions))!.Data!;

        Assert.Equal(BillingEnvironment.Test, initial.ActiveEnvironment);
        Assert.Null(initial.MaxPaymentRetryAttempts);
        Assert.Equal(7, initial.DefaultPaymentDueDays);
        Assert.Equal(BillingNotificationEvents.All.Count, initial.NotificationEvents.Count);

        // 1. Generic PUT cannot switch ActiveEnvironment to Live
        var accidentalLive = BillingSettingsAndGatewaysUnitTests.CreateValidUpdateCommand(initial.ConcurrencyStamp) with
        {
            ActiveEnvironment = BillingEnvironment.Live
        };
        var accidentalLiveResp = await fullBillingAdmin.PutAsJsonAsync("/api/platform/billing/settings", accidentalLive, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, accidentalLiveResp.StatusCode);

        // 2. Controlled activate-live is blocked without verified Live gateway & Step 06 readiness
        var blockedLiveResp = await fullBillingAdmin.PostAsJsonAsync(
            "/api/platform/billing/settings/activate-live",
            new { confirmationReason = "Attempting premature live activation", concurrencyStamp = initial.ConcurrencyStamp },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blockedLiveResp.StatusCode);

        // 2b. Unapproved operational tax activation (TaxEnabled = true) must return 409 Conflict (PD-04)
        var taxActivationAttempt = BillingSettingsAndGatewaysUnitTests.CreateValidUpdateCommand(initial.ConcurrencyStamp) with
        {
            TaxEnabled = true,
            TaxRatePercent = 14m
        };
        var taxActivationResp = await fullBillingAdmin.PutAsJsonAsync("/api/platform/billing/settings", taxActivationAttempt, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, taxActivationResp.StatusCode);

        // 3. Normal settings + optional notification event update succeeds
        var updateCmd = BillingSettingsAndGatewaysUnitTests.CreateValidUpdateCommand(initial.ConcurrencyStamp) with
        {
            GracePeriodDays = 5,
            SupportBillingEmail = "updated-billing@taboor.test",
            NotificationEvents =
            [
                new UpdateBillingNotificationEventRequest(BillingNotificationEvents.RenewalReminder, true, true, false)
            ]
        };

        var updateResp = await fullBillingAdmin.PutAsJsonAsync("/api/platform/billing/settings", updateCmd, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = (await updateResp.Content.ReadFromJsonAsync<ApiResponse<BillingSettingsDto>>(JsonOptions))!.Data!;

        Assert.Equal(BillingEnvironment.Test, updated.ActiveEnvironment);
        Assert.Equal(initial.Version + 1, updated.Version);
        Assert.NotEqual(initial.ConcurrencyStamp, updated.ConcurrencyStamp);
        Assert.False(updated.TaxEnabled);
        Assert.Equal(5, updated.GracePeriodDays);
        var renewalEvent = updated.NotificationEvents.Single(e => e.EventKey == BillingNotificationEvents.RenewalReminder);
        Assert.True(renewalEvent.WebInAppEnabled);
        Assert.True(renewalEvent.EmailEnabled);
        Assert.False(renewalEvent.MobilePushEnabled);

        // Stale concurrency stamp must return 409 Conflict
        var staleResp = await fullBillingAdmin.PutAsJsonAsync("/api/platform/billing/settings", updateCmd, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);

        // Cache invalidated + authoritative read matches
        using var scope = _factory.Services.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var authSnapshot = await settingsService.GetAuthoritativeAsync();
        Assert.Equal(updated.Version, authSnapshot.Version);
        Assert.Equal(5, authSnapshot.GracePeriodDays);

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(a => a.EventKey == HistoryEventKeys.BillingSettingsUpdated);
        Assert.NotNull(audit);
        Assert.Equal(HistoryModuleKeys.Billing, audit!.ModuleKey);
    }

    [Fact]
    public async Task PaymentGateways_TestLiveIsolation_Masking_ValidationNoEcho_AndConcurrentDefaultSwitch_Work()
    {
        var (gatewayAdmin, _) = await CreateClientWithPermissionsAsync(
            $"bill-gw-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View,
            Permissions.Billing.ManageGateways);

        Guid altTestGatewayId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var alt = PaymentGateway.Create(
                key: $"altgw-{Guid.NewGuid():N}"[..16],
                displayNameEn: "Alt Gateway (Test)",
                displayNameAr: "بوابة بديلة (اختبار)",
                environment: BillingEnvironment.Test,
                isEnabled: false,
                isDefault: false,
                supportsCheckout: true);
            db.PaymentGateways.Add(alt);
            await db.SaveChangesAsync();
            altTestGatewayId = alt.Id;
        }

        var listResp = await gatewayAdmin.GetAsync("/api/platform/billing/gateways");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var gateways = (await listResp.Content.ReadFromJsonAsync<ApiResponse<List<PaymentGatewayDto>>>(JsonOptions))!.Data!;

        var paymobTest = gateways.First(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        var paymobLive = gateways.First(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Live);
        var altTest = gateways.First(g => g.Id == altTestGatewayId);

        // Enable both Test gateways
        paymobTest = (await (await gatewayAdmin.PatchAsJsonAsync(
            $"/api/platform/billing/gateways/{paymobTest.Id}/toggle",
            new { isEnabled = true, concurrencyStamp = paymobTest.ConcurrencyStamp },
            JsonOptions)).Content.ReadFromJsonAsync<ApiResponse<PaymentGatewayDto>>(JsonOptions))!.Data!;

        altTest = (await (await gatewayAdmin.PatchAsJsonAsync(
            $"/api/platform/billing/gateways/{altTest.Id}/toggle",
            new { isEnabled = true, concurrencyStamp = altTest.ConcurrencyStamp },
            JsonOptions)).Content.ReadFromJsonAsync<ApiResponse<PaymentGatewayDto>>(JsonOptions))!.Data!;

        // Concurrent default switching across two independent requests must preserve single-default invariant without 500
        var taskA = gatewayAdmin.PatchAsJsonAsync(
            $"/api/platform/billing/gateways/{paymobTest.Id}/default",
            new { concurrencyStamp = paymobTest.ConcurrencyStamp },
            JsonOptions);
        var taskB = gatewayAdmin.PatchAsJsonAsync(
            $"/api/platform/billing/gateways/{altTest.Id}/default",
            new { concurrencyStamp = altTest.ConcurrencyStamp },
            JsonOptions);

        var concurrentResults = await Task.WhenAll(taskA, taskB);
        Assert.All(concurrentResults, r =>
            Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, $"Unexpected status: {r.StatusCode}"));
        Assert.Contains(concurrentResults, r => r.StatusCode == HttpStatusCode.OK);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var defaultCount = await db.PaymentGateways
                .AsNoTracking()
                .CountAsync(g => g.Environment == BillingEnvironment.Test && g.IsDefault);
            Assert.Equal(1, defaultCount);
        }

        // Refresh Paymob Test before credential tests
        var refreshedGateways = (await (await gatewayAdmin.GetAsync("/api/platform/billing/gateways"))
            .Content.ReadFromJsonAsync<ApiResponse<List<PaymentGatewayDto>>>(JsonOptions))!.Data!;
        paymobTest = refreshedGateways.First(g => g.Id == paymobTest.Id);

        // Short secret + validation failure must not echo secret in error response
        const string shortSecret = "ab";
        var invalidCredsResp = await gatewayAdmin.PutAsJsonAsync(
            $"/api/platform/billing/gateways/{paymobTest.Id}/credentials",
            new
            {
                apiKey = shortSecret,
                clearApiKey = true,
                secretKey = (string?)null,
                clearSecretKey = false,
                hmacSecret = (string?)null,
                clearHmacSecret = false,
                concurrencyStamp = paymobTest.ConcurrencyStamp
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCredsResp.StatusCode);
        var invalidBody = await invalidCredsResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain($"\"{shortSecret}\"", invalidBody);

        // Save short + long synthetic secrets: masked as presence-only "••••••••" with zero characters leaked
        const string syntheticLongSecret = "syn_long_secret_key_value_9988";
        const string syntheticHmac = "syn_hmac_secret_value_7766";

        var credsResp = await gatewayAdmin.PutAsJsonAsync(
            $"/api/platform/billing/gateways/{paymobTest.Id}/credentials",
            new
            {
                apiKey = shortSecret,
                clearApiKey = false,
                secretKey = syntheticLongSecret,
                clearSecretKey = false,
                hmacSecret = syntheticHmac,
                clearHmacSecret = false,
                concurrencyStamp = paymobTest.ConcurrencyStamp
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, credsResp.StatusCode);
        var withCreds = (await credsResp.Content.ReadFromJsonAsync<ApiResponse<PaymentGatewayDto>>(JsonOptions))!.Data!;

        Assert.True(withCreds.HasApiKey);
        Assert.Equal("••••••••", withCreds.MaskedApiKey);
        Assert.True(withCreds.HasSecretKey);
        Assert.Equal("••••••••", withCreds.MaskedSecretKey);
        Assert.True(withCreds.HasHmacSecret);
        Assert.Equal("••••••••", withCreds.MaskedHmacSecret);

        var rawBody = await credsResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(syntheticLongSecret, rawBody);
        Assert.DoesNotContain(syntheticHmac, rawBody);
        Assert.DoesNotContain("9988", rawBody);
        Assert.DoesNotContain("7766", rawBody);

        // Clear a secret safely
        var clearResp = await gatewayAdmin.PutAsJsonAsync(
            $"/api/platform/billing/gateways/{paymobTest.Id}/credentials",
            new
            {
                apiKey = (string?)null,
                clearApiKey = true,
                secretKey = (string?)null,
                clearSecretKey = false,
                hmacSecret = (string?)null,
                clearHmacSecret = false,
                concurrencyStamp = withCreds.ConcurrencyStamp
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);
        var clearedDto = (await clearResp.Content.ReadFromJsonAsync<ApiResponse<PaymentGatewayDto>>(JsonOptions))!.Data!;
        Assert.False(clearedDto.HasApiKey);
        Assert.Null(clearedDto.MaskedApiKey);
        Assert.True(clearedDto.HasSecretKey);

        // Verify Live environment credentials remain isolated (null) & audit logs redact nested secrets
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var liveCred = await db.PaymentGatewayCredentials
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.PaymentGatewayId == paymobLive.Id);
            Assert.Null(liveCred);

            var auditService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var nestedProbe = new Dictionary<string, object?>
            {
                ["gateway"] = "paymob",
                ["nested"] = new Dictionary<string, object?>
                {
                    ["SecretKey"] = syntheticLongSecret,
                    ["hmacSecret"] = syntheticHmac,
                    ["ApiKey"] = shortSecret
                }
            };
            await auditService.WriteAsync(
                new AuditLogEntry(
                    Action: "billing.gateway_redaction_probe",
                    EntityType: "PaymentGateway",
                    EntityId: paymobTest.Id.ToString(),
                    Metadata: nestedProbe,
                    EventKey: HistoryEventKeys.BillingGatewayCredentialsUpdated,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Billing,
                    Scope: HistoryScope.Platform),
                saveChanges: true);

            var latestAudit = await db.AuditLogs
                .AsNoTracking()
                .OrderByDescending(a => a.CreatedAt)
                .FirstAsync(a => a.Action == "billing.gateway_redaction_probe");

            Assert.DoesNotContain(syntheticLongSecret, latestAudit.MetadataJson!);
            Assert.DoesNotContain(syntheticHmac, latestAudit.MetadataJson!);
            Assert.Contains("[REDACTED]", latestAudit.MetadataJson!);
        }
    }

    [Fact]
    public async Task PermissionCache_And_BillingSettingsCache_HandleConcurrentReadsAndInvalidationDeterministically()
    {
        // Deterministic concurrent permission cache + invalidation check across parallel scopes
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 12).Select(async idx =>
        {
            await barrier.Task;
            using var scope = _factory.Services.CreateScope();
            var permService = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var settingsService = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();

            if (idx % 4 == 0)
            {
                await permService.IncrementVersionAsync();
                permService.InvalidateLocalCache();
                await settingsService.IncrementVersionAsync();
                settingsService.InvalidateLocalCache();
            }

            var perms = await permService.GetEffectivePermissionsAsync("non-existent-user-id");
            var settings = await settingsService.GetCurrentAsync();
            Assert.Empty(perms);
            Assert.Equal(BillingSettings.DefaultCurrencyCode, settings.DefaultCurrency);
        }).ToArray();

        barrier.SetResult();
        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task AdministrativeMutations_CommitAuditAtomically_AndRollbackOnAuditFailure()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var settingsSvc = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();
        var throwingAudit = new FailingAuditLogService();

        // 1. UpdateBillingSettings rollback preserves previous authoritative settings and writes no audit log
        var beforeSettings = await settingsSvc.GetAuthoritativeAsync();
        var updateSettingsHandler = new Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings.UpdateBillingSettingsCommandHandler(
            db, settingsSvc, currentUser, throwingAudit);

        var settingsCmd = new Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings.UpdateBillingSettingsCommand(
            beforeSettings.ActiveEnvironment, beforeSettings.AllowManualBilling, beforeSettings.AllowComplimentarySubscriptions,
            beforeSettings.DefaultCurrency, beforeSettings.SupportedCurrencies, beforeSettings.TaxEnabled,
            beforeSettings.TaxRatePercent, beforeSettings.IsTaxInclusive, beforeSettings.TaxLabelEn, beforeSettings.TaxLabelAr,
            beforeSettings.TaxRegistrationNumber, "TEMP_UNCOMMITTED_NAME", beforeSettings.LegalBusinessNameAr,
            beforeSettings.BillingAddressEn, beforeSettings.BillingAddressAr, beforeSettings.CommercialRegistrationNumber,
            beforeSettings.SupportBillingEmail, beforeSettings.SupportBillingPhone, beforeSettings.InvoiceNumberPrefix,
            beforeSettings.ReceiptNumberPrefix, beforeSettings.CreditNoteNumberPrefix, beforeSettings.RefundNumberPrefix,
            beforeSettings.IncludeYearInDocumentNumber, beforeSettings.DocumentSequencePadding, 14,
            beforeSettings.AllowPartialPayments, beforeSettings.GracePeriodDays, beforeSettings.PaymentRetryIntervalHours,
            beforeSettings.MaxPaymentRetryAttempts, beforeSettings.EnableCashPayments, beforeSettings.EnableBankTransferPayments,
            beforeSettings.EnableInstaPayPayments, beforeSettings.EnableMobileWalletPayments, beforeSettings.EnableOtherManualPayments,
            beforeSettings.BankTransferInstructionsEn, beforeSettings.BankTransferInstructionsAr, beforeSettings.InstaPayInstructionsEn,
            beforeSettings.InstaPayInstructionsAr, beforeSettings.MobileWalletInstructionsEn, beforeSettings.MobileWalletInstructionsAr,
            beforeSettings.RenewalReminderDays, beforeSettings.TrialEndingReminderDays, beforeSettings.GracePeriodReminderHours,
            beforeSettings.PriceChangeNoticeMinimumDays, beforeSettings.ConcurrencyStamp, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => updateSettingsHandler.Handle(settingsCmd, CancellationToken.None));
        db.ChangeTracker.Clear();
        var afterSettings = await settingsSvc.GetAuthoritativeAsync();
        Assert.Equal(beforeSettings.LegalBusinessNameEn, afterSettings.LegalBusinessNameEn);
        Assert.Equal(beforeSettings.DefaultPaymentDueDays, afterSettings.DefaultPaymentDueDays);

        // 2. Gateway configuration, toggle, credentials, and default switch roll back atomically on audit failure
        var gwA = PaymentGateway.Create($"gw-a-{Guid.NewGuid():N}"[..16], "Gateway A", "بوابة أ", BillingEnvironment.Test, isEnabled: true, isDefault: true);
        var gwB = PaymentGateway.Create($"gw-b-{Guid.NewGuid():N}"[..16], "Gateway B", "بوابة ب", BillingEnvironment.Test, isEnabled: true, isDefault: false);
        var credA = PaymentGatewayCredential.Create(gwA.Id, BillingEnvironment.Test);
        credA.ApplySecretUpdates(protector.Protect("orig-api-key"), "ikey", false, null, null, false, null, null, false, "seed");
        db.PaymentGateways.AddRange(gwA, gwB);
        db.PaymentGatewayCredentials.Add(credA);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var cfgHandler = new Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration.UpdatePaymentGatewayConfigurationCommandHandler(db, throwingAudit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => cfgHandler.Handle(
            new Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration.UpdatePaymentGatewayConfigurationCommand(
                gwB.Id, "MODIFIED_B", "معدل", "999", null, null, null, null, gwB.ConcurrencyStamp), CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Equal("Gateway B", (await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gwB.Id)).DisplayNameEn);

        var toggleHandler = new Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway.TogglePaymentGatewayCommandHandler(db, throwingAudit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => toggleHandler.Handle(
            new Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway.TogglePaymentGatewayCommand(
                gwB.Id, false, gwB.ConcurrencyStamp), CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.True((await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gwB.Id)).IsEnabled);

        var credHandler = new Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials.UpdatePaymentGatewayCredentialsCommandHandler(
            db, protector, currentUser, throwingAudit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => credHandler.Handle(
            new Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials.UpdatePaymentGatewayCredentialsCommand(
                gwA.Id, "new-secret-api-key", false, null, false, null, false, gwA.ConcurrencyStamp), CancellationToken.None));
        db.ChangeTracker.Clear();
        var reloadedCred = await db.PaymentGatewayCredentials.AsNoTracking().FirstAsync(c => c.PaymentGatewayId == gwA.Id);
        Assert.Equal("orig-api-key", protector.Unprotect(reloadedCred.EncryptedApiKey!));

        var defaultHandler = new Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway.SetDefaultPaymentGatewayCommandHandler(db, throwingAudit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => defaultHandler.Handle(
            new Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway.SetDefaultPaymentGatewayCommand(
                gwB.Id, gwB.ConcurrencyStamp), CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.True((await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gwA.Id)).IsDefault);
        Assert.False((await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gwB.Id)).IsDefault);

        // Cleanup temporary test gateways
        await db.PaymentGatewayCredentials.Where(c => c.PaymentGatewayId == gwA.Id).ExecuteDeleteAsync();
        await db.PaymentGateways.Where(g => g.Id == gwA.Id || g.Id == gwB.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task PermissionService_DatabaseVersioning_PropagatesAcrossIndependentWorkers_HandlesInFlightRevocation_AndFailsClosedOnDbError()
    {
        string roleId;
        string userId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roleManager = setupScope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var userManager = setupScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var role = ApplicationRole.CreateCustom($"AuditPermRole-{Guid.NewGuid():N}"[..20], "Audit permission test role");
            Assert.True((await roleManager.CreateAsync(role)).Succeeded);
            Assert.True((await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, Permissions.Billing.View))).Succeeded);
            roleId = role.Id;

            var workerEmail = $"perm-worker-{Guid.NewGuid():N}@taboor.local";
            var user = new ApplicationUser
            {
                UserName = workerEmail,
                Email = workerEmail,
                FullName = "Worker Test",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            Assert.True((await userManager.CreateAsync(user, "Taboor@12345")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(user, role.Name!)).Succeeded);
            userId = user.Id;
        }

        // Two independent IMemoryCache instances simulating Worker A and Worker B sharing SQL Server
        using var workerACache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
        using var workerBCache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());

        // 1. Warm Worker A and Worker B caches -> both see Billing.View
        using (var scopeA = _factory.Services.CreateScope())
        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcA = new Taboor_Infrastructure.Services.PlatformPermissionService(scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerACache);
            var svcB = new Taboor_Infrastructure.Services.PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);

            Assert.True(await svcA.HasPermissionAsync(userId, Permissions.Billing.View));
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));

            // 2. Worker A grants Billing.ManageSettings and invalidates -> Worker B immediately observes it
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dbA.RoleClaims.Add(new IdentityRoleClaim<string> { RoleId = roleId, ClaimType = Permissions.ClaimType, ClaimValue = Permissions.Billing.ManageSettings });
            await dbA.SaveChangesAsync();
            await svcA.IncrementVersionAsync();
            svcA.InvalidateLocalCache();

            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.ManageSettings));
        }

        // 3. Deterministic in-flight race: Worker A starts read -> pauses before post-load revalidation ->
        //    Worker B revokes Billing.ManageSettings & invalidates -> Worker A resumes and MUST NOT cache or return stale ManageSettings
        var workerAReadEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowWorkerAResume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using (var scopeA = _factory.Services.CreateScope())
        using (var scopeB = _factory.Services.CreateScope())
        {
            // Force cache miss on Worker A by clearing its cache for a fresh in-flight DB read
            workerACache.Compact(1.0);
            var svcA = new Taboor_Infrastructure.Services.PlatformPermissionService(scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerACache)
            {
                OnBeforePostLoadRevalidationAsync = async () =>
                {
                    workerAReadEntered.TrySetResult();
                    await allowWorkerAResume.Task;
                }
            };
            var svcB = new Taboor_Infrastructure.Services.PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);

            var inFlightReadTask = svcA.GetEffectivePermissionsAsync(userId);
            await workerAReadEntered.Task;

            // Worker B revokes Billing.ManageSettings and bumps DB version while Worker A is mid-read
            var dbB = scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dbB.RoleClaims
                .Where(rc => rc.RoleId == roleId && rc.ClaimType == Permissions.ClaimType && rc.ClaimValue == Permissions.Billing.ManageSettings)
                .ExecuteDeleteAsync();
            await svcB.IncrementVersionAsync();
            svcB.InvalidateLocalCache();

            allowWorkerAResume.SetResult();
            var workerAResult = await inFlightReadTask;
            Assert.DoesNotContain(Permissions.Billing.ManageSettings, workerAResult);

            // Subsequent read on Worker A also reflects revocation (obsolete snapshot was never cached)
            Assert.False(await svcA.HasPermissionAsync(userId, Permissions.Billing.ManageSettings));
        }

        // 4. Role deactivation and user blocking immediately propagate across workers
        using (var scopeA = _factory.Services.CreateScope())
        using (var scopeB = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var svcA = new Taboor_Infrastructure.Services.PlatformPermissionService(dbA, workerACache);
            var svcB = new Taboor_Infrastructure.Services.PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);

            var role = await dbA.Roles.FirstAsync(r => r.Id == roleId);
            role.Deactivate();
            await dbA.SaveChangesAsync();
            await svcA.IncrementVersionAsync();
            svcA.InvalidateLocalCache();

            Assert.False(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));

            role.Activate();
            await dbA.SaveChangesAsync();
            await svcA.IncrementVersionAsync();
            svcA.InvalidateLocalCache();
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));

            var user = await dbA.Users.FirstAsync(u => u.Id == userId);
            user.IsBlocked = true;
            await dbA.SaveChangesAsync();
            await svcA.IncrementVersionAsync();
            svcA.InvalidateLocalCache();
            Assert.Empty(await svcB.GetEffectivePermissionsAsync(userId));
        }

        // 5. Fail-closed on database failure during version check
        using (var cancelledScope = _factory.Services.CreateScope())
        {
            var svc = new Taboor_Infrastructure.Services.PlatformPermissionService(
                cancelledScope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerACache);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => svc.GetEffectivePermissionsAsync(userId, cts.Token));
        }
    }

    [Fact]
    public async Task BillingSettingsService_AuthoritativeAndCrossWorkerCache_PreserveConsistency()
    {
        using var workerACache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
        using var workerBCache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());

        using var scopeA = _factory.Services.CreateScope();
        using var scopeB = _factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var svcA = new Taboor_Infrastructure.Services.Billing.BillingSettingsService(dbA, workerACache);
        var svcB = new Taboor_Infrastructure.Services.Billing.BillingSettingsService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);

        var initialA = await svcA.GetCurrentAsync();
        var initialB = await svcB.GetCurrentAsync();
        Assert.Equal(initialA.LegalBusinessNameEn, initialB.LegalBusinessNameEn);

        var entity = await dbA.BillingSettings.FirstAsync(s => s.SingletonKey == BillingSettings.DefaultSingletonKey);
        var originalName = entity.LegalBusinessNameEn;
        entity.Update(
            entity.ActiveEnvironment, entity.AllowManualBilling, entity.AllowComplimentarySubscriptions,
            entity.DefaultCurrency, entity.SupportedCurrenciesCsv, entity.TaxEnabled, entity.TaxRatePercent,
            entity.IsTaxInclusive, entity.TaxLabelEn, entity.TaxLabelAr, entity.TaxRegistrationNumber,
            "Taboor Updated Cache Test", entity.LegalBusinessNameAr, entity.BillingAddressEn, entity.BillingAddressAr,
            entity.CommercialRegistrationNumber, entity.SupportBillingEmail, entity.SupportBillingPhone,
            entity.InvoiceNumberPrefix, entity.ReceiptNumberPrefix, entity.CreditNoteNumberPrefix, entity.RefundNumberPrefix,
            entity.IncludeYearInDocumentNumber, entity.DocumentSequencePadding, entity.DefaultPaymentDueDays,
            entity.AllowPartialPayments, entity.GracePeriodDays, entity.PaymentRetryIntervalHours,
            entity.MaxPaymentRetryAttempts, entity.EnableCashPayments, entity.EnableBankTransferPayments,
            entity.EnableInstaPayPayments, entity.EnableMobileWalletPayments, entity.EnableOtherManualPayments,
            entity.BankTransferInstructionsEn, entity.BankTransferInstructionsAr, entity.InstaPayInstructionsEn,
            entity.InstaPayInstructionsAr, entity.MobileWalletInstructionsEn, entity.MobileWalletInstructionsAr,
            entity.RenewalReminderDaysCsv, entity.TrialEndingReminderDaysCsv, entity.GracePeriodReminderHours,
            entity.PriceChangeNoticeMinimumDays, "test");
        await dbA.SaveChangesAsync();
        await svcA.IncrementVersionAsync();
        svcA.InvalidateLocalCache();

        var updatedB = await svcB.GetCurrentAsync();
        Assert.Equal("Taboor Updated Cache Test", updatedB.LegalBusinessNameEn);
        Assert.Equal("Taboor Updated Cache Test", (await svcB.GetAuthoritativeAsync()).LegalBusinessNameEn);

        // Restore original name
        entity.Update(
            entity.ActiveEnvironment, entity.AllowManualBilling, entity.AllowComplimentarySubscriptions,
            entity.DefaultCurrency, entity.SupportedCurrenciesCsv, entity.TaxEnabled, entity.TaxRatePercent,
            entity.IsTaxInclusive, entity.TaxLabelEn, entity.TaxLabelAr, entity.TaxRegistrationNumber,
            originalName, entity.LegalBusinessNameAr, entity.BillingAddressEn, entity.BillingAddressAr,
            entity.CommercialRegistrationNumber, entity.SupportBillingEmail, entity.SupportBillingPhone,
            entity.InvoiceNumberPrefix, entity.ReceiptNumberPrefix, entity.CreditNoteNumberPrefix, entity.RefundNumberPrefix,
            entity.IncludeYearInDocumentNumber, entity.DocumentSequencePadding, entity.DefaultPaymentDueDays,
            entity.AllowPartialPayments, entity.GracePeriodDays, entity.PaymentRetryIntervalHours,
            entity.MaxPaymentRetryAttempts, entity.EnableCashPayments, entity.EnableBankTransferPayments,
            entity.EnableInstaPayPayments, entity.EnableMobileWalletPayments, entity.EnableOtherManualPayments,
            entity.BankTransferInstructionsEn, entity.BankTransferInstructionsAr, entity.InstaPayInstructionsEn,
            entity.InstaPayInstructionsAr, entity.MobileWalletInstructionsEn, entity.MobileWalletInstructionsAr,
            entity.RenewalReminderDaysCsv, entity.TrialEndingReminderDaysCsv, entity.GracePeriodReminderHours,
            entity.PriceChangeNoticeMinimumDays, "test");
        await dbA.SaveChangesAsync();
        await svcA.IncrementVersionAsync();
        svcA.InvalidateLocalCache();
    }

    [Fact]
    public async Task GatewayHandlers_ClassifyConcurrencyAndUniqueConflicts_WithoutSwallowingConnectivityOrProgrammingErrors()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var gw = PaymentGateway.Create($"exc-{Guid.NewGuid():N}"[..16], "Exception Test", "اختبار", BillingEnvironment.Test, isEnabled: true);
        db.PaymentGateways.Add(gw);
        await db.SaveChangesAsync();
        var originalStamp = gw.ConcurrencyStamp;

        // 1. Stale concurrency stamp throws 409 Conflict
        gw.UpdateConfiguration("Changed", gw.DisplayNameAr, null, null, null, null, null);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var defaultHandler = new Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway.SetDefaultPaymentGatewayCommandHandler(
            db, scope.ServiceProvider.GetRequiredService<IAuditLogService>());
        var conflictEx = await Assert.ThrowsAsync<AppException>(() => defaultHandler.Handle(
            new Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway.SetDefaultPaymentGatewayCommand(gw.Id, originalStamp),
            CancellationToken.None));
        Assert.Equal(ErrorType.Conflict, conflictEx.ErrorType);

        // 2. Non-unique DbUpdateException is NOT misclassified as a unique-constraint conflict
        var genericDbUpdate = new DbUpdateException("Simulated connectivity or constraint failure", new InvalidOperationException("inner"));
        Assert.False(Taboor_Application.Features.Billing.Common.BillingSqlExceptionClassifier.IsUniqueConstraintViolation(genericDbUpdate, "UX_PaymentGateways_Environment_Default"));

        // 3. Programming error (InvalidOperationException) inside SetDefaultPaymentGatewayCommandHandler is NOT swallowed into 409 Conflict
        var failingAuditHandler = new Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway.SetDefaultPaymentGatewayCommandHandler(
            db, new FailingAuditLogService());
        var freshGw = await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gw.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => failingAuditHandler.Handle(
            new Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway.SetDefaultPaymentGatewayCommand(gw.Id, freshGw.ConcurrencyStamp),
            CancellationToken.None));

        await db.PaymentGateways.Where(g => g.Id == gw.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task GatewayRegistryInitializer_IsIdempotent_DoesNotRunOnGet_AndKeepsCapabilitiesDisabled()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Seeded Paymob gateways keep unverified capabilities conservatively disabled
        var paymobRows = await db.PaymentGateways.AsNoTracking().Where(g => g.Key == "paymob").ToListAsync();
        Assert.Equal(2, paymobRows.Count);
        foreach (var g in paymobRows)
        {
            Assert.False(g.IsEnabled);
            Assert.False(g.IsDefault);
            Assert.False(g.SupportsCheckout);
            Assert.False(g.SupportsPaymentLinks);
            Assert.False(g.SupportsWebhooks);
            Assert.False(g.SupportsTokenization);
            Assert.False(g.SupportsSavedCardCharge);
            Assert.False(g.SupportsRefunds);
            Assert.False(g.SupportsReconciliation);
        }

        // 2. GET query performs zero persistence writes
        db.ChangeTracker.Clear();
        var getHandler = new Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways.GetPaymentGatewaysQueryHandler(db);
        var result = await getHandler.Handle(new Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways.GetPaymentGatewaysQuery(), CancellationToken.None);
        Assert.True(result.Count >= 2);
        Assert.All(db.ChangeTracker.Entries(), e => Assert.Equal(EntityState.Unchanged, e.State));

        // 3. Repeated initialization is idempotent and preserves existing merchant config
        var testPaymob = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        var prevMerchant = testPaymob.MerchantId;
        testPaymob.UpdateConfiguration(testPaymob.DisplayNameEn, testPaymob.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
        await db.SaveChangesAsync();

        await Taboor_Application.Features.Billing.Gateways.BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);
        var reloadedTest = await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == testPaymob.Id);
        Assert.Equal("1255704", reloadedTest.MerchantId);
        Assert.Equal("6052506", reloadedTest.IntegrationId);

        testPaymob.UpdateConfiguration(testPaymob.DisplayNameEn, testPaymob.DisplayNameAr, prevMerchant, null, null, null, null);
        await db.SaveChangesAsync();
    }

    private sealed class FailingAuditLogService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated audit persistence failure.");

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated audit persistence failure.");
    }
}
