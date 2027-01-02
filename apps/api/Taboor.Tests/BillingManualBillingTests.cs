using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.Billing.Reports.Queries.GetBillingCollectionsReport;
using Taboor_Application.Features.Billing.Reports.Queries.GetBillingOverview;
using Taboor_Application.Features.Exports.Common;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class BillingManualBillingIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new(4);

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"ManualBillRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Manual billing test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Manual Billing Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    private async Task<(Guid TenantId, BillingInvoiceDetailDto Invoice)> CreateIssuedInvoiceAsync(decimal amount = 500m)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"ManualClinic {suffix}", $"manualclinic-{suffix}", $"man-{suffix}@taboor.test", "01012345678");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            TenantId: tenant.Id,
            TenantSubscriptionId: null,
            WorkflowType: BillingWorkflowType.Manual,
            Purpose: InvoicePurpose.ManualBilling,
            Currency: "EGP",
            BillingPeriodStartUtc: null,
            BillingPeriodEndUtc: null,
            DueAtUtc: DateTime.UtcNow.AddDays(7),
            Notes: "Manual billing test",
            InternalNotes: null,
            IdempotencyKey: $"maninv-{suffix}",
            LineItems:
            [
                new DraftInvoiceLineItemInput("Pro Plan", "الباقة الاحترافية", 1, amount, 0m)
            ]));

        var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
        return (tenant.Id, issued);
    }

    [Fact]
    public async Task RecordManualPayment_WithProofUpload_SupportsPartialIdempotency_AndStreamsProof()
    {
        var (_, invoice) = await CreateIssuedInvoiceAsync(500m);
        var client = await CreateClientWithPermissionsAsync(
            "manual-collector@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Collect);

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("300.00"), "Amount");
        form.Add(new StringContent(nameof(ManualPaymentMethod.BankTransfer)), "Method");
        form.Add(new StringContent("BANK-REF-001"), "ExternalReference");
        form.Add(new StringContent("First partial transfer"), "Notes");
        form.Add(new StringContent("idem-part-1"), "IdempotencyKey");
        var fileContent = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "Proof", "receipt-proof.png");

        var resp1 = await client.PostAsync($"/api/platform/billing/invoices/{invoice.Id}/manual-payment", form);
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var body1 = await resp1.Content.ReadFromJsonAsync<ApiResponse<BillingPaymentDetailDto>>(JsonOptions);
        Assert.NotNull(body1?.Data);
        Assert.Equal(PaymentStatus.Succeeded, body1!.Data!.Status);
        Assert.True(body1.Data.HasProof);
        Assert.NotNull(body1.Data.ReceiptNumber);

        // Stream proof back
        var proofResp = await client.GetAsync($"/api/platform/billing/payments/{body1.Data.Id}/proof");
        Assert.Equal(HttpStatusCode.OK, proofResp.StatusCode);
        Assert.Equal("image/png", proofResp.Content.Headers.ContentType?.MediaType);

        // Complete remaining 200 EGP with idempotency key
        using var form2 = new MultipartFormDataContent();
        form2.Add(new StringContent("200.00"), "Amount");
        form2.Add(new StringContent(nameof(ManualPaymentMethod.Cash)), "Method");
        form2.Add(new StringContent("idem-part-2"), "IdempotencyKey");

        var resp2 = await client.PostAsync($"/api/platform/billing/invoices/{invoice.Id}/manual-payment", form2);
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);

        // Repeat idem-part-2 -> idempotent return without double payment
        using var form2Dup = new MultipartFormDataContent();
        form2Dup.Add(new StringContent("200.00"), "Amount");
        form2Dup.Add(new StringContent(nameof(ManualPaymentMethod.Cash)), "Method");
        form2Dup.Add(new StringContent("idem-part-2"), "IdempotencyKey");
        var resp2Dup = await client.PostAsync($"/api/platform/billing/invoices/{invoice.Id}/manual-payment", form2Dup);
        Assert.Equal(HttpStatusCode.OK, resp2Dup.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedInvoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, persistedInvoice.Status);
        Assert.Equal(500m, persistedInvoice.AmountPaid);
        Assert.Equal(0m, persistedInvoice.OutstandingBalance);
    }

    private sealed class StubPaymentLinkProvider(string providerKey) : IPaymentGatewayProvider
    {
        public string ProviderKey => providerKey;
        public PaymentGatewayCapabilities Capabilities { get; } = new(
            SupportsCheckout: true,
            SupportsPaymentLinks: true,
            SupportsWebhooks: false,
            SupportsTokenization: false,
            SupportsSavedCardCharge: false,
            SupportsRefunds: false,
            SupportsReconciliation: false);

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
            => Task.FromResult(new GatewayCheckoutResult(
                Succeeded: true,
                ExternalOrderId: $"STUB-ORD-{request.PaymentId:N}"[..20],
                ExternalSessionId: $"STUB-SES-{request.PaymentId:N}"[..20],
                RedirectUrl: $"https://checkout.stub.local/pay/{request.PaymentId:N}"));

        public Task<GatewayTransactionVerification> VerifyTransactionAsync(
            string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    [Fact]
    public async Task CreatePaymentLink_AndComplimentary_AndActivationOverride_EnforcePermissionsAndRules()
    {
        var (tenantId, invoice) = await CreateIssuedInvoiceAsync(400m);

        var defaultCollectorClient = await CreateClientWithPermissionsAsync(
            "link-collector@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Collect);

        // Conservative default (S02-MED-004 / R2-06): seeded Paymob gateways start disabled,
        // so payment-link creation must fail closed with HTTP 409 Conflict until a gateway is enabled.
        var noGatewayResp = await defaultCollectorClient.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{invoice.Id}/payment-link",
            new { ExpiresInHours = 48 });
        Assert.Equal(HttpStatusCode.Conflict, noGatewayResp.StatusCode);
        var noGatewayBody = await noGatewayResp.Content.ReadAsStringAsync();
        Assert.Contains("No enabled gateway supporting payment links", noGatewayBody, StringComparison.OrdinalIgnoreCase);

        // With an enabled payment-link-capable gateway registered, creation returns HTTP 200 OK
        // and enforces duplicate-active-link protection (HTTP 409).
        var stubProvider = new StubPaymentLinkProvider("stublinkgw");
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentGatewayProvider>(stubProvider);
            });
        });

        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (!await db.PaymentGateways.AnyAsync(g => g.Key == "stublinkgw" && g.Environment == BillingEnvironment.Test))
            {
                db.PaymentGateways.Add(PaymentGateway.Create(
                    "stublinkgw", "Stub Link GW", "بوابة روابط تجريبية", BillingEnvironment.Test,
                    isEnabled: true, isDefault: true, supportsCheckout: true, supportsPaymentLinks: true));
                await db.SaveChangesAsync();
            }
        }

        var collectorClient = customFactory.CreateClient();
        collectorClient.DefaultRequestHeaders.Authorization = defaultCollectorClient.DefaultRequestHeaders.Authorization;
        var linkResp = await collectorClient.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{invoice.Id}/payment-link",
            new { ExpiresInHours = 48 });
        Assert.Equal(HttpStatusCode.OK, linkResp.StatusCode);
        var linkBody = await linkResp.Content.ReadFromJsonAsync<ApiResponse<OnlinePaymentLinkDto>>(JsonOptions);
        Assert.NotNull(linkBody?.Data);
        Assert.Equal(OnlinePaymentLinkStatus.Active, linkBody!.Data!.Status);
        Assert.Equal(400m, linkBody.Data.Amount);
        Assert.False(string.IsNullOrWhiteSpace(linkBody.Data.Token));
        Assert.NotNull(linkBody.Data.RelatedPaymentId);

        // Second link attempt on the same invoice while active link exists must be rejected with HTTP 409.
        var dupLinkResp = await collectorClient.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{invoice.Id}/payment-link",
            new { ExpiresInHours = 48 });
        Assert.Equal(HttpStatusCode.Conflict, dupLinkResp.StatusCode);

        // Collector without Override cannot mark complimentary
        var compForbidden = await collectorClient.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{invoice.Id}/complimentary",
            new { Reason = "VIP partner waiver" });
        Assert.Equal(HttpStatusCode.Forbidden, compForbidden.StatusCode);

        var overrideClient = await CreateClientWithPermissionsAsync(
            "override-admin@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Override);

        var compOk = await overrideClient.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{invoice.Id}/complimentary",
            new { Reason = "VIP partner waiver" });
        Assert.Equal(HttpStatusCode.OK, compOk.StatusCode);
        var compBody = await compOk.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions);
        Assert.Equal(InvoiceStatus.Paid, compBody!.Data!.Status);
        Assert.Equal(BillingWorkflowType.Complimentary, compBody.Data.WorkflowType);
        Assert.Empty(compBody.Data.Receipts);

        // Create a PastDue subscription and activate via override
        Guid subId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create("Override Plan", "Plan", limits, isActive: true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenantId,
                plan.Id,
                null,
                400m,
                "EGP",
                BillingCycle.Monthly,
                limits,
                DateTime.UtcNow.AddDays(-35),
                DateTime.UtcNow.AddDays(-5),
                planNameSnapshot: "Override Plan",
                autoRenew: false);
            sub.MarkPastDue();
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();
            subId = sub.Id;
        }

        var overrideResp = await overrideClient.PostAsJsonAsync(
            $"/api/platform/billing/subscriptions/{subId}/activate-override",
            new { Reason = "Bank transfer confirmed offline by finance lead" });
        Assert.Equal(HttpStatusCode.OK, overrideResp.StatusCode);
        var overrideBody = await overrideResp.Content.ReadFromJsonAsync<ApiResponse<ActivationOverrideResultDto>>(JsonOptions);
        Assert.Equal("Active", overrideBody!.Data!.Status);
    }

    [Fact]
    public async Task ProofSecurity_RejectsSpoofedPdfExtension_WhenMagicBytesAreInvalid()
    {
        var (_, invoice) = await CreateIssuedInvoiceAsync(250m);
        var collectorClient = await CreateClientWithPermissionsAsync(
            "proof-sec@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Collect);

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("250"), "Amount");
        form.Add(new StringContent("BankTransfer"), "Method");
        form.Add(new StringContent("SPOOF-REF-1"), "ExternalReference");
        var spoofedContent = new ByteArrayContent("<html><script>alert(1)</script></html>"u8.ToArray());
        spoofedContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/pdf");
        form.Add(spoofedContent, "Proof", "fake-receipt.pdf");

        var resp = await collectorClient.PostAsync($"/api/platform/billing/invoices/{invoice.Id}/manual-payment", form);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task H5_M5_H6_OverviewAttributesByPaidAtUtc_SupportsCollectionsReport_AndExportsBillingDataset()
    {
        Guid tenantId;
        var janDate = new DateTime(2026, 1, 31, 22, 0, 0, DateTimeKind.Utc);
        var febDate = new DateTime(2026, 2, 2, 10, 0, 0, DateTimeKind.Utc);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"H5Clinic {suffix}", $"h5-{suffix}", $"h5-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
                null, null, febDate.AddDays(7), "H5 test", null, $"h5inv-{suffix}",
                [new DraftInvoiceLineItemInput("=SUM(1,2)", "باقة", 1, 600m, 0m)]));
            var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            // Payment created in Jan, confirmed/paid in Feb
            var payment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                600m, "EGP", invoiceId: issued.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            await db.BillingPayments.Where(p => p.Id == payment.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAtUtc, janDate));

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                payment.Id, VerifiedAmount: 600m, VerifiedCurrency: "EGP", PaidAtUtc: febDate));
        }

        using var checkScope = _factory.Services.CreateScope();
        var checkSender = checkScope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        // January window (before Feb 1) must NOT include Feb 2 PaidAtUtc payment
        var janOverview = await checkSender.Send(new GetBillingOverviewQuery(
            BillingEnvironment.Test, "EGP", janDate.AddDays(-1), new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), tenantId));
        Assert.Equal(0m, janOverview.GrossCollections);

        // February window MUST include Feb 2 PaidAtUtc payment
        var febOverview = await checkSender.Send(new GetBillingOverviewQuery(
            BillingEnvironment.Test, "EGP", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), febDate.AddDays(1), tenantId));
        Assert.Equal(600m, febOverview.GrossCollections);

        var colReport = await checkSender.Send(new GetBillingCollectionsReportQuery(
            BillingEnvironment.Test, "EGP", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), febDate.AddDays(1), tenantId));
        Assert.Equal(600m, colReport.GrossCollections);
        Assert.Single(colReport.DailyBreakdown);

        // H6: BillingExportProvider builds dataset with formula sanitization
        var providers = checkScope.ServiceProvider.GetServices<IExportDatasetProvider>();
        var billingExport = providers.First(p => p.ModuleKey == "billing");
        var exportResult = await billingExport.BuildDatasetAsync(
            new ExportExecutionContext(
                "admin", "Admin", "billing", ExportFormat.Csv, ExportScope.CurrentPage, "en",
                new ExportRequestParameters { SubTab = "payments", StartDate = DateOnly.FromDateTime(febDate.AddDays(-1)), EndDate = DateOnly.FromDateTime(febDate.AddDays(1)) },
                new HashSet<string> { Permissions.Billing.Export },
                true),
            null, CancellationToken.None);
        Assert.True(exportResult.TotalMatchedRecords >= 1);
    }
}
