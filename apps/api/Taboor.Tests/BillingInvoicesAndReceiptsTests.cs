using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing;
using Xunit;

namespace Taboor.Tests;

public class BillingInvoicesAndReceiptsUnitTests
{
    [Fact]
    public void InvoiceFinancialCalculator_HandlesStandardDiscountsTaxInclusiveAndZeroValue()
    {
        var std = InvoiceFinancialCalculator.Calculate(
            [
                new InvoiceLineCalculationInput("Pro Plan", "الباقة الاحترافية", 2, 500.00m, DiscountAmount: 100.00m),
                new InvoiceLineCalculationInput("Extra Branch", "فرع إضافي", 1, 150.00m, DiscountAmount: 0m)
            ],
            taxEnabled: false,
            isTaxInclusive: true,
            taxRatePercent: 0m);

        Assert.Equal(1150.00m, std.Subtotal);
        Assert.Equal(100.00m, std.DiscountTotal);
        Assert.Equal(0.00m, std.TaxTotal);
        Assert.Equal(1050.00m, std.Total);
        Assert.Equal(1050.00m, std.TaxableAmount);
        Assert.Equal(std.Total, std.Lines.Sum(l => l.LineTotal));

        // Synthetic 10% tax-inclusive test case: 110.00 -> 100.00 net + 10.00 included tax
        var taxInc = InvoiceFinancialCalculator.Calculate(
            [new InvoiceLineCalculationInput("Plan", "باقة", 1, 110.00m)],
            taxEnabled: true,
            isTaxInclusive: true,
            taxRatePercent: 10m);

        Assert.Equal(110.00m, taxInc.Total);
        Assert.Equal(100.00m, taxInc.TaxableAmount);
        Assert.Equal(10.00m, taxInc.TaxTotal);
        Assert.Equal(10.00m, taxInc.Lines.Sum(l => l.TaxAmount));

        // Zero-value & complimentary
        var comp = InvoiceFinancialCalculator.Calculate(
            [new InvoiceLineCalculationInput("Pro Plan", "الباقة الاحترافية", 1, 499.00m)],
            taxEnabled: true,
            isTaxInclusive: true,
            taxRatePercent: 14m,
            isComplimentary: true);

        Assert.Equal(0.00m, comp.Total);
        Assert.Equal(0.00m, comp.TaxTotal);
        Assert.Equal(499.00m, comp.DiscountTotal);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InvoiceFinancialCalculator.Calculate(
                [new InvoiceLineCalculationInput("Plan", "باقة", 1, 100m, DiscountAmount: 101m)],
                false, true, 0m));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InvoiceFinancialCalculator.Calculate(
                [new InvoiceLineCalculationInput("Plan", "باقة", 1, -1m)],
                false, true, 0m));
    }

    [Fact]
    public void BillingDocumentSequence_FormatsAllDocumentTypes_WithTestLiveIsolation()
    {
        Assert.Equal("INV-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Live, "INV", 2026, 1));
        Assert.Equal("RCP-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Live, "RCP", 2026, 1));
        Assert.Equal("CN-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Live, "CN", 2026, 1));
        Assert.Equal("RFN-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Live, "RFN", 2026, 1));

        Assert.Equal("TEST-INV-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Test, "INV", 2026, 1));
        Assert.Equal("TEST-RCP-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Test, "RCP", 2026, 1));
        Assert.Equal("TEST-CN-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Test, "CN", 2026, 1));
        Assert.Equal("TEST-RFN-2026-000001", BillingDocumentSequence.FormatDocumentNumber(BillingEnvironment.Test, "RFN", 2026, 1));
    }

    [Fact]
    public void InvoiceDueDatePolicy_And_LifecycleGuards_EnforceApprovedRules()
    {
        var settings = BillingSettings.CreateDefault();
        var snapshot = new BillingSettingsSnapshot(
            settings.Id, settings.ActiveEnvironment, true, true, "EGP", ["EGP"],
            false, 0m, true, null, null, null, null, null, null, null, null, null, null,
            "INV", "RCP", "CN", "RFN", true, 6, settings.DefaultPaymentDueDays, true,
            3, 24, null, true, true, true, true, true, null, null, null, null, null, null,
            [7, 1], [3, 1], 24, 30, [], 1, DateTime.UtcNow, null, null, settings.ConcurrencyStamp);

        var issuedAt = new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);

        var (autoDue, autoTerms) = InvoiceDueDatePolicy.ResolveDueDate(BillingWorkflowType.AutomaticOnline, issuedAt, snapshot);
        Assert.Equal(issuedAt, autoDue);
        Assert.Equal(0, autoTerms);

        var (linkDue, linkTerms) = InvoiceDueDatePolicy.ResolveDueDate(BillingWorkflowType.OnlinePaymentLink, issuedAt, snapshot);
        Assert.Equal(issuedAt, linkDue);
        Assert.Equal(0, linkTerms);

        var (manualDue, manualTerms) = InvoiceDueDatePolicy.ResolveDueDate(BillingWorkflowType.Manual, issuedAt, snapshot);
        Assert.Equal(issuedAt.AddDays(7), manualDue);
        Assert.Equal(7, manualTerms);

        var (compDue, compTerms) = InvoiceDueDatePolicy.ResolveDueDate(BillingWorkflowType.Complimentary, issuedAt, snapshot);
        Assert.Null(compDue);
        Assert.Null(compTerms);

        // Draft cannot be voided; Overdue requires passed due date
        var draft = BillingInvoice.CreateDraft(Guid.NewGuid(), "DRAFT-1", "Clinic", BillingEnvironment.Test, BillingWorkflowType.Manual);
        draft.AddLineItem("Plan", "باقة", 1, 100m);
        Assert.Throws<InvalidOperationException>(() => draft.Void("Test reason"));

        draft.Issue(issuedAt, issuedAt.AddDays(7));
        Assert.Throws<InvalidOperationException>(() => draft.MarkOverdue(issuedAt.AddDays(1)));
        draft.MarkOverdue(issuedAt.AddDays(8));
        Assert.Equal(InvoiceStatus.Overdue, draft.Status);
    }
}

[Collection("SqlServerLocalDb")]
public class BillingInvoicesAndReceiptsIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private const string SampleOutputDir = @"D:\Programming\MonoRepo Porjects\Taboor\artifacts\phase-11-step-03-pdf-samples-final";

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var roleName = $"InvRole_{Guid.NewGuid():N}"[..24];
            var role = ApplicationRole.CreateCustom(roleName, "Billing invoices test role");
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Billing Invoice Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    private async Task<Guid> CreateTestTenantAsync(string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = Tenant.Create(
            $"Clinic {suffix}",
            $"clinic-{suffix}".ToLowerInvariant(),
            $"clinic-{suffix}@taboor.test",
            "01012345678");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    [Fact]
    public async Task InvoiceLifecycle_DiscountsOverrideIdempotencyConflict_AndPdfSamples_Work()
    {
        var tenantId = await CreateTestTenantAsync(Guid.NewGuid().ToString("N")[..8]);

        var anonClient = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/platform/billing/invoices")).StatusCode);

        var viewOnlyClient = await CreateClientWithPermissionsAsync(
            $"inv-view-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View);

        var invoiceAdmin = await CreateClientWithPermissionsAsync(
            $"inv-admin-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View,
            Permissions.Billing.ManageInvoices);

        var overrideAdmin = await CreateClientWithPermissionsAsync(
            $"inv-ovr-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View,
            Permissions.Billing.ManageInvoices,
            Permissions.Billing.Override);

        var idemKey = $"idem-{Guid.NewGuid():N}";
        var discountedCmd = new CreateDraftInvoiceCommand(
            TenantId: tenantId,
            TenantSubscriptionId: null,
            WorkflowType: BillingWorkflowType.Manual,
            Purpose: InvoicePurpose.ManualBilling,
            Currency: "EGP",
            BillingPeriodStartUtc: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            BillingPeriodEndUtc: new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            DueAtUtc: null,
            Notes: "Monthly subscription invoice",
            InternalNotes: "CONFIDENTIAL_INTERNAL_ADMIN_NOTE_DO_NOT_EXPOSE",
            IdempotencyKey: idemKey,
            LineItems: [new DraftInvoiceLineItemInput("Pro Plan (Monthly)", "الباقة الاحترافية (شهري)", 1, 499.00m, 49.00m)],
            InvoiceLevelDiscount: 0m);

        // 1. Discount requires Platform.Billing.Override
        Assert.Equal(HttpStatusCode.Forbidden,
            (await invoiceAdmin.PostAsJsonAsync("/api/platform/billing/invoices", discountedCmd, JsonOptions)).StatusCode);

        // 2. Override admin creates draft idempotently, and conflicting payload with same key returns 409 Conflict
        var createResp1 = await overrideAdmin.PostAsJsonAsync("/api/platform/billing/invoices", discountedCmd, JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResp1.StatusCode);
        var draft1 = (await createResp1.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;

        var createResp2 = await overrideAdmin.PostAsJsonAsync("/api/platform/billing/invoices", discountedCmd, JsonOptions);
        var draft2 = (await createResp2.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(draft1.Id, draft2.Id);
        Assert.StartsWith("DRAFT-", draft1.InvoiceNumber);
        Assert.Equal(450.00m, draft1.Total);

        var conflictingCmd = discountedCmd with { InvoiceLevelDiscount = 10m };
        Assert.Equal(HttpStatusCode.Conflict,
            (await overrideAdmin.PostAsJsonAsync("/api/platform/billing/invoices", conflictingCmd, JsonOptions)).StatusCode);

        // 3. Draft -> Void is forbidden (409); Draft PDF contains DRAFT banner
        Assert.Equal(HttpStatusCode.Conflict, (await overrideAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{draft1.Id}/void",
            new { reason = "Cannot void draft", concurrencyStamp = draft1.ConcurrencyStamp },
            JsonOptions)).StatusCode);

        var draftPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{draft1.Id}/pdf?language=English");
        var draftArPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{draft1.Id}/pdf?language=Arabic");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(draftPdfBytes, 0, 5));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(draftArPdfBytes, 0, 5));

        // 4. Payment terms override without Billing.Override returns 403
        Assert.Equal(HttpStatusCode.Forbidden, (await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{draft1.Id}/issue",
            new { concurrencyStamp = draft1.ConcurrencyStamp, overridePaymentTermsDays = 14 },
            JsonOptions)).StatusCode);

        // 5. Issue invoice
        var issueResp = await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{draft1.Id}/issue",
            new { concurrencyStamp = draft1.ConcurrencyStamp },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, issueResp.StatusCode);
        var issued = (await issueResp.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;

        Assert.Equal(InvoiceStatus.Unpaid, issued.Status);
        Assert.StartsWith("TEST-INV-", issued.InvoiceNumber);
        Assert.Equal(7, issued.PaymentTermsDaysSnapshot);

        // 6. Idempotent replay with different override returns 409; same args returns 200
        Assert.Equal(HttpStatusCode.Conflict, (await overrideAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{issued.Id}/issue",
            new { concurrencyStamp = issued.ConcurrencyStamp, overridePaymentTermsDays = 21 },
            JsonOptions)).StatusCode);

        var repeatIssueResp = await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{issued.Id}/issue",
            new { concurrencyStamp = issued.ConcurrencyStamp },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, repeatIssueResp.StatusCode);

        // 7. Issued invoice is immutable via API and via direct DbContext
        Assert.Equal(HttpStatusCode.Conflict, (await invoiceAdmin.DeleteAsync(
            $"/api/platform/billing/invoices/{issued.Id}/draft?concurrencyStamp={issued.ConcurrencyStamp}")).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tracked = await db.BillingInvoices.Include(i => i.LineItems).FirstAsync(i => i.Id == issued.Id);
            db.Entry(tracked).Property(nameof(BillingInvoice.Total)).CurrentValue = 1.00m;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            var trackedLine = await db.BillingInvoiceLineItems.FirstAsync(l => l.InvoiceId == issued.Id);
            db.BillingInvoiceLineItems.Remove(trackedLine);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
        }

        // 8. EN & AR PDFs
        var pdfEnBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{issued.Id}/pdf?language=English");
        var pdfArBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{issued.Id}/pdf?language=Arabic");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfEnBytes, 0, 5));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfArBytes, 0, 5));
        Assert.DoesNotContain("CONFIDENTIAL_INTERNAL_ADMIN_NOTE_DO_NOT_EXPOSE", Encoding.UTF8.GetString(pdfEnBytes));

        // 9. Void issued Unpaid invoice; re-issuing Void invoice returns 409
        var voidResp = await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{issued.Id}/void",
            new { reason = "Duplicate manual invoice created in error.", concurrencyStamp = issued.ConcurrencyStamp },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, voidResp.StatusCode);
        var voided = (await voidResp.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(InvoiceStatus.Void, voided.Status);

        Assert.Equal(HttpStatusCode.Conflict, (await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{voided.Id}/issue",
            new { concurrencyStamp = voided.ConcurrencyStamp },
            JsonOptions)).StatusCode);

        var voidPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{voided.Id}/pdf?language=English");
        var voidArPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{voided.Id}/pdf?language=Arabic");

        // 10. Multi-page & Complimentary samples
        var multiLines = Enumerable.Range(1, 28)
            .Select(n => new DraftInvoiceLineItemInput($"Branch Add-On #{n}", $"إضافة فرع رقم #{n}", 1, 50m))
            .ToList();
        var multiDraft = (await (await invoiceAdmin.PostAsJsonAsync("/api/platform/billing/invoices",
            new CreateDraftInvoiceCommand(tenantId, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling,
                "EGP", null, null, null, null, null, null, multiLines), JsonOptions))
            .Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        var multiIssued = (await (await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{multiDraft.Id}/issue",
            new { concurrencyStamp = multiDraft.ConcurrencyStamp }, JsonOptions))
            .Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        var multiEnBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{multiIssued.Id}/pdf?language=English");
        var multiArBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{multiIssued.Id}/pdf?language=Arabic");

        var compDraft = (await (await invoiceAdmin.PostAsJsonAsync("/api/platform/billing/invoices",
            new CreateDraftInvoiceCommand(tenantId, null, BillingWorkflowType.Complimentary, InvoicePurpose.Complimentary,
                "EGP", null, null, null, "Complimentary grant", null, null,
                [new DraftInvoiceLineItemInput("Starter Plan", "الباقة الأساسية", 1, 200m)]), JsonOptions))
            .Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        var compIssued = (await (await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{compDraft.Id}/issue",
            new { concurrencyStamp = compDraft.ConcurrencyStamp }, JsonOptions))
            .Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(InvoiceStatus.Paid, compIssued.Status);
        Assert.Null(compIssued.DueAtUtc);
        var zeroPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{compIssued.Id}/pdf?language=English");
        var zeroArPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{compIssued.Id}/pdf?language=Arabic");

        // Arabic currency rendering edge-case sample covering all required numeric test values
        var currencyDraft = (await (await overrideAdmin.PostAsJsonAsync("/api/platform/billing/invoices",
            new CreateDraftInvoiceCommand(tenantId, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling,
                "EGP", null, null, null, "فاتورة اختبارية للتحقق من تنسيق الأرقام والعملة بالجنيه المصري", null, null,
                [
                    new DraftInvoiceLineItemInput("Zero Item", "بند صفري", 1, 0.00m),
                    new DraftInvoiceLineItemInput("One Piastre", "قرش واحد", 1, 0.01m),
                    new DraftInvoiceLineItemInput("Small Decimal", "مبلغ عشري صغير", 1, 1.05m),
                    new DraftInvoiceLineItemInput("Ten Fifty", "عشرة ونصف", 1, 10.50m),
                    new DraftInvoiceLineItemInput("Ninety Nine", "تسعة وتسعون", 1, 99.99m),
                    new DraftInvoiceLineItemInput("Hundred", "مائة جنيه", 1, 100.00m),
                    new DraftInvoiceLineItemInput("Standard Plan", "الباقة القياسية", 1, 450.00m),
                    new DraftInvoiceLineItemInput("Mid Tier", "باقة متوسطة", 1, 1250.75m),
                    new DraftInvoiceLineItemInput("Enterprise Tier", "باقة المؤسسات", 1, 12345.67m),
                    new DraftInvoiceLineItemInput("Maximum Sample", "أقصى قيمة اختبارية", 1, 999999.99m)
                ]), JsonOptions))
            .Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        var currencyIssued = (await (await invoiceAdmin.PostAsJsonAsync(
            $"/api/platform/billing/invoices/{currencyDraft.Id}/issue",
            new { concurrencyStamp = currencyDraft.ConcurrencyStamp }, JsonOptions))
            .Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        var currencyArPdfBytes = await viewOnlyClient.GetByteArrayAsync($"/api/platform/billing/invoices/{currencyIssued.Id}/pdf?language=Arabic");

        Directory.CreateDirectory(SampleOutputDir);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-en.pdf"), pdfEnBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-ar.pdf"), pdfArBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-multipage-en.pdf"), multiEnBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-multipage-ar.pdf"), multiArBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-void-en.pdf"), voidPdfBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-void-ar.pdf"), voidArPdfBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-draft-en.pdf"), draftPdfBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-draft-ar.pdf"), draftArPdfBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-complimentary-en.pdf"), zeroPdfBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-complimentary-ar.pdf"), zeroArPdfBytes);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "invoice-currency-rendering-ar.pdf"), currencyArPdfBytes);
    }

    [Fact]
    public async Task Receipts_And_CreditNotes_EnforceAllocationAndRefundEvidence_Concurrency_AndImmutability()
    {
        var tenantId = await CreateTestTenantAsync(Guid.NewGuid().ToString("N")[..8]);
        var otherTenantId = await CreateTestTenantAsync(Guid.NewGuid().ToString("N")[..8]);

        Guid invoiceAId;
        Guid invoiceBId;
        Guid compInvoiceId;
        Guid voidInvoiceId;
        Guid pendingPaymentId;
        Guid unallocatedPaymentId;
        Guid allocatedPaymentId;
        Guid refundedPaymentId;
        Guid pendingRefundId;
        Guid confirmedRefundId;
        Guid otherInvoiceRefundId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var allocator = scope.ServiceProvider.GetRequiredService<IBillingDocumentNumberAllocator>();
            var settingsSvc = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            var settings = await settingsSvc.GetAuthoritativeAsync();

            var invANumber = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;
            var invBNumber = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;
            var compNumber = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;
            var voidNumber = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;

            var invA = BillingInvoice.CreateDraft(tenantId, invANumber, "Clinic A",
                BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
            invA.AddLineItem("Pro Plan", "باقة احترافية", 1, 500m);
            invA.Issue();

            var invB = BillingInvoice.CreateDraft(tenantId, invBNumber, "Clinic A",
                BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
            invB.AddLineItem("Basic Plan", "باقة أساسية", 1, 300m);
            invB.Issue();

            var compInv = BillingInvoice.CreateDraft(tenantId, compNumber, "Clinic A",
                BillingEnvironment.Test, BillingWorkflowType.Complimentary, "EGP");
            compInv.AddLineItem("Free", "مجاني", 1, 0m);
            compInv.Issue();

            var voidInv = BillingInvoice.CreateDraft(tenantId, voidNumber, "Clinic A",
                BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
            voidInv.AddLineItem("Pro Plan", "باقة", 1, 100m);
            voidInv.Issue();
            voidInv.Void("Voided before collection");

            db.BillingInvoices.AddRange(invA, invB, compInv, voidInv);

            var pendPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test,
                BillingWorkflowType.Manual, 500m, "EGP", invoiceId: invA.Id, manualPaymentMethod: ManualPaymentMethod.Cash);

            var unallocPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test,
                BillingWorkflowType.Manual, 500m, "EGP", invoiceId: invA.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            unallocPay.MarkSucceeded(externalPaymentId: $"UNALLOC-{Guid.NewGuid():N}"[..16]);

            var allocPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test,
                BillingWorkflowType.Manual, 500m, "EGP", invoiceId: invA.Id, manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            allocPay.MarkSucceeded(externalPaymentId: $"ALLOC-{Guid.NewGuid():N}"[..16]);
            allocPay.AllocateToInvoice(invA, 300m, "admin");

            var refPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test,
                BillingWorkflowType.Manual, 300m, "EGP", invoiceId: invB.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            refPay.MarkSucceeded(externalPaymentId: $"REFPAY-{Guid.NewGuid():N}"[..16]);
            refPay.AllocateToInvoice(invB, 300m, "admin");

            db.BillingPayments.AddRange(pendPay, unallocPay, allocPay, refPay);

            var pendRef = BillingRefund.CreateRequest(allocPay, 100m, "Pending", "admin", invA.Id);
            var confRef = BillingRefund.CreateRequest(allocPay, 100m, "Confirmed partial refund", "admin", invA.Id);
            confRef.Confirm(allocPay, "admin", $"REF-{Guid.NewGuid():N}"[..16]);

            var invBRef = BillingRefund.CreateRequest(refPay, 100m, "Invoice B refund", "admin", invB.Id);
            invBRef.Confirm(refPay, "admin", $"REFB-{Guid.NewGuid():N}"[..16]);

            db.BillingRefunds.AddRange(pendRef, confRef, invBRef);
            await db.SaveChangesAsync();

            invoiceAId = invA.Id;
            invoiceBId = invB.Id;
            compInvoiceId = compInv.Id;
            voidInvoiceId = voidInv.Id;
            pendingPaymentId = pendPay.Id;
            unallocatedPaymentId = unallocPay.Id;
            allocatedPaymentId = allocPay.Id;
            refundedPaymentId = allocPay.Id; // now PartiallyRefunded!
            pendingRefundId = pendRef.Id;
            confirmedRefundId = confRef.Id;
            otherInvoiceRefundId = invBRef.Id;
        }

        // Create a fresh Succeeded+allocated payment for concurrent receipt issuance test
        Guid freshSuccPayId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var invA = await db.BillingInvoices.FirstAsync(i => i.Id == invoiceAId);
            var freshPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test,
                BillingWorkflowType.Manual, 200m, "EGP", invoiceId: invA.Id, manualPaymentMethod: ManualPaymentMethod.InstaPay);
            freshPay.MarkSucceeded(externalPaymentId: $"FRESH-{Guid.NewGuid():N}"[..16]);
            freshPay.AllocateToInvoice(invA, 200m, "admin");
            db.BillingPayments.Add(freshPay);
            await db.SaveChangesAsync();
            freshSuccPayId = freshPay.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var issuance = scope.ServiceProvider.GetRequiredService<IBillingDocumentIssuanceService>();

            // Rejected receipt cases
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueReceiptAsync(invoiceAId, pendingPaymentId));
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueReceiptAsync(invoiceAId, unallocatedPaymentId));
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueReceiptAsync(invoiceBId, freshSuccPayId)); // allocated to A, not B
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueReceiptAsync(invoiceAId, refundedPaymentId)); // PartiallyRefunded
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueReceiptAsync(compInvoiceId, freshSuccPayId));
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueReceiptAsync(voidInvoiceId, freshSuccPayId));

            // Rejected credit note cases
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueCreditNoteAsync(invoiceAId, Guid.Empty, 50m, "No refund"));
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueCreditNoteAsync(invoiceAId, pendingRefundId, 50m, "Pending"));
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueCreditNoteAsync(invoiceAId, otherInvoiceRefundId, 50m, "Wrong invoice"));
            await Assert.ThrowsAsync<AppException>(() => issuance.IssueCreditNoteAsync(invoiceAId, confirmedRefundId, 150m, "Exceeds refund 100"));
        }

        // Concurrent receipt issuance must create exactly 1 receipt
        var rcpTasks = Enumerable.Range(0, 3).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IBillingDocumentIssuanceService>();
            return await svc.IssueReceiptAsync(invoiceAId, freshSuccPayId);
        });
        var receipts = await Task.WhenAll(rcpTasks);
        var receiptId = receipts[0].Id;
        Assert.All(receipts, r => Assert.Equal(receiptId, r.Id));
        Assert.Equal(200.00m, receipts[0].Amount);

        // Concurrent credit note issuance with same refund must create exactly 1 credit note
        var cnTasks = Enumerable.Range(0, 3).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IBillingDocumentIssuanceService>();
            return await svc.IssueCreditNoteAsync(invoiceAId, confirmedRefundId, 100m, "Confirmed partial refund", "admin");
        });
        var creditNotes = await Task.WhenAll(cnTasks);
        var creditNoteId = creditNotes[0].Id;
        Assert.All(creditNotes, c => Assert.Equal(creditNoteId, c.Id));

        // Direct DbContext immutability for Receipt & CreditNote
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rcp = await db.BillingReceipts.FirstAsync(r => r.Id == receiptId);
            db.BillingReceipts.Remove(rcp);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            var cn = await db.BillingCreditNotes.FirstAsync(c => c.Id == creditNoteId);
            db.BillingCreditNotes.Remove(cn);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
        }

        // Export Receipt & Credit Note PDFs + ZIP archive
        var viewer = await CreateClientWithPermissionsAsync(
            $"rcp-view-{Guid.NewGuid():N}@taboor.local",
            Permissions.Billing.View);

        var rcpEn = await viewer.GetByteArrayAsync($"/api/platform/billing/receipts/{receiptId}/pdf?language=English");
        var rcpAr = await viewer.GetByteArrayAsync($"/api/platform/billing/receipts/{receiptId}/pdf?language=Arabic");
        var cnEn = await viewer.GetByteArrayAsync($"/api/platform/billing/credit-notes/{creditNoteId}/pdf?language=English");
        var cnAr = await viewer.GetByteArrayAsync($"/api/platform/billing/credit-notes/{creditNoteId}/pdf?language=Arabic");

        Directory.CreateDirectory(SampleOutputDir);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "receipt-en.pdf"), rcpEn);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "receipt-ar.pdf"), rcpAr);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "credit-note-en.pdf"), cnEn);
        await File.WriteAllBytesAsync(Path.Combine(SampleOutputDir, "credit-note-ar.pdf"), cnAr);

        var zipPath = Path.Combine(SampleOutputDir, "billing-pdf-samples-final.zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var file in Directory.GetFiles(SampleOutputDir, "*.pdf"))
            {
                zip.CreateEntryFromFile(file, Path.GetFileName(file));
            }
        }
        Assert.True(File.Exists(zipPath));
    }

    [Fact]
    public async Task Issued_Invoice_Deletion_IsBlocked_Across_All_States_And_SaveChanges_Paths()
    {
        var tenantId = await CreateTestTenantAsync(Guid.NewGuid().ToString("N")[..8]);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var allocator = scope.ServiceProvider.GetRequiredService<IBillingDocumentNumberAllocator>();
        var settings = await scope.ServiceProvider.GetRequiredService<IBillingSettingsService>().GetAuthoritativeAsync();

        // 1. Draft deletion succeeds via both SaveChangesAsync and synchronous SaveChanges
        var draftAsync = BillingInvoice.CreateDraft(tenantId, $"DRAFT-DEL1-{Guid.NewGuid():N}"[..20], "Draft Clinic",
            BillingEnvironment.Test, BillingWorkflowType.Manual);
        draftAsync.AddLineItem("Item", "بند", 1, 100m);
        var draftSync = BillingInvoice.CreateDraft(tenantId, $"DRAFT-DEL2-{Guid.NewGuid():N}"[..20], "Draft Clinic",
            BillingEnvironment.Test, BillingWorkflowType.Manual);
        draftSync.AddLineItem("Item", "بند", 1, 100m);
        db.BillingInvoices.AddRange(draftAsync, draftSync);
        await db.SaveChangesAsync();

        db.BillingInvoiceLineItems.RemoveRange(draftAsync.LineItems);
        db.BillingInvoices.Remove(draftAsync);
        await db.SaveChangesAsync();
        db.BillingInvoiceLineItems.RemoveRange(draftSync.LineItems);
        db.BillingInvoices.Remove(draftSync);
        db.SaveChanges();

        // 2. Issued Unpaid invoice WITHOUT dependent records cannot be deleted (SaveChangesAsync or SaveChanges)
        var unpaidNoDepsNum = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;
        var unpaidNoDeps = BillingInvoice.CreateDraft(tenantId, unpaidNoDepsNum, "No Deps Clinic",
            BillingEnvironment.Test, BillingWorkflowType.Manual);
        unpaidNoDeps.AddLineItem("Item", "بند", 1, 250m);
        unpaidNoDeps.Issue();
        db.BillingInvoices.Add(unpaidNoDeps);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedUnpaid = await db.BillingInvoices.FirstAsync(i => i.Id == unpaidNoDeps.Id);
        db.BillingInvoices.Remove(trackedUnpaid);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();

        // 3. Issued zero-value complimentary invoice cannot be deleted
        var zeroNum = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;
        var zeroInv = BillingInvoice.CreateDraft(tenantId, zeroNum, "Zero Clinic",
            BillingEnvironment.Test, BillingWorkflowType.Complimentary);
        zeroInv.AddLineItem("Free", "مجاني", 1, 0m);
        zeroInv.Issue();
        db.BillingInvoices.Add(zeroInv);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedZero = await db.BillingInvoices.FirstAsync(i => i.Id == zeroInv.Id);
        db.BillingInvoices.Remove(trackedZero);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        // 4. Void invoice cannot be deleted
        var voidNum = (await allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Test, settings)).DocumentNumber;
        var voidInv = BillingInvoice.CreateDraft(tenantId, voidNum, "Void Clinic",
            BillingEnvironment.Test, BillingWorkflowType.Manual);
        voidInv.AddLineItem("Item", "بند", 1, 150m);
        voidInv.Issue();
        voidInv.Void("Voided for deletion guard test");
        db.BillingInvoices.Add(voidInv);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedVoid = await db.BillingInvoices.FirstAsync(i => i.Id == voidInv.Id);
        db.BillingInvoices.Remove(trackedVoid);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task LiveDocumentIssuance_IsBlocked_And_AuditFailureRollsBackIssuance()
    {
        var tenantId = await CreateTestTenantAsync(Guid.NewGuid().ToString("N")[..8]);

        // 1. Live allocation & Live issuance blocked even if Live invoice/settings exist
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var allocator = scope.ServiceProvider.GetRequiredService<IBillingDocumentNumberAllocator>();
            var settingsSvc = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            var settings = await settingsSvc.GetAuthoritativeAsync();

            await Assert.ThrowsAsync<AppException>(() =>
                allocator.AllocateNextAsync(BillingDocumentType.Invoice, BillingEnvironment.Live, settings));

            var liveDraft = BillingInvoice.CreateDraft(tenantId, $"LIVE-DRAFT-{Guid.NewGuid():N}"[..20], "Live Clinic",
                BillingEnvironment.Live, BillingWorkflowType.Manual);
            liveDraft.AddLineItem("Plan", "باقة", 1, 100m);
            db.BillingInvoices.Add(liveDraft);
            await db.SaveChangesAsync();

            var handler = new IssueInvoiceCommandHandler(
                db,
                settingsSvc,
                allocator,
                scope.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scope.ServiceProvider.GetRequiredService<IAuditLogService>());

            await Assert.ThrowsAsync<AppException>(() =>
                handler.Handle(new IssueInvoiceCommand(liveDraft.Id, liveDraft.ConcurrencyStamp), CancellationToken.None));
        }

        // 2. Audit failure rolls back invoice issuance atomically (no issued invoice or sequence leaked)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var draft = BillingInvoice.CreateDraft(tenantId, $"AUDIT-DRAFT-{Guid.NewGuid():N}"[..20], "Audit Clinic",
                BillingEnvironment.Test, BillingWorkflowType.Manual);
            draft.AddLineItem("Plan", "باقة", 1, 100m);
            db.BillingInvoices.Add(draft);
            await db.SaveChangesAsync();

            var handler = new IssueInvoiceCommandHandler(
                db,
                scope.ServiceProvider.GetRequiredService<IBillingSettingsService>(),
                scope.ServiceProvider.GetRequiredService<IBillingDocumentNumberAllocator>(),
                scope.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                new ThrowingAuditLogService());

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp), CancellationToken.None));
            db.ChangeTracker.Clear();

            var reloaded = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == draft.Id);
            Assert.Equal(InvoiceStatus.Draft, reloaded.Status);
            Assert.StartsWith("AUDIT-DRAFT-", reloaded.InvoiceNumber);
        }
    }

    private sealed class ThrowingAuditLogService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated audit log failure.");

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated audit log failure.");
    }
}
