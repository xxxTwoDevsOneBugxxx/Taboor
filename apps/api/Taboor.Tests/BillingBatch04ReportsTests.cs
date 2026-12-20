using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Reports.Queries.GetBillingCollectionsReport;
using Taboor_Application.Features.Billing.Reports.Queries.GetBillingOverview;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class BillingBatch04ReportsTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Batch04_Reports_FilterRefundsByMethodKey_KeepingNetCollectionsAccurate()
    {
        var now = DateTime.UtcNow;
        Guid tenantId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"B04Report {suffix}", $"b04r-{suffix}", $"b04r-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;

            var dCash = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
                null, null, now.AddDays(7), "Cash invoice", null, $"b04c-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 1000m, 0m)]));
            var iCash = await sender.Send(new IssueInvoiceCommand(dCash.Id, dCash.ConcurrencyStamp));

            var dBank = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
                null, null, now.AddDays(7), "Bank invoice", null, $"b04b-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 600m, 0m)]));
            var iBank = await sender.Send(new IssueInvoiceCommand(dBank.Id, dBank.ConcurrencyStamp));

            var cashPayment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                1000m, "EGP", invoiceId: iCash.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            cashPayment.MarkSucceeded(paidAtUtc: now);

            var bankPayment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                600m, "EGP", invoiceId: iBank.Id, manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            bankPayment.MarkSucceeded(paidAtUtc: now);

            db.BillingPayments.AddRange(cashPayment, bankPayment);
            await db.SaveChangesAsync();

            var bankRefund = BillingRefund.CreateRequest(
                bankPayment, 200m, "Partial bank refund", "admin-test", invoiceId: iBank.Id);
            bankRefund.Confirm(bankPayment, "admin-test", "RF-BANK-1");
            db.BillingRefunds.Add(bankRefund);
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var fromUtc = now.AddDays(-1);
            var toUtc = now.AddDays(1);

            // Filtering by Manual:Cash must NOT include the Manual:BankTransfer refund (200 EGP).
            var cashOverview = await sender.Send(new GetBillingOverviewQuery(
                BillingEnvironment.Test, "EGP", fromUtc, toUtc, tenantId, null, "Manual:Cash"));
            Assert.Equal(1000m, cashOverview.GrossCollections);
            Assert.Equal(0m, cashOverview.RefundsTotal);
            Assert.Equal(1000m, cashOverview.NetCollections);

            var cashReport = await sender.Send(new GetBillingCollectionsReportQuery(
                BillingEnvironment.Test, "EGP", fromUtc, toUtc, tenantId, null, "Manual:Cash"));
            Assert.Equal(1000m, cashReport.GrossCollections);
            Assert.Equal(0m, cashReport.RefundsTotal);
            Assert.Equal(1000m, cashReport.NetCollections);

            // Filtering by Manual:BankTransfer MUST include the 200 EGP bank refund.
            var bankOverview = await sender.Send(new GetBillingOverviewQuery(
                BillingEnvironment.Test, "EGP", fromUtc, toUtc, tenantId, null, "Manual:BankTransfer"));
            Assert.Equal(600m, bankOverview.GrossCollections);
            Assert.Equal(200m, bankOverview.RefundsTotal);
            Assert.Equal(400m, bankOverview.NetCollections);

            var bankReport = await sender.Send(new GetBillingCollectionsReportQuery(
                BillingEnvironment.Test, "EGP", fromUtc, toUtc, tenantId, null, "Manual:BankTransfer"));
            Assert.Equal(600m, bankReport.GrossCollections);
            Assert.Equal(200m, bankReport.RefundsTotal);
            Assert.Equal(400m, bankReport.NetCollections);
        }
    }
}
