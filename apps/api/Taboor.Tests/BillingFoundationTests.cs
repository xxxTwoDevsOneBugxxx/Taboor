using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class BillingFoundationDomainTests
{
    [Fact]
    public void BillingMoney_EnforcesPrecisionAndCurrencyInvariants()
    {
        Assert.Equal("EGP", BillingMoney.NormalizeCurrency(null));
        Assert.Equal("USD", BillingMoney.NormalizeCurrency(" usd "));
        Assert.Equal(100.56m, BillingMoney.Round(100.555m));
        Assert.Equal(0m, BillingMoney.RequireNonNegative(0m, "amount"));
        Assert.Throws<ArgumentOutOfRangeException>(() => BillingMoney.RequireNonNegative(-0.01m, "amount"));
        Assert.Throws<ArgumentOutOfRangeException>(() => BillingMoney.RequirePositive(0m, "amount"));
        Assert.Throws<ArgumentException>(() => BillingMoney.NormalizeCurrency("EG"));
        Assert.Throws<InvalidOperationException>(() => BillingMoney.EnsureSameCurrency("EGP", "USD", "invoice"));
    }

    [Fact]
    public void BillingMoney_RequirePositive_ValidatesAfterAwayFromZeroRounding_AcrossAllBoundaryInputs()
    {
        // Reject: negative, zero, and sub-half-cent inputs that round to <= 0.00
        decimal[] invalidInputs = [-1.00m, -0.005m, -0.001m, 0.00m, 0.001m, 0.004m];
        foreach (var invalid in invalidInputs)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => BillingMoney.RequirePositive(invalid, "amount"));
        }

        // Accept: half-cent rounding away from zero and positive amounts
        Assert.Equal(0.01m, BillingMoney.RequirePositive(0.005m, "amount"));
        Assert.Equal(0.01m, BillingMoney.RequirePositive(0.009m, "amount"));
        Assert.Equal(0.01m, BillingMoney.RequirePositive(0.010m, "amount"));
        Assert.Equal(1.01m, BillingMoney.RequirePositive(1.005m, "amount"));

        // Payment & PaymentAttempt reject sub-cent inputs that round to 0.00
        var tenantId = Guid.NewGuid();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillingPayment.CreatePending(tenantId, "paymob", BillingEnvironment.Test, BillingWorkflowType.Manual, 0.004m, manualPaymentMethod: ManualPaymentMethod.Cash));
        var pay = BillingPayment.CreatePending(tenantId, "paymob", BillingEnvironment.Test, BillingWorkflowType.Manual, 0.005m, manualPaymentMethod: ManualPaymentMethod.Cash);
        var validAttempt = pay.RecordAttempt(PaymentAttemptStatus.Pending);
        Assert.Equal(0.01m, validAttempt.Amount);

        // Zero-value and complimentary invoices remain supported
        var compInv = BillingInvoice.CreateDraft(tenantId, "TEST-INV-COMP-001", "Clinic",
            BillingEnvironment.Test, BillingWorkflowType.Complimentary);
        compInv.AddLineItem("Complimentary", "مجاني", 1, 0m);
        compInv.Issue();
        Assert.Equal(0m, compInv.Total);
    }

    [Fact]
    public void BillingInvoice_EnforcesDraftImmutabilityPartialPaymentsAndVoidGuards()
    {
        var tenantId = Guid.NewGuid();
        var invoice = BillingInvoice.CreateDraft(
            tenantId,
            "INV-2026-0001",
            "Clinic A",
            BillingEnvironment.Live,
            BillingWorkflowType.Manual,
            "egp",
            isTaxInclusive: true,
            taxRateSnapshot: 14m);

        invoice.AddLineItem("Pro Plan (Monthly)", "باقة احترافية (شهري)", 1, 499.005m, discountAmount: 50m, taxAmount: 55m, planId: 1);
        Assert.Equal(499.01m, invoice.Subtotal);
        Assert.Equal(50.00m, invoice.DiscountTotal);
        Assert.Equal(449.01m, invoice.Total);
        Assert.Equal(449.01m, invoice.OutstandingBalance);

        invoice.Issue();
        Assert.Equal(InvoiceStatus.Unpaid, invoice.Status);
        Assert.NotNull(invoice.IssuedAtUtc);

        // Issued invoices cannot be mutated via line items
        Assert.Throws<InvalidOperationException>(() =>
            invoice.AddLineItem("Extra", "إضافي", 1, 10m));

        // Partial payment -> Paid
        var payment1 = BillingPayment.CreatePending(
            tenantId,
            "manual",
            BillingEnvironment.Live,
            BillingWorkflowType.Manual,
            200m,
            "EGP",
            invoiceId: invoice.Id,
            manualPaymentMethod: ManualPaymentMethod.InstaPay);
        payment1.MarkSucceeded(externalPaymentId: "INSTA-001");
        payment1.AllocateToInvoice(invoice, 200m);

        Assert.Equal(InvoiceStatus.PartiallyPaid, invoice.Status);
        Assert.Equal(200m, invoice.AmountPaid);
        Assert.Equal(249.01m, invoice.OutstandingBalance);

        // Cannot void once collections exist
        Assert.Throws<InvalidOperationException>(() => invoice.Void("Mistake"));

        var payment2 = BillingPayment.CreatePending(
            tenantId,
            "manual",
            BillingEnvironment.Live,
            BillingWorkflowType.Manual,
            249.01m,
            "EGP",
            invoiceId: invoice.Id,
            manualPaymentMethod: ManualPaymentMethod.Cash);
        payment2.MarkSucceeded();
        payment2.AllocateToInvoice(invoice, 249.01m);

        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(0m, invoice.OutstandingBalance);
    }

    [Fact]
    public void BillingInvoice_ZeroPricedFreePlan_IssuesDirectlyAsPaidWithoutReceipt()
    {
        var invoice = BillingInvoice.CreateDraft(
            Guid.NewGuid(),
            "INV-FREE-0001",
            "Free Clinic",
            BillingEnvironment.Live,
            BillingWorkflowType.FreePlan,
            "EGP");

        invoice.AddLineItem("Free Tier", "الباقة المجانية", 1, 0m);
        invoice.Issue();

        Assert.Equal(0m, invoice.Total);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);

        var unpaidDraft = BillingInvoice.CreateDraft(Guid.NewGuid(), "INV-VOID-0001", "Clinic B", BillingEnvironment.Live, BillingWorkflowType.Manual);
        unpaidDraft.AddLineItem("Starter", "البداية", 1, 199m);
        unpaidDraft.Issue();
        unpaidDraft.Void("Customer canceled before payment");
        Assert.Equal(InvoiceStatus.Void, unpaidDraft.Status);
    }

    [Fact]
    public void BillingPayment_EnforcesTenantEnvironmentCurrencyAndUnknownOutcomeGuards()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var invoiceA = BillingInvoice.CreateDraft(tenantA, "INV-A-1", "Tenant A", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink, "EGP");
        invoiceA.AddLineItem("Plan", "باقة", 1, 500m);
        invoiceA.Issue();

        var unknownPayment = BillingPayment.CreatePending(tenantA, "paymob", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink, 500m, "EGP");
        unknownPayment.RecordAttempt(PaymentAttemptStatus.Unknown, "ATT-1", "TIMEOUT", "Gateway timed out");
        unknownPayment.MarkUnknown();

        Assert.Throws<InvalidOperationException>(() => unknownPayment.AllocateToInvoice(invoiceA, 500m));

        var crossTenantPayment = BillingPayment.CreatePending(tenantB, "paymob", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink, 500m, "EGP");
        crossTenantPayment.MarkSucceeded("TX-B");
        Assert.Throws<InvalidOperationException>(() => crossTenantPayment.AllocateToInvoice(invoiceA, 500m));

        var testEnvPayment = BillingPayment.CreatePending(tenantA, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink, 500m, "EGP");
        testEnvPayment.MarkSucceeded("TX-TEST");
        Assert.Throws<InvalidOperationException>(() => testEnvPayment.AllocateToInvoice(invoiceA, 500m));

        var usdPayment = BillingPayment.CreatePending(tenantA, "paymob", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink, 500m, "USD");
        usdPayment.MarkSucceeded("TX-USD");
        Assert.Throws<InvalidOperationException>(() => usdPayment.AllocateToInvoice(invoiceA, 500m));
    }

    [Fact]
    public void BillingRefundAndReceiptAndAccountCredit_EnforceFinancialInvariants()
    {
        var tenantId = Guid.NewGuid();
        var invoice = BillingInvoice.CreateDraft(tenantId, "INV-R-1", "Clinic R", BillingEnvironment.Live, BillingWorkflowType.Manual, "EGP");
        invoice.AddLineItem("Enterprise", "المؤسسات", 1, 1000m);
        invoice.Issue();

        var payment = BillingPayment.CreatePending(tenantId, "paymob", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink, 1000m, "EGP", invoiceId: invoice.Id);
        // Receipt cannot be created before payment succeeds
        Assert.Throws<InvalidOperationException>(() => BillingReceipt.Create(invoice, payment, "RCP-1", 1000m));

        payment.MarkSucceeded("PM-TX-100");
        payment.AllocateToInvoice(invoice, 1000m);
        var receipt = BillingReceipt.Create(invoice, payment, "RCP-1", 1000m);
        Assert.Equal(1000m, receipt.Amount);

        // Partial refund then remaining full refund
        var refund1 = BillingRefund.CreateRequest(payment, 400m, "Partial adjustment", "admin-1");
        refund1.MarkPending("admin-1", "REF-1");
        refund1.Confirm(payment);
        Assert.Equal(PaymentStatus.PartiallyRefunded, payment.Status);
        Assert.Equal(400m, payment.RefundedAmount);

        Assert.Throws<InvalidOperationException>(() =>
            BillingRefund.CreateRequest(payment, 600.01m, "Over-refund", "admin-1"));

        var refund2 = BillingRefund.CreateRequest(payment, 600m, "Remaining refund", "admin-1");
        refund2.Confirm(payment, "admin-1", "REF-2");
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal(1000m, payment.RefundedAmount);

        var creditNote = BillingCreditNote.Create(invoice, "CN-1", 600m, "Refund issued", refund2.Id, "admin-1");
        Assert.Equal(600m, creditNote.Amount);

        // Account credit ledger (environment-isolated)
        var creditBalance = TenantAccountCreditBalance.Create(tenantId, BillingEnvironment.Live, "EGP");
        creditBalance.Credit(250m, AccountCreditSourceType.Overpayment, "Overpayment from manual transfer", "admin-1");
        Assert.Equal(250m, creditBalance.Balance);

        var testInvoice = BillingInvoice.CreateDraft(tenantId, "INV-TEST-CR", "Clinic R", BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
        testInvoice.AddLineItem("Test", "تجربة", 1, 100m);
        testInvoice.Issue();
        Assert.Throws<InvalidOperationException>(() =>
            creditBalance.DebitForInvoice(testInvoice, 50m, "Cross-env debit", "admin-1"));

        Assert.Throws<InvalidOperationException>(() =>
            creditBalance.DebitForInvoice(300m, invoice.Id, "Exceeds balance", "admin-1"));

        creditBalance.DebitForInvoice(invoice, 150m, "Applied to invoice", "admin-1");
        Assert.Equal(100m, creditBalance.Balance);
        Assert.Equal(2, creditBalance.Entries.Count);
        Assert.All(creditBalance.Entries, e => Assert.Equal(BillingEnvironment.Live, e.Environment));
    }

    [Fact]
    public void PaymentGateway_StoresCapabilitiesWithoutSecrets_AndRejectsDisabledDefault()
    {
        var gw = PaymentGateway.Create(
            "PayMob",
            "Paymob",
            "بايموب",
            BillingEnvironment.Test,
            isEnabled: true,
            isDefault: true,
            supportsCheckout: true,
            supportsPaymentLinks: true,
            supportsWebhooks: true);

        Assert.Equal("paymob", gw.Key);
        Assert.True(gw.SupportsCheckout);
        Assert.False(gw.SupportsTokenization);

        Assert.Throws<ArgumentException>(() =>
            PaymentGateway.Create("paymob", "Paymob", "بايموب", BillingEnvironment.Live, isEnabled: false, isDefault: true));
    }
}

[Collection("SqlServerLocalDb")]
public class SqlServerBillingFoundationIntegrationTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Migration_PreservesExistingSubscriptionsWithoutFabricatingFinancialRecords()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var pending = await db.Database.GetPendingMigrationsAsync();
        Assert.Empty(pending);

        // Zero fabricated financial records after migration & seeding
        Assert.Equal(0, await db.BillingInvoices.CountAsync());
        Assert.Equal(0, await db.BillingPayments.CountAsync());
        Assert.Equal(0, await db.BillingReceipts.CountAsync());
        Assert.Equal(0, await db.BillingRefunds.CountAsync());
        Assert.Equal(0, await db.TenantAccountCreditBalances.CountAsync());
    }

    [Fact]
    public async Task SqlServer_EnforcesUniqueExternalPaymentPerGatewayAndEnvironment_AndConcurrency_AndLockHelper()
    {
        Guid tenantId;
        Guid invoiceId;
        Guid paymentId;
        Guid creditBalanceId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var tenant = Tenant.Create("Billing Test Clinic", "billing-test-clinic", "billing@clinic.test", "01012345678");
            db.Tenants.Add(tenant);

            var invoice = BillingInvoice.CreateDraft(
                tenant.Id,
                $"INV-SQL-{Guid.NewGuid():N}"[..20],
                tenant.Name,
                BillingEnvironment.Test,
                BillingWorkflowType.Manual,
                "EGP");
            invoice.AddLineItem("Pro Plan", "باقة", 1, 499m);
            invoice.Issue();
            db.BillingInvoices.Add(invoice);

            var p1 = BillingPayment.CreatePending(
                tenant.Id,
                "paymob",
                BillingEnvironment.Test,
                BillingWorkflowType.OnlinePaymentLink,
                499m,
                "EGP",
                invoiceId: invoice.Id);
            p1.MarkSucceeded(externalPaymentId: "EXT-DUP-001");
            db.BillingPayments.Add(p1);

            var balance = TenantAccountCreditBalance.Create(tenant.Id, BillingEnvironment.Live, "EGP");
            balance.Credit(100m, AccountCreditSourceType.AdminCompensation, "Goodwill", "admin");
            db.TenantAccountCreditBalances.Add(balance);

            // Separate Test credit balance for same (TenantId, Currency) must succeed
            var testBalance = TenantAccountCreditBalance.Create(tenant.Id, BillingEnvironment.Test, "EGP");
            testBalance.Credit(50m, AccountCreditSourceType.Overpayment, "Test credit", "admin");
            db.TenantAccountCreditBalances.Add(testBalance);

            await db.SaveChangesAsync();
            tenantId = tenant.Id;
            invoiceId = invoice.Id;
            paymentId = p1.Id;
            creditBalanceId = balance.Id;
        }

        // Duplicate ExternalPaymentId in same (GatewayKey, Environment) must fail
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var dup = BillingPayment.CreatePending(
                tenantId,
                "paymob",
                BillingEnvironment.Test,
                BillingWorkflowType.OnlinePaymentLink,
                499m,
                "EGP",
                invoiceId: invoiceId);
            dup.MarkSucceeded(externalPaymentId: "EXT-DUP-001");
            db.BillingPayments.Add(dup);

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Same ExternalPaymentId in Live environment IS allowed (Test vs Live isolation)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var live = BillingPayment.CreatePending(
                tenantId,
                "paymob",
                BillingEnvironment.Live,
                BillingWorkflowType.OnlinePaymentLink,
                499m,
                "EGP");
            live.MarkSucceeded(externalPaymentId: "EXT-DUP-001");
            db.BillingPayments.Add(live);
            await db.SaveChangesAsync();
        }

        // Optimistic concurrency on BillingInvoice
        using (var s1 = _factory.Services.CreateScope())
        using (var s2 = _factory.Services.CreateScope())
        {
            var db1 = s1.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var db2 = s2.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var inv1 = await db1.BillingInvoices.FirstAsync(i => i.Id == invoiceId);
            var inv2 = await db2.BillingInvoices.FirstAsync(i => i.Id == invoiceId);

            inv1.MarkOverdue();
            await db1.SaveChangesAsync();

            inv2.Void("Stale update");
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
        }

        // BillingLockHelper executes cleanly inside SQL Server transaction
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            await using var tx = await db.BeginTransactionAsync(cancellationToken: CancellationToken.None);
            await BillingLockHelper.LockInvoiceAsync(db, invoiceId, CancellationToken.None);
            await BillingLockHelper.LockPaymentAsync(db, paymentId, CancellationToken.None);
            await BillingLockHelper.LockAccountCreditBalanceAsync(db, creditBalanceId, CancellationToken.None);
            await tx.CommitAsync();
        }
    }

    [Fact]
    public async Task SqlServer_EnforcesDatabaseLevelTenantIsolation_RefundUniqueness_GatewayDefaults_AndDeleteRestrict()
    {
        Guid tenantAId;
        Guid tenantBId;
        Guid invoiceAId;
        Guid paymentAId;
        Guid paymentBId;
        Guid creditBalanceAId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tA = Tenant.Create("Tenant A", "tenant-a-iso", "a@iso.test", "01011111111");
            var tB = Tenant.Create("Tenant B", "tenant-b-iso", "b@iso.test", "01022222222");
            db.Tenants.AddRange(tA, tB);

            var invA = BillingInvoice.CreateDraft(tA.Id, $"INV-ISO-A-{Guid.NewGuid():N}"[..20], tA.Name, BillingEnvironment.Live, BillingWorkflowType.Manual, "EGP");
            invA.AddLineItem("Pro", "احترافية", 1, 500m);
            invA.Issue();
            db.BillingInvoices.Add(invA);

            var payA = BillingPayment.CreatePending(tA.Id, "paymob", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink, 500m, "EGP", invoiceId: invA.Id);
            payA.RecordAttempt(PaymentAttemptStatus.Succeeded, "ATT-A");
            payA.MarkSucceeded("PAY-A");
            db.BillingPayments.Add(payA);

            var payB = BillingPayment.CreatePending(tB.Id, "manual", BillingEnvironment.Live, BillingWorkflowType.Manual, 500m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
            payB.MarkSucceeded("PAY-B");
            db.BillingPayments.Add(payB);

            var balA = TenantAccountCreditBalance.Create(tA.Id, BillingEnvironment.Live, "EGP");
            balA.Credit(100m, AccountCreditSourceType.AdminCompensation, "Comp", "admin");
            db.TenantAccountCreditBalances.Add(balA);

            // Default gateway per environment (Test & Live allowed independently)
            var isoGwKey = $"gw-iso-{Guid.NewGuid():N}"[..16];
            db.PaymentGateways.Add(PaymentGateway.Create(isoGwKey, "Iso Gateway", "بوابة", BillingEnvironment.Test, isEnabled: true, isDefault: true));
            db.PaymentGateways.Add(PaymentGateway.Create(isoGwKey, "Iso Gateway", "بوابة", BillingEnvironment.Live, isEnabled: true, isDefault: true));

            // Refunds: same ExternalRefundId across different gateways allowed; null ExternalRefundId allowed multiple times
            var refA = BillingRefund.CreateRequest(payA, 100m, "Partial A", "admin");
            refA.MarkPending("admin", "EXT-REF-1");
            db.BillingRefunds.Add(refA);

            var refB = BillingRefund.CreateRequest(payB, 100m, "Partial B", "admin");
            refB.MarkPending("admin", "EXT-REF-1");
            db.BillingRefunds.Add(refB);

            db.BillingRefunds.Add(BillingRefund.CreateRequest(payB, 50m, "Manual null ref 1", "admin"));
            db.BillingRefunds.Add(BillingRefund.CreateRequest(payB, 50m, "Manual null ref 2", "admin"));

            await db.SaveChangesAsync();
            tenantAId = tA.Id;
            tenantBId = tB.Id;
            invoiceAId = invA.Id;
            paymentAId = payA.Id;
            paymentBId = payB.Id;
            creditBalanceAId = balA.Id;
        }

        // 1. Cross-tenant allocation bypassing domain factory must be rejected by SQL Server composite FK
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $@"INSERT INTO BillingPaymentAllocations (Id, TenantId, PaymentId, InvoiceId, Environment, Currency, AllocatedAmount, AllocatedAtUtc)
                   VALUES ({Guid.NewGuid()}, {tenantBId}, {paymentBId}, {invoiceAId}, 'Live', 'EGP', 100.00, {DateTime.UtcNow})"));
        }

        // 2. Duplicate ExternalRefundId for same (GatewayKey, Environment) must be rejected
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payA = await db.BillingPayments.FirstAsync(p => p.Id == paymentAId);
            var dupRef = BillingRefund.CreateRequest(payA, 50m, "Dup ext refund", "admin");
            dupRef.MarkPending("admin", "EXT-REF-1");
            db.BillingRefunds.Add(dupRef);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // 3. Duplicate default gateway in same Environment must be rejected by UX_PaymentGateways_Environment_Default
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.PaymentGateways.Add(PaymentGateway.Create("kashier", "Kashier", "كاشير", BillingEnvironment.Live, isEnabled: true, isDefault: true));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // 4. Duplicate (TenantId, Currency, Environment) credit balance must be rejected
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.TenantAccountCreditBalances.Add(TenantAccountCreditBalance.Create(tenantAId, BillingEnvironment.Live, "EGP"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // 5. Financial history deletion protection (Application-layer immutability + SQL Server DeleteBehavior.Restrict)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var inv = await db.BillingInvoices.FirstAsync(i => i.Id == invoiceAId);
            db.BillingInvoices.Remove(inv);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            // Bypass EF SaveChanges via ExecuteDeleteAsync to prove SQL Server DeleteBehavior.Restrict FK still rejects deletion
            await Assert.ThrowsAnyAsync<Microsoft.Data.SqlClient.SqlException>(
                () => db.BillingInvoices.Where(i => i.Id == invoiceAId).ExecuteDeleteAsync());
        }

        // 6. SQL Server check constraint CK_BillingPaymentAttempts_PositiveAmount rejects zero and negative amounts
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Assert.ThrowsAnyAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO BillingPaymentAttempts (Id, PaymentId, TenantId, AttemptNumber, Status, Currency, Amount, AttemptedAtUtc) VALUES ({Guid.NewGuid()}, {paymentAId}, {tenantAId}, 99, 'Pending', 'EGP', 0.00, {DateTime.UtcNow})"));
            await Assert.ThrowsAnyAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO BillingPaymentAttempts (Id, PaymentId, TenantId, AttemptNumber, Status, Currency, Amount, AttemptedAtUtc) VALUES ({Guid.NewGuid()}, {paymentAId}, {tenantAId}, 98, 'Pending', 'EGP', -1.00, {DateTime.UtcNow})"));
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pay = await db.BillingPayments.FirstAsync(p => p.Id == paymentAId);
            db.BillingPayments.Remove(pay);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var bal = await db.TenantAccountCreditBalances.FirstAsync(b => b.Id == creditBalanceAId);
            db.TenantAccountCreditBalances.Remove(bal);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }
}
