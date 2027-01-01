using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Gateways;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing;
using Taboor_Infrastructure.Services.Billing.Paymob;
using Xunit;

namespace Taboor.Tests;

public sealed class BillingPaymobConfigurationTests
{
    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Taboor.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class NoOpPaymentConfirmationProcessor : IPaymentConfirmationProcessor
    {
        public Task<PaymentConfirmationResult> ConfirmPaymentAsync(PaymentConfirmationRequest request, CancellationToken ct = default) =>
            Task.FromResult(new PaymentConfirmationResult(request.PaymentId, PaymentStatus.Succeeded, true, null, null, null));

        public Task<PaymentStatus> RecordNonSuccessOutcomeAsync(PaymentOutcomeRequest request, CancellationToken ct = default) =>
            Task.FromResult(PaymentStatus.Pending);
    }

    private sealed class NoOpAuditLogService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default) => Task.FromResult(false);
    }

    private static async Task<(SqliteConnection Connection, ApplicationDbContext Db, DataProtectionBillingCredentialProtector Protector)> CreateHarnessAsync()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(conn)
            .Options;

        var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);

        var protector = new DataProtectionBillingCredentialProtector(
            new EphemeralDataProtectionProvider());

        return (conn, db, protector);
    }

    private static PaymobLocalDevelopmentOptions CreateDevOptions(
        string? environment = "Test",
        string? merchantId = "1255704",
        string? integrationId = "6052506",
        string? iframeId = "1096362",
        string? publicKey = "pk_test_local",
        string? apiKey = "api_test_local",
        string? secretKey = "sk_test_local",
        string? hmacSecret = "hmac_test_local") => new()
        {
            Environment = environment,
            MerchantId = merchantId,
            IntegrationId = integrationId,
            IframeId = iframeId,
            PublicKey = publicKey,
            ApiKey = apiKey,
            SecretKey = secretKey,
            HmacSecret = hmacSecret
        };

    private static string SignWebhookPayload(string rawJson, string hmacSecret)
    {
        using var doc = JsonDocument.Parse(rawJson);
        var obj = doc.RootElement.GetProperty("obj");
        var concatenated = PaymobHmacVerifier.BuildTransactionConcatenatedString(obj);
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(hmacSecret));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(concatenated)));
    }

    [Fact]
    public async Task Resolver_UsesDevelopmentFallback_WhenDbOnlyHasSeededEmptyShell()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var resolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions()),
            new StubHostEnvironment(Environments.Development));

        var resolved = await resolver.ResolveAsync(BillingEnvironment.Test);

        Assert.NotNull(resolved);
        Assert.Equal(PaymobConfigurationSource.DevelopmentFallback, resolved.Source);
        Assert.Equal(BillingEnvironment.Test, resolved.Environment);
        Assert.Equal("1255704", resolved.MerchantId);
        Assert.Equal("6052506", resolved.IntegrationId);
        Assert.Equal("1096362", resolved.IframeId);
        Assert.Equal("api_test_local", resolved.ApiKey);
        Assert.Equal("hmac_test_local", resolved.HmacSecret);
    }

    [Fact]
    public async Task Resolver_DatabaseTakesPrecedence_AndDoesNotMixWithDevelopmentConfig()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "999999", "888888", "777777", "pk_db", "card");
        var cred = PaymentGatewayCredential.Create(gw.Id, BillingEnvironment.Test);
        // Intentionally store API key ONLY — leave HMAC empty to assert no fallback/mixing.
        cred.ApplySecretUpdates(
            protector.Protect("api_db_only"), "only", false,
            null, null, false,
            null, null, false,
            "test-admin");
        db.PaymentGatewayCredentials.Add(cred);
        await db.SaveChangesAsync();

        var resolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions()),
            new StubHostEnvironment(Environments.Development));

        var resolved = await resolver.ResolveAsync(BillingEnvironment.Test);

        Assert.NotNull(resolved);
        Assert.Equal(PaymobConfigurationSource.Database, resolved.Source);
        Assert.Equal("999999", resolved.MerchantId);
        Assert.Equal("888888", resolved.IntegrationId);
        Assert.Equal("api_db_only", resolved.ApiKey);
        // Must NOT silently borrow hmac_test_local from Development options!
        Assert.Null(resolved.HmacSecret);
    }

    [Fact]
    public async Task Resolver_NeverFallsBackToDevelopment_InProductionOrStaging()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var prodResolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions()),
            new StubHostEnvironment(Environments.Production));
        var stagingResolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions()),
            new StubHostEnvironment(Environments.Staging));

        Assert.Null(await prodResolver.ResolveAsync(BillingEnvironment.Test));
        Assert.Null(await stagingResolver.ResolveAsync(BillingEnvironment.Test));
    }

    [Fact]
    public async Task Resolver_NeverFallsBackToDevelopment_ForLiveEnvironment()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var resolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions(environment: "Test")),
            new StubHostEnvironment(Environments.Development));

        Assert.Null(await resolver.ResolveAsync(BillingEnvironment.Live));
    }

    [Fact]
    public async Task Resolver_RejectsDevelopmentConfig_WhenDeclaredEnvironmentIsLive()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var resolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions(environment: "Live")),
            new StubHostEnvironment(Environments.Development));

        Assert.Null(await resolver.ResolveAsync(BillingEnvironment.Test));
        Assert.Null(await resolver.ResolveAsync(BillingEnvironment.Live));
    }

    [Fact]
    public async Task Resolver_TreatsPlaceholderSecretsAsUnconfigured()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var resolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions(
                publicKey: "YOUR_PAYMOB_TEST_PUBLIC_KEY",
                apiKey: "YOUR_PAYMOB_TEST_API_KEY",
                secretKey: "YOUR_PAYMOB_TEST_SECRET_KEY",
                hmacSecret: "YOUR_PAYMOB_TEST_HMAC_SECRET")),
            new StubHostEnvironment(Environments.Development));

        var resolved = await resolver.ResolveAsync(BillingEnvironment.Test);

        Assert.NotNull(resolved);
        Assert.Equal("1255704", resolved.MerchantId);
        Assert.Null(resolved.PublicKey);
        Assert.Null(resolved.ApiKey);
        Assert.Null(resolved.SecretKey);
        Assert.Null(resolved.HmacSecret);
    }

    [Fact]
    public async Task WebhookProcessor_UsesDatabaseHmacSecret_AndRejectsDevelopmentHmacSecretWhenDbConfigured()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
        var cred = PaymentGatewayCredential.Create(gw.Id, BillingEnvironment.Test);
        cred.ApplySecretUpdates(
            protector.Protect("api_db"), "i_db", false,
            null, null, false,
            protector.Protect("hmac_db_authoritative"), "tive", false,
            "test-admin");
        db.PaymentGatewayCredentials.Add(cred);
        await db.SaveChangesAsync();

        var resolver = new PaymobConfigurationResolver(
            db,
            protector,
            Options.Create(CreateDevOptions(hmacSecret: "hmac_test_local_wrong")),
            new StubHostEnvironment(Environments.Development));

        var processor = new PaymobWebhookProcessor(
            db,
            protector,
            new NoOpPaymentConfirmationProcessor(),
            new NoOpAuditLogService(),
            NullLogger<PaymobWebhookProcessor>.Instance,
            resolver);

        const string payload = """
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 123456,
            "pending": false,
            "amount_cents": 10000,
            "success": true,
            "is_auth": false,
            "is_capture": false,
            "is_standalone_payment": true,
            "is_voided": false,
            "is_refunded": false,
            "is_3d_secure": true,
            "is_live": false,
            "integration_id": 6052506,
            "has_parent_transaction": false,
            "order": { "id": 654321, "merchant_order_id": "00000000000000000000000000000000" },
            "created_at": "2026-12-29T00:00:00.000000",
            "currency": "EGP",
            "error_occured": false,
            "owner": 1255704,
            "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;

        var devSignature = SignWebhookPayload(payload, "hmac_test_local_wrong");
        var devEx = await Assert.ThrowsAsync<AppException>(() => processor.ProcessAsync(payload, devSignature));
        Assert.Equal(ErrorType.Unauthorized, devEx.ErrorType);

        var dbSignature = SignWebhookPayload(payload, "hmac_db_authoritative");
        // Passes HMAC verification and proceeds to payment lookup (no matching payment row in this isolated unit test).
        var dbEx = await Assert.ThrowsAsync<AppException>(() => processor.ProcessAsync(payload, dbSignature));
        Assert.NotEqual(ErrorType.Unauthorized, dbEx.ErrorType);
        Assert.Contains("No matching payment", dbEx.Message);
    }

    [Fact]
    public async Task Initializer_FreshSeed_MatchesVerifiedPaymobCapabilities_AndStartsDisabled()
    {
        var (conn, db, _) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var gateways = await db.PaymentGateways.AsNoTracking()
            .Where(g => g.Key == "paymob")
            .ToListAsync();

        Assert.Equal(2, gateways.Count);
        foreach (var gw in gateways)
        {
            Assert.False(gw.IsEnabled);
            Assert.False(gw.IsDefault);
            Assert.True(gw.SupportsCheckout);
            Assert.True(gw.SupportsPaymentLinks);
            Assert.True(gw.SupportsWebhooks);
            Assert.True(gw.SupportsReconciliation);
            Assert.False(gw.SupportsTokenization);
            Assert.False(gw.SupportsSavedCardCharge);
            Assert.False(gw.SupportsRefunds);
        }
    }

    [Fact]
    public async Task Initializer_SynchronizesStaleSeededRecords_PreservingConfigCredentialsAndIsolation()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var testGw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        var liveGw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Live);

        // Simulate legacy all-false Test record with saved config + credentials + enabled state
        testGw.UpdateCapabilities(false, false, false, false, false, false, false);
        testGw.UpdateConfiguration(testGw.DisplayNameEn, testGw.DisplayNameAr, "111111", "222222", "333333", "pk_test", "card");
        testGw.SetEnabled(true, isDefault: true);
        var testCred = PaymentGatewayCredential.Create(testGw.Id, BillingEnvironment.Test);
        testCred.ApplySecretUpdates(
            protector.Protect("api_test_secret"), "cret", false,
            null, null, false,
            protector.Protect("hmac_test_secret"), "cret", false,
            "admin-1");
        db.PaymentGatewayCredentials.Add(testCred);

        // Simulate drifted Live record with unsupported capabilities mistakenly enabled
        liveGw.UpdateCapabilities(false, false, false, true, true, true, false);
        liveGw.UpdateConfiguration(liveGw.DisplayNameEn, liveGw.DisplayNameAr, "999999", "888888", null, null, null);
        liveGw.SetEnabled(false, isDefault: false);
        await db.SaveChangesAsync();

        var originalTestEncApi = testCred.EncryptedApiKey;
        var originalTestEncHmac = testCred.EncryptedHmacSecret;

        // First sync updates stale capabilities on both rows
        await BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);

        var reloadedTest = await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == testGw.Id);
        var reloadedLive = await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == liveGw.Id);
        var reloadedCred = await db.PaymentGatewayCredentials.AsNoTracking().FirstAsync(c => c.PaymentGatewayId == testGw.Id);

        // Verified capabilities enabled, unsupported capabilities disabled
        foreach (var gw in new[] { reloadedTest, reloadedLive })
        {
            Assert.True(gw.SupportsCheckout);
            Assert.True(gw.SupportsPaymentLinks);
            Assert.True(gw.SupportsWebhooks);
            Assert.True(gw.SupportsReconciliation);
            Assert.False(gw.SupportsTokenization);
            Assert.False(gw.SupportsSavedCardCharge);
            Assert.False(gw.SupportsRefunds);
        }

        // Configuration, enablement, isolation, and encrypted storage preserved
        Assert.True(reloadedTest.IsEnabled);
        Assert.True(reloadedTest.IsDefault);
        Assert.Equal("111111", reloadedTest.MerchantId);
        Assert.Equal("222222", reloadedTest.IntegrationId);
        Assert.Equal("333333", reloadedTest.IframeId);
        Assert.Equal("pk_test", reloadedTest.PublicKey);

        Assert.False(reloadedLive.IsEnabled);
        Assert.False(reloadedLive.IsDefault);
        Assert.Equal("999999", reloadedLive.MerchantId);
        Assert.Equal("888888", reloadedLive.IntegrationId);

        Assert.Equal(originalTestEncApi, reloadedCred.EncryptedApiKey);
        Assert.Equal(originalTestEncHmac, reloadedCred.EncryptedHmacSecret);
        Assert.Equal("api_test_secret", protector.Unprotect(reloadedCred.EncryptedApiKey!));
        Assert.Equal("hmac_test_secret", protector.Unprotect(reloadedCred.EncryptedHmacSecret!));
        Assert.False(await db.PaymentGatewayCredentials.AsNoTracking().AnyAsync(c => c.PaymentGatewayId == liveGw.Id));

        // Second run is strictly idempotent (no stamp or timestamp churn)
        var testStamp = reloadedTest.ConcurrencyStamp;
        var testUpdated = reloadedTest.UpdatedAtUtc;
        var liveStamp = reloadedLive.ConcurrencyStamp;
        var liveUpdated = reloadedLive.UpdatedAtUtc;

        await BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);

        var afterRepeatTest = await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == testGw.Id);
        var afterRepeatLive = await db.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == liveGw.Id);
        Assert.Equal(testStamp, afterRepeatTest.ConcurrencyStamp);
        Assert.Equal(testUpdated, afterRepeatTest.UpdatedAtUtc);
        Assert.Equal(liveStamp, afterRepeatLive.ConcurrencyStamp);
        Assert.Equal(liveUpdated, afterRepeatLive.UpdatedAtUtc);
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler)
        {
            BaseAddress = new Uri("https://accept.paymob.com/api/")
        };
    }

    private sealed class StubPaymobHandler : HttpMessageHandler
    {
        private readonly string _longToken = new('a', 1100);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var json = path.EndsWith("auth/tokens")
                ? """{"token":"auth_tok_123"}"""
                : path.EndsWith("ecommerce/orders")
                    ? """{"id":99912345}"""
                    : $$"""{"token":"{{_longToken}}"}""";

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class StubSettingsService : Taboor_Application.Common.Interfaces.Billing.IBillingSettingsService
    {
        private static readonly Taboor_Application.Common.Interfaces.Billing.BillingSettingsSnapshot Snapshot = new(
            Guid.NewGuid(), BillingEnvironment.Test, true, true, "EGP", ["EGP"],
            false, 0m, false, null, null, null, null, null, null, null, null, null, null,
            "INV", "REC", "CN", "REF", true, 6, 7, true, 3, 24, null,
            true, true, true, true, true, null, null, null, null, null, null,
            [7, 3, 1], [3, 1], 24, 30, [], 1, DateTime.UtcNow, null, null, "stamp");

        public Task<Taboor_Application.Common.Interfaces.Billing.BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default) => Task.FromResult(Snapshot);
        public Task<Taboor_Application.Common.Interfaces.Billing.BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default) => Task.FromResult(Snapshot);
        public Task IncrementVersionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void InvalidateLocalCache() { }
    }

    private sealed class StubGatewayRegistry(IPaymentGatewayProvider provider) : IPaymentGatewayRegistry
    {
        public IPaymentGatewayProvider? GetProvider(string key) => key == "paymob" ? provider : null;
        public IReadOnlyCollection<IPaymentGatewayProvider> GetAllProviders() => [provider];
    }

    private sealed class StubCurrentUser : Taboor_Application.Common.Interfaces.ICurrentUserService
    {
        public string? UserId => "admin-test";
        public string? Email => "admin@taboor.local";
        public bool IsAuthenticated => true;
        public Guid? ActiveTenantId => null;
        public string? RequestedTenantIdRaw => null;
        public string? IpAddress => "127.0.0.1";
        public string? UserAgent => "test";
        public string? GetClaim(string claimType) => null;
    }

    [Fact]
    public async Task CreateOnlinePaymentLink_Succeeds_WithLongPaymobJwtUrl()
    {
        var (conn, db, protector) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var tenant = Taboor_Domain.Entities.Tenant.Create("Test Tenant", "test-tenant-link", "t@taboor.local", "01012345678");
        db.Tenants.Add(tenant);

        var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
        gw.SetEnabled(true, isDefault: true);
        var cred = PaymentGatewayCredential.Create(gw.Id, BillingEnvironment.Test);
        cred.ApplySecretUpdates(
            protector.Protect("api_key_valid"), "alid", false,
            null, null, false,
            protector.Protect("hmac_valid"), "alid", false,
            "admin");
        db.PaymentGatewayCredentials.Add(cred);

        var inv = BillingInvoice.CreateDraft(
            tenantId: tenant.Id,
            invoiceNumber: "TEST-INV-2026-000099",
            tenantNameSnapshot: tenant.Name,
            environment: BillingEnvironment.Test,
            workflowType: BillingWorkflowType.OnlinePaymentLink,
            tenantEmailSnapshot: "t@taboor.local",
            purpose: InvoicePurpose.ManualBilling,
            createdByUserId: "admin");
        inv.AddLineItem("Test Charge", "اختبار", 1, 10.00m);
        inv.Issue(DateTime.UtcNow, DateTime.UtcNow.AddDays(7));
        db.BillingInvoices.Add(inv);
        await db.SaveChangesAsync();

        var provider = new PaymobPaymentGatewayProvider(
            new StubHttpClientFactory(new StubPaymobHandler()),
            db,
            protector);

        var handler = new Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink.CreateOnlinePaymentLinkCommandHandler(
            db,
            new StubSettingsService(),
            new StubGatewayRegistry(provider),
            new StubCurrentUser(),
            new NoOpAuditLogService());

        var result = await handler.Handle(
            new Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink.CreateOnlinePaymentLinkCommand(
                inv.Id, 24, "paymob", null, null),
            CancellationToken.None);

        Assert.NotNull(result.ExternalCheckoutUrl);
        Assert.True(result.ExternalCheckoutUrl!.Length > 1000);
        Assert.Equal("99912345", result.ExternalOrderId);
    }
}
