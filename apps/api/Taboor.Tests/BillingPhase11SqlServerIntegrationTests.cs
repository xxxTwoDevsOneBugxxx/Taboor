using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.Billing.Reconciliation.Commands.ResolveReconciliationDiscrepancy;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing.Paymob;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public sealed class BillingPhase11SqlServerIntegrationTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private sealed class FailingAuditLogService(IAuditLogService inner, string failOnAction) : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
        {
            if (string.Equals(entry.Action, failOnAction, StringComparison.Ordinal))
                throw new InvalidOperationException($"Simulated SQL Server audit failure for '{entry.Action}'.");
            return inner.WriteAsync(entry, saveChanges, ct);
        }

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default) =>
            inner.WriteViewIfAbsentAsync(entry, ct);
    }

    private async Task<(Guid TenantId, Guid InvoiceId, string IntegrationId, string HmacSecret)> SeedTenantInvoiceAndPaymobAsync(
        decimal amount = 100.00m)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        const string integrationId = "6052506";
        const string hmacSecret = "p11_sql_hmac_secret";

        var gw = await db.PaymentGateways.FirstAsync(
            g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gw.SetEnabled(true, isDefault: true);
        gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "1255704", integrationId, "1096362", null, "card");

        var cred = await db.PaymentGatewayCredentials
            .FirstOrDefaultAsync(c => c.PaymentGatewayId == gw.Id && c.Environment == BillingEnvironment.Test);
        if (cred is null)
        {
            cred = PaymentGatewayCredential.Create(gw.Id, BillingEnvironment.Test);
            db.PaymentGatewayCredentials.Add(cred);
        }
        cred.ApplySecretUpdates(
            protector.Protect("p11_sql_api_key"), "_key", false,
            null, null, false,
            protector.Protect(hmacSecret), "cret", false,
            "p11-sql-test");

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"P11SQL {suffix}", $"p11sql-{suffix}", $"p11sql-{suffix}@taboor.test", "01012345678");
        tenant.Activate();
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
            null, null, DateTime.UtcNow.AddDays(7), "P11 SQL Test", null, $"inv-{suffix}",
            [new DraftInvoiceLineItemInput("P11 Test", "اختبار", 1, amount, 0m)]));
        var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

        return (tenant.Id, inv.Id, integrationId, hmacSecret);
    }

    private static string SignWebhook(string rawJson, string hmacSecret)
    {
        using var doc = JsonDocument.Parse(rawJson);
        var concat = PaymobHmacVerifier.BuildTransactionConcatenatedString(doc.RootElement.GetProperty("obj"));
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(hmacSecret));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(concat)));
    }

    [Fact]
    public async Task P11_01_SqlServer_LatePaymobSuccessAfterManualSettlement_AndConcurrentSettlement()
    {
        var (tenantId, invoiceId, integrationId, _) = await SeedTenantInvoiceAndPaymobAsync(100.00m);

        Guid paymobPaymentId;
        var extOrderId = Random.Shared.Next(100000, 999999).ToString();
        var extPaymentId = Random.Shared.Next(100000, 999999).ToString();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = BillingPayment.CreatePending(
                tenantId, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                100.00m, "EGP", invoiceId: invoiceId);
            p.SetExternalReferences(externalOrderId: extOrderId);
            db.BillingPayments.Add(p);
            await db.SaveChangesAsync();
            paymobPaymentId = p.Id;
        }

        // Fire manual full settlement and Paymob full confirmation concurrently on independent SQL Server scopes
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var manualTask = Task.Run(async () =>
        {
            await barrier.Task;
            using var sc = _factory.Services.CreateScope();
            var sender = sc.ServiceProvider.GetRequiredService<ISender>();
            try
            {
                await sender.Send(new RecordManualPaymentCommand(
                    invoiceId, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "SQL-CASH-1", IdempotencyKey: $"man-{Guid.NewGuid():N}"));
                return "manual-ok";
            }
            catch (AppException ex) when (ex.ErrorType == ErrorType.Conflict)
            {
                return "manual-conflict";
            }
        });

        var paymobTask = Task.Run(async () =>
        {
            await barrier.Task;
            using var sc = _factory.Services.CreateScope();
            var processor = sc.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var res = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                PaymentId: paymobPaymentId,
                ExternalPaymentId: extPaymentId,
                ExternalOrderId: extOrderId,
                VerifiedAmount: 100.00m,
                VerifiedCurrency: "EGP",
                Source: "PaymobWebhook",
                VerifiedMerchantOrderId: paymobPaymentId.ToString("N"),
                VerifiedEnvironment: BillingEnvironment.Test,
                VerifiedIntegrationId: integrationId,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded));
            return res.Status == PaymentStatus.Succeeded ? "paymob-succeeded" : res.Status.ToString();
        });

        barrier.SetResult();
        var outcomes = await Task.WhenAll(manualTask, paymobTask);
        Assert.Equal("paymob-succeeded", outcomes[1]);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var inv = await verifyDb.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(InvoiceStatus.Paid, inv.Status);
        Assert.Equal(100.00m, inv.AmountPaid);
        Assert.Equal(0.00m, inv.OutstandingBalance);

        var totalAllocated = await verifyDb.BillingPaymentAllocations.AsNoTracking()
            .Where(a => a.InvoiceId == invoiceId)
            .SumAsync(a => (decimal?)a.AllocatedAmount) ?? 0m;
        Assert.Equal(100.00m, totalAllocated);

        // If manual also won before Paymob, verify Paymob was preserved as Succeeded with an open excess discrepancy
        if (outcomes[0] == "manual-ok")
        {
            var discs = await verifyDb.ReconciliationDiscrepancies.AsNoTracking()
                .Where(d => d.PaymentId == paymobPaymentId && d.Status == ReconciliationDiscrepancyStatus.Open)
                .ToListAsync();
            Assert.Single(discs);
            var credit = await verifyDb.TenantAccountCreditLedgerEntries.AsNoTracking()
                .SingleAsync(e => e.ReferenceType == nameof(BillingPayment) && e.ReferenceId == paymobPaymentId);
            Assert.Equal(100m, credit.AmountDelta);
            Assert.Equal(AccountCreditSourceType.Overpayment, credit.SourceType);
        }
    }

    [Fact]
    public async Task P11_02_SqlServer_ConcurrentIdempotencyKey_AllowsIdentical_RejectsConflicting()
    {
        var (tenantId, invAId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100.00m);
        Guid invBId;
        using (var sc = _factory.Services.CreateScope())
        {
            var sender = sc.ServiceProvider.GetRequiredService<ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var draftB = await sender.Send(new CreateDraftInvoiceCommand(
                tenantId, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "P11 SQL Test B", null, $"inv-b-{suffix}",
                [new DraftInvoiceLineItemInput("P11 Test B", "اختبار ب", 1, 100.00m, 0m)]));
            var issuedInvB = await sender.Send(new IssueInvoiceCommand(draftB.Id, draftB.ConcurrencyStamp));
            invBId = issuedInvB.Id;
        }
        var sharedKey = $"sql-idem-{Guid.NewGuid():N}";

        // Concurrent identical requests -> single persisted payment
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var identicalTasks = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            await barrier.Task;
            using var sc = _factory.Services.CreateScope();
            var sender = sc.ServiceProvider.GetRequiredService<ISender>();
            return await sender.Send(new RecordManualPaymentCommand(
                invAId, 50.00m, ManualPaymentMethod.Cash, ExternalReference: "SQL-IDEM", Notes: "same", IdempotencyKey: sharedKey));
        })).ToArray();
        barrier.SetResult();
        var results = await Task.WhenAll(identicalTasks);
        Assert.Equal(results[0].Id, results[1].Id);

        // Conflicting reuse on the same tenant across invoice, amount, and method -> HTTP 409 Conflict
        using (var sc = _factory.Services.CreateScope())
        {
            var sender = sc.ServiceProvider.GetRequiredService<ISender>();
            var exInv = await Assert.ThrowsAsync<AppException>(() => sender.Send(new RecordManualPaymentCommand(
                invBId, 50.00m, ManualPaymentMethod.Cash, ExternalReference: "SQL-IDEM-B", Notes: "same", IdempotencyKey: sharedKey)));
            Assert.Equal(ErrorType.Conflict, exInv.ErrorType);

            var exAmt = await Assert.ThrowsAsync<AppException>(() => sender.Send(new RecordManualPaymentCommand(
                invAId, 40.00m, ManualPaymentMethod.Cash, ExternalReference: "SQL-IDEM-C", Notes: "same", IdempotencyKey: sharedKey)));
            Assert.Equal(ErrorType.Conflict, exAmt.ErrorType);

            var exMethod = await Assert.ThrowsAsync<AppException>(() => sender.Send(new RecordManualPaymentCommand(
                invAId, 50.00m, ManualPaymentMethod.BankTransfer, ExternalReference: "SQL-IDEM-D", Notes: "same", IdempotencyKey: sharedKey)));
            Assert.Equal(ErrorType.Conflict, exMethod.ErrorType);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await verifyDb.BillingPayments.AsNoTracking().CountAsync(p => p.IdempotencyKey == sharedKey));
        var invB = await verifyDb.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invBId);
        Assert.Equal(InvoiceStatus.Unpaid, invB.Status);
    }

    [Fact]
    public async Task P11_03_SqlServer_AuditFailureRollsBackAtomically_AndRetryPersistsOnce()
    {
        var (_, invId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100.00m);
        var key = $"sql-audit-{Guid.NewGuid():N}";

        // Inject failure on BillingManualPaymentRecorded audit inside a real SQL Server transaction
        using (var failScope = _factory.Services.CreateScope())
        {
            var db = failScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var settings = failScope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            var proof = failScope.ServiceProvider.GetRequiredService<IBillingProofStorage>();
            var user = failScope.ServiceProvider.GetRequiredService<ICurrentUserService>();
            var sender = failScope.ServiceProvider.GetRequiredService<ISender>();
            var docs = failScope.ServiceProvider.GetRequiredService<IBillingDocumentIssuanceService>();
            var failingAudit = new FailingAuditLogService(
                failScope.ServiceProvider.GetRequiredService<IAuditLogService>(),
                HistoryEventKeys.BillingManualPaymentRecorded);
            var confirmation = new Taboor_Infrastructure.Services.Billing.PaymentConfirmationProcessor(db, docs, failingAudit);
            var handler = new RecordManualPaymentCommandHandler(db, settings, confirmation, proof, user, failingAudit, sender);

            await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
                new RecordManualPaymentCommand(invId, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "AUDIT-ROLLBACK", IdempotencyKey: key),
                CancellationToken.None));
        }

        // Fresh scope confirms complete SQL Server rollback
        using (var checkScope = _factory.Services.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(0, await db.BillingPayments.AsNoTracking().CountAsync(p => p.InvoiceId == invId));
            Assert.Equal(0, await db.BillingPaymentAllocations.AsNoTracking().CountAsync(a => a.InvoiceId == invId));
            var inv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invId);
            Assert.Equal(InvoiceStatus.Unpaid, inv.Status);
        }

        // Retry after recovery succeeds in a fresh scope with exactly-once audit events
        Guid paymentId;
        using (var okScope = _factory.Services.CreateScope())
        {
            var sender = okScope.ServiceProvider.GetRequiredService<ISender>();
            var ok = await sender.Send(new RecordManualPaymentCommand(
                invId, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "AUDIT-ROLLBACK", IdempotencyKey: key));
            paymentId = ok.Id;

            var replay = await sender.Send(new RecordManualPaymentCommand(
                invId, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "AUDIT-ROLLBACK", IdempotencyKey: key));
            Assert.Equal(paymentId, replay.Id);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                a.Action == HistoryEventKeys.BillingManualPaymentRecorded && a.EntityId == paymentId.ToString()));
            Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                a.Action == HistoryEventKeys.BillingPaymentConfirmed && a.EntityId == paymentId.ToString()));
        }
    }

    [Fact]
    public async Task P11_04_SqlServer_ConcurrentIdenticalConflictingWebhooks_AuditExactlyOnce()
    {
        var (tenantId, invoiceId, integrationId, hmacSecret) = await SeedTenantInvoiceAndPaymobAsync(100.00m);
        var extOrderId = Random.Shared.Next(100000, 999999).ToString();
        var extTxId = Random.Shared.Next(100000, 999999).ToString();
        Guid paymentId;

        using (var sc = _factory.Services.CreateScope())
        {
            var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = BillingPayment.CreatePending(
                tenantId, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                100.00m, "EGP", invoiceId: invoiceId);
            p.SetExternalReferences(externalOrderId: extOrderId);
            db.BillingPayments.Add(p);
            await db.SaveChangesAsync();
            paymentId = p.Id;
        }

        string Payload(int amountCents) => $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": {{extTxId}},
            "pending": false,
            "amount_cents": {{amountCents}},
            "success": true,
            "is_auth": false,
            "is_capture": false,
            "is_standalone_payment": true,
            "is_voided": false,
            "is_refunded": false,
            "is_3d_secure": true,
            "is_live": false,
            "integration_id": {{integrationId}},
            "has_parent_transaction": false,
            "order": { "id": {{extOrderId}}, "merchant_order_id": "{{paymentId:N}}" },
            "created_at": "2026-12-30T12:00:00.000000",
            "currency": "EGP",
            "error_occured": false,
            "owner": 1255704,
            "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;

        var originalJson = Payload(10000);
        using (var sc = _factory.Services.CreateScope())
        {
            var wh = sc.ServiceProvider.GetRequiredService<IPaymobWebhookProcessor>();
            var res = await wh.ProcessAsync(originalJson, SignWebhook(originalJson, hmacSecret));
            Assert.Equal("Processed", res.Status);
        }

        var conflictJson = Payload(25000);
        var conflictSig = SignWebhook(conflictJson, hmacSecret);

        string originalHash;
        using (var sc = _factory.Services.CreateScope())
        {
            var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            originalHash = (await db.WebhookEventLogs.AsNoTracking()
                .SingleAsync(w => w.ExternalTransactionId == extTxId)).PayloadHash;
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER [TR_P11_ConflictAuditFailure] ON [AuditLogs] AFTER INSERT AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM inserted WHERE [Action] = 'billing.webhook_payload_conflict')
                        THROW 51099, 'P11 conflict audit insert failure', 1;
                END
                """);
        }
        try
        {
            using var sc = _factory.Services.CreateScope();
            var wh = sc.ServiceProvider.GetRequiredService<IPaymobWebhookProcessor>();
            var ex = await Assert.ThrowsAsync<AppException>(() => wh.ProcessAsync(conflictJson, conflictSig));
            Assert.Equal(ErrorType.Conflict, ex.ErrorType);
        }
        finally
        {
            using var sc = _factory.Services.CreateScope();
            var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER IF EXISTS [TR_P11_ConflictAuditFailure]");
        }

        // Fire 4 simultaneous identical conflicting webhook deliveries on independent SQL Server scopes
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var conflictTasks = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            await barrier.Task;
            using var sc = _factory.Services.CreateScope();
            var wh = sc.ServiceProvider.GetRequiredService<IPaymobWebhookProcessor>();
            var ex = await Assert.ThrowsAsync<AppException>(() => wh.ProcessAsync(conflictJson, conflictSig));
            Assert.Equal(ErrorType.Conflict, ex.ErrorType);
        })).ToArray();
        barrier.SetResult();
        await Task.WhenAll(conflictTasks);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var eventLog = await verifyDb.WebhookEventLogs.AsNoTracking()
            .SingleAsync(w => w.ExternalTransactionId == extTxId);
        Assert.Equal(originalHash, eventLog.PayloadHash);
        Assert.Equal(WebhookProcessingStatus.Processed, eventLog.Status);
        Assert.Equal(PaymentStatus.Succeeded,
            (await verifyDb.BillingPayments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
        Assert.Equal(1, await verifyDb.BillingPaymentAllocations.AsNoTracking().CountAsync(a => a.PaymentId == paymentId));
        Assert.Equal(1, await verifyDb.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));

        var conflictAudits = await verifyDb.AuditLogs.AsNoTracking()
            .Where(a => a.Action == "billing.webhook_payload_conflict"
                && a.EntityType == "WebhookEventLog"
                && a.EntityId.StartsWith($"{eventLog.Id}:"))
            .ToListAsync();
        Assert.Single(conflictAudits);

        using (var sc = _factory.Services.CreateScope())
        {
            var wh = sc.ServiceProvider.GetRequiredService<IPaymobWebhookProcessor>();
            await Assert.ThrowsAsync<AppException>(() => wh.ProcessAsync(conflictJson, conflictSig));
            var other = Payload(30000);
            await Assert.ThrowsAsync<AppException>(() => wh.ProcessAsync(other, SignWebhook(other, hmacSecret)));
        }
        using (var sc = _factory.Services.CreateScope())
        {
            var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                a.Action == "billing.webhook_payload_conflict" && a.EntityId.StartsWith($"{eventLog.Id}:")));
        }
    }

    [Fact]
    public async Task P11_01_SqlServer_ManualFirst_LateSuccessCreditsExcess_AndRequiresMatchingDisposition()
    {
        var (tenantId, invoiceId, integrationId, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        var externalOrderId = Random.Shared.NextInt64(1, long.MaxValue).ToString();
        var externalPaymentId = Random.Shared.NextInt64(1, long.MaxValue).ToString();
        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payment = BillingPayment.CreatePending(tenantId, "paymob", BillingEnvironment.Test,
                BillingWorkflowType.OnlinePaymentLink, 100m, "EGP", invoiceId: invoiceId);
            payment.SetExternalReferences(externalOrderId: externalOrderId);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        Guid manualPaymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var manual = await sender.Send(new RecordManualPaymentCommand(
                invoiceId, 100m, ManualPaymentMethod.Cash,
                ExternalReference: $"cash-{Guid.NewGuid():N}", IdempotencyKey: $"manual-{Guid.NewGuid():N}"));
            Assert.Equal(PaymentStatus.Succeeded, manual.Status);
            manualPaymentId = manual.Id;
        }

        PaymentConfirmationRequest evidence = new(
            PaymentId: paymentId, ExternalPaymentId: externalPaymentId,
            ExternalOrderId: externalOrderId, VerifiedAmount: 100m,
            VerifiedCurrency: "EGP", Source: "PaymobWebhook",
            VerifiedMerchantOrderId: paymentId.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: integrationId,
            VerifiedOutcome: PaymentAttemptStatus.Succeeded);
        using (var scope = _factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            Assert.Equal(PaymentStatus.Succeeded, (await processor.ConfirmPaymentAsync(evidence)).Status);
        }

        Guid discrepancyId;
        Guid creditId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var invoice = await db.BillingInvoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId);
            var payment = await db.BillingPayments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
            Assert.Equal(InvoiceStatus.Paid, invoice.Status);
            Assert.Equal(100m, invoice.AmountPaid);
            Assert.Equal(0m, invoice.OutstandingBalance);
            Assert.Equal(PaymentStatus.Succeeded, payment.Status);
            Assert.Equal(0, await db.BillingPaymentAllocations.AsNoTracking().CountAsync(a => a.PaymentId == paymentId));
            Assert.Equal(0, await db.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));
            var credit = await db.TenantAccountCreditLedgerEntries.AsNoTracking()
                .SingleAsync(e => e.ReferenceType == nameof(BillingPayment) && e.ReferenceId == paymentId);
            creditId = credit.Id;
            Assert.Equal(100m, credit.AmountDelta);
            Assert.Equal(AccountCreditSourceType.Overpayment, credit.SourceType);
            Assert.Equal(tenantId, credit.TenantId);
            Assert.Equal(BillingEnvironment.Test, credit.Environment);
            Assert.Equal("EGP", credit.Currency);
            Assert.Equal(100m, (await db.TenantAccountCreditBalances.AsNoTracking()
                .SingleAsync(b => b.Id == credit.AccountCreditBalanceId)).Balance);
            discrepancyId = (await db.ReconciliationDiscrepancies.AsNoTracking()
                .SingleAsync(d => d.PaymentId == paymentId)).Id;
        }

        Guid unrelatedCreditId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var balance = await db.TenantAccountCreditBalances.SingleAsync(b => b.TenantId == tenantId
                && b.Environment == BillingEnvironment.Test && b.Currency == "EGP");
            var unrelatedCredit = balance.Credit(100m, AccountCreditSourceType.Overpayment,
                "Separate confirmed payment", null, nameof(BillingPayment), manualPaymentId);
            db.TenantAccountCreditLedgerEntries.Add(unrelatedCredit);
            await db.SaveChangesAsync();
            unrelatedCreditId = unrelatedCredit.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var wrong = await Assert.ThrowsAsync<AppException>(() => sender.Send(
                new ResolveReconciliationDiscrepancyCommand(discrepancyId, false, "wrong credit", Guid.NewGuid())));
            Assert.Equal(ErrorType.Conflict, wrong.ErrorType);
            var differentPayment = await Assert.ThrowsAsync<AppException>(() => sender.Send(
                new ResolveReconciliationDiscrepancyCommand(discrepancyId, false, "different payment credit", unrelatedCreditId)));
            Assert.Equal(ErrorType.Conflict, differentPayment.ErrorType);
            var dismiss = await Assert.ThrowsAsync<AppException>(() => sender.Send(
                new ResolveReconciliationDiscrepancyCommand(discrepancyId, true, "dismiss without proof", creditId)));
            Assert.Equal(ErrorType.Conflict, dismiss.ErrorType);
            var resolved = await sender.Send(new ResolveReconciliationDiscrepancyCommand(
                discrepancyId, false, "Verified full credit entry", creditId));
            Assert.Equal(ReconciliationDiscrepancyStatus.Resolved, resolved.Status);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            Assert.True((await processor.ConfirmPaymentAsync(evidence)).AlreadyConfirmed);
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.TenantAccountCreditLedgerEntries.AsNoTracking()
                .CountAsync(e => e.ReferenceType == nameof(BillingPayment) && e.ReferenceId == paymentId));
            Assert.Equal(1, await db.ReconciliationDiscrepancies.AsNoTracking()
                .CountAsync(d => d.PaymentId == paymentId));
            Assert.Equal(0, await db.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));
        }
    }

    private sealed class CriticalSectionBarrierInterceptor(int expectedParticipants, string commandSubstring)
        : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entered;
        public int EnteredCount => Volatile.Read(ref _entered);

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(commandSubstring, StringComparison.OrdinalIgnoreCase))
            {
                var count = Interlocked.Increment(ref _entered);
                if (count >= expectedParticipants)
                    _released.TrySetResult();
                if (count <= expectedParticipants)
                    await _released.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task P11_01_SqlServer_PartialManualSettlement_ConcurrentCallbacksCreditOnlyExcessOnce()
    {
        var (tenantId, invoiceId, integrationId, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        var externalOrderId = Random.Shared.NextInt64(1, long.MaxValue).ToString();
        var externalPaymentId = Random.Shared.NextInt64(1, long.MaxValue).ToString();
        Guid paymentId;
        string connectionString;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            connectionString = db.Database.GetConnectionString()!;
            var payment = BillingPayment.CreatePending(tenantId, "paymob", BillingEnvironment.Test,
                BillingWorkflowType.OnlinePaymentLink, 100m, "EGP", invoiceId: invoiceId);
            payment.SetExternalReferences(externalOrderId: externalOrderId);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var manual = await sender.Send(new RecordManualPaymentCommand(
                invoiceId, 40m, ManualPaymentMethod.Cash, ExternalReference: "partial-manual",
                IdempotencyKey: $"partial-{Guid.NewGuid():N}"));
            Assert.Equal(PaymentStatus.Succeeded, manual.Status);
        }

        var evidence = new PaymentConfirmationRequest(
            PaymentId: paymentId, ExternalPaymentId: externalPaymentId,
            ExternalOrderId: externalOrderId, VerifiedAmount: 100m,
            VerifiedCurrency: "EGP", Source: "PaymobWebhook",
            VerifiedMerchantOrderId: paymentId.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: integrationId,
            VerifiedOutcome: PaymentAttemptStatus.Succeeded);

        // Synchronize both independent SQL Server sessions right at the tenant-lock SQL statement
        // inside PaymentConfirmationProcessor.ConfirmPaymentAsync to guarantee real overlap.
        var barrier = new CriticalSectionBarrierInterceptor(expectedParticipants: 2, "FROM [Tenants] AS [t]");
        var callbacks = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(connectionString)
                .AddInterceptors(barrier)
                .Options;
            await using var contendedDb = new ApplicationDbContext(options);
            var audit = new Taboor_Infrastructure.Services.AuditLogService(
                contendedDb,
                scope.ServiceProvider.GetRequiredService<ICurrentUserService>());
            var docs = new Taboor_Infrastructure.Services.Billing.BillingDocumentIssuanceService(
                contendedDb,
                scope.ServiceProvider.GetRequiredService<IBillingSettingsService>(),
                scope.ServiceProvider.GetRequiredService<IBillingDocumentNumberAllocator>(),
                audit);
            var processor = new Taboor_Infrastructure.Services.Billing.PaymentConfirmationProcessor(
                contendedDb, docs, audit);
            return await processor.ConfirmPaymentAsync(evidence);
        })).ToArray();
        var results = await Task.WhenAll(callbacks);
        Assert.Equal(2, barrier.EnteredCount);
        Assert.All(results, result => Assert.Equal(PaymentStatus.Succeeded, result.Status));
        Assert.Single(results, result => !result.AlreadyConfirmed);
        Assert.Single(results, result => result.AlreadyConfirmed);

        using var verifyScope = _factory.Services.CreateScope();
        var dbVerify = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var invoice = await dbVerify.BillingInvoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(100m, invoice.AmountPaid);
        Assert.Equal(0m, invoice.OutstandingBalance);
        Assert.Equal(60m, (await dbVerify.BillingPaymentAllocations.AsNoTracking()
            .SingleAsync(a => a.PaymentId == paymentId)).AllocatedAmount);
        Assert.Equal(1, await dbVerify.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));
        var credit = await dbVerify.TenantAccountCreditLedgerEntries.AsNoTracking()
            .SingleAsync(e => e.ReferenceType == nameof(BillingPayment) && e.ReferenceId == paymentId);
        Assert.Equal(40m, credit.AmountDelta);
        Assert.Equal(40m, (await dbVerify.TenantAccountCreditBalances.AsNoTracking()
            .SingleAsync(b => b.Id == credit.AccountCreditBalanceId)).Balance);
        Assert.Single(await dbVerify.ReconciliationDiscrepancies.AsNoTracking()
            .Where(d => d.PaymentId == paymentId).ToListAsync());
    }

    [Fact]
    public async Task P11_02_SqlServer_LegacyNullFingerprint_FailsClosedOnUnverifiableOrChangedFields()
    {
        var (tenantId, invoiceId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        Guid otherInvoiceId;
        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenantId, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Legacy alternate invoice", null,
                $"legacy-alt-{Guid.NewGuid():N}",
                [new DraftInvoiceLineItemInput("Legacy alternate", "فاتورة بديلة", 1, 100m, 0m)]));
            otherInvoiceId = (await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp))).Id;
        }
        var paidAt = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        var key = $"legacy-{Guid.NewGuid():N}";
        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payment = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test,
                BillingWorkflowType.Manual, 100m, "EGP", "LEGACY-REF", invoiceId,
                manualPaymentMethod: ManualPaymentMethod.Cash, idempotencyKey: key,
                notes: "original", requestFingerprint: null);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                paymentId, ExternalPaymentId: "LEGACY-REF", VerifiedAmount: 100m,
                VerifiedCurrency: "EGP", PaidAtUtc: paidAt, Source: "Manual:Cash"));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            RecordManualPaymentCommand Original() => new(invoiceId, 100m, ManualPaymentMethod.Cash,
                paidAt, "LEGACY-REF", "original", key);
            Assert.Equal(paymentId, (await sender.Send(Original())).Id);
            var otherInvoice = await Assert.ThrowsAsync<AppException>(() => sender.Send(
                Original() with { InvoiceId = otherInvoiceId }));
            Assert.Equal(ErrorType.Conflict, otherInvoice.ErrorType);
            var conflicts = new[]
            {
                Original() with { Amount = 90m },
                Original() with { Method = ManualPaymentMethod.BankTransfer },
                Original() with { ExternalReference = "DIFFERENT" },
                Original() with { Notes = "different" },
                Original() with { PaidAtUtc = paidAt.AddMinutes(1) },
                Original() with { PaidAtUtc = null },
                Original() with { Proof = new ManualPaymentProofInput("proof.png", "image/png", new MemoryStream()) }
            };
            foreach (var changed in conflicts)
            {
                var ex = await Assert.ThrowsAsync<AppException>(() => sender.Send(changed));
                Assert.Equal(ErrorType.Conflict, ex.ErrorType);
            }
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.BillingPayments.AsNoTracking().CountAsync(p => p.IdempotencyKey == key));
            Assert.Equal(1, await db.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));
        }
    }

    [Fact]
    public async Task P11_01_SqlServer_CrossCurrencyPaymentInvoiceBindingIsRejectedByDatabase()
    {
        var (tenantId, invoiceId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payment = BillingPayment.CreatePending(tenantId, "paymob", BillingEnvironment.Test,
                BillingWorkflowType.OnlinePaymentLink, 100m, "USD", invoiceId: invoiceId);
            db.BillingPayments.Add(payment);
            paymentId = payment.Id;
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Contains("FK_BillingPayments_BillingInvoices_InvoiceId_TenantId_Environment_Currency",
                error.GetBaseException().Message);
        }
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await verifyDb.BillingPayments.AsNoTracking().CountAsync(p => p.Id == paymentId));
        Assert.Equal(0, await verifyDb.BillingPaymentAllocations.AsNoTracking().CountAsync(a => a.PaymentId == paymentId));
        Assert.Equal(0, await verifyDb.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));
        Assert.Equal(0, await verifyDb.TenantAccountCreditLedgerEntries.AsNoTracking()
            .CountAsync(e => e.ReferenceType == nameof(BillingPayment) && e.ReferenceId == paymentId));
    }

    [Fact]
    public async Task P11_02_SqlServer_ProofIdentityIsBoundToIdempotencyKey()
    {
        var (_, invoiceId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        var key = $"proof-{Guid.NewGuid():N}";
        static ManualPaymentProofInput Proof(byte suffix, string fileName = "receipt.png") =>
            new(fileName, "image/png", new MemoryStream(
                [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, suffix]));

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            RecordManualPaymentCommand Request(ManualPaymentProofInput proof) =>
                new(invoiceId, 100m, ManualPaymentMethod.Cash, ExternalReference: "PROOF-REF",
                    IdempotencyKey: key, Proof: proof);
            var first = await sender.Send(Request(Proof(1)));
            Assert.Equal(first.Id, (await sender.Send(Request(Proof(1)))).Id);
            foreach (var changed in new[] { Proof(2), Proof(1, "other.png") })
            {
                var ex = await Assert.ThrowsAsync<AppException>(() => sender.Send(Request(changed)));
                Assert.Equal(ErrorType.Conflict, ex.ErrorType);
            }
        }

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.BillingPayments.AsNoTracking().CountAsync(p => p.IdempotencyKey == key));
    }

    [Fact]
    public async Task P11_03_SqlServer_ActualAuditInsertTriggerFailure_RollsBackFinancialState()
    {
        var (_, invoiceId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        var key = $"audit-trigger-{Guid.NewGuid():N}";
        const string triggerName = "TR_P11_ManualAuditFailure";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync($"""
                CREATE TRIGGER [{triggerName}] ON [AuditLogs] AFTER INSERT AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM inserted WHERE [Action] = 'billing.manual_payment_recorded')
                        THROW 51099, 'P11 manual audit insert failure', 1;
                END
                """);
        }

        try
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                var error = await Assert.ThrowsAnyAsync<Exception>(() => sender.Send(
                    new RecordManualPaymentCommand(invoiceId, 100m, ManualPaymentMethod.Cash,
                        ExternalReference: "SQL-AUDIT-TRIGGER", IdempotencyKey: key)));
                Assert.Equal(51099, Assert.IsType<SqlException>(error.GetBaseException()).Number);
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.Equal(0, await db.BillingPayments.AsNoTracking().CountAsync(p => p.InvoiceId == invoiceId));
                Assert.Equal(0, await db.BillingPaymentAllocations.AsNoTracking().CountAsync(a => a.InvoiceId == invoiceId));
                Assert.Equal(0, await db.BillingReceipts.AsNoTracking().CountAsync(r => r.InvoiceId == invoiceId));
                Assert.Equal(0, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                    a.Action == HistoryEventKeys.BillingManualPaymentRecorded));
                Assert.Equal(InvoiceStatus.Unpaid,
                    (await db.BillingInvoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId)).Status);
            }
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync($"DROP TRIGGER IF EXISTS [{triggerName}]");
        }

        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var request = new RecordManualPaymentCommand(invoiceId, 100m, ManualPaymentMethod.Cash,
                ExternalReference: "SQL-AUDIT-TRIGGER", IdempotencyKey: key);
            paymentId = (await sender.Send(request)).Id;
            Assert.Equal(paymentId, (await sender.Send(request)).Id);
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.BillingPayments.AsNoTracking().CountAsync(p => p.Id == paymentId));
            Assert.Equal(1, await db.BillingReceipts.AsNoTracking().CountAsync(r => r.PaymentId == paymentId));
            Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                a.Action == HistoryEventKeys.BillingManualPaymentRecorded && a.EntityId == paymentId.ToString()));
            Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                a.Action == HistoryEventKeys.BillingPaymentConfirmed && a.EntityId == paymentId.ToString()));
        }
    }

    [Fact]
    public async Task P11_01_SqlServer_NotesAndPartialCreditCannotCloseExcessDiscrepancy()
    {
        var (tenantId, invoiceId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        Guid paymentId;
        Guid discrepancyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            paymentId = (await sender.Send(new RecordManualPaymentCommand(
                invoiceId, 100m, ManualPaymentMethod.Cash,
                ExternalReference: $"cash-{Guid.NewGuid():N}"))).Id;
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var invoiceNumber = (await db.BillingInvoices.AsNoTracking()
                .SingleAsync(i => i.Id == invoiceId)).InvoiceNumber;
            var run = ReconciliationRun.Start(BillingEnvironment.Test, "manual", DateTime.UtcNow, DateTime.UtcNow);
            var discrepancy = run.AddDiscrepancy(tenantId, paymentId, invoiceNumber,
                ReconciliationDiscrepancyType.AmountMismatch, 0m, 100m, "EGP",
                $"[LateOverpayment:{invoiceNumber}:{paymentId:N}] historical excess requiring disposition");
            run.Complete(1, 1);
            db.ReconciliationRuns.Add(run);
            db.ReconciliationDiscrepancies.Add(discrepancy);
            await db.SaveChangesAsync();
            discrepancyId = discrepancy.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var error = await Assert.ThrowsAsync<AppException>(() => sender.Send(
                new ResolveReconciliationDiscrepancyCommand(discrepancyId, false, "notes only")));
            Assert.Equal(ErrorType.Conflict, error.ErrorType);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var balance = TenantAccountCreditBalance.Create(tenantId, BillingEnvironment.Test, "EGP");
            db.TenantAccountCreditBalances.Add(balance);
            var partial = balance.Credit(50m, AccountCreditSourceType.Overpayment,
                "partial historical disposition", referenceType: nameof(BillingPayment), referenceId: paymentId);
            db.TenantAccountCreditLedgerEntries.Add(partial);
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var error = await Assert.ThrowsAsync<AppException>(() => sender.Send(
                new ResolveReconciliationDiscrepancyCommand(discrepancyId, false, "partial credit", Guid.NewGuid())));
            Assert.Equal(ErrorType.Conflict, error.ErrorType);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(ReconciliationDiscrepancyStatus.Open,
                (await db.ReconciliationDiscrepancies.AsNoTracking().SingleAsync(d => d.Id == discrepancyId)).Status);
        }
    }

    [Fact]
    public async Task P11_02_SqlServer_CrossEnvironmentIdempotencyCollision_ReturnsControlledConflict()
    {
        var (tenantAId, testInvoiceAId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        var (tenantBId, testInvoiceBId, _, _) = await SeedTenantInvoiceAndPaymobAsync(100m);
        var sharedKey = $"xenv-{Guid.NewGuid():N}";

        // Seed an existing Live payment for tenant A holding sharedKey (preserves historical record untouched).
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var livePayment = BillingPayment.CreatePending(
                tenantAId, "manual", BillingEnvironment.Live, BillingWorkflowType.Manual,
                100m, "EGP", internalReference: $"live-ref-{Guid.NewGuid():N}"[..24],
                manualPaymentMethod: ManualPaymentMethod.Cash, idempotencyKey: sharedKey);
            db.BillingPayments.Add(livePayment);
            await db.SaveChangesAsync();
        }

        // Concurrent Test requests for tenant A reusing sharedKey must ALL return controlled HTTP 409 Conflict
        // (never an unhandled DbUpdateException / HTTP 500).
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var collisions = Enumerable.Range(0, 2).Select(idx => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await start.Task;
            var ex = await Assert.ThrowsAsync<AppException>(() => sender.Send(new RecordManualPaymentCommand(
                testInvoiceAId, 100m, ManualPaymentMethod.Cash,
                ExternalReference: $"xenv-test-{idx}-{Guid.NewGuid():N}"[..24],
                IdempotencyKey: sharedKey)));
            Assert.Equal(ErrorType.Conflict, ex.ErrorType);
            Assert.Contains("different billing environment", ex.Message, StringComparison.OrdinalIgnoreCase);
        })).ToArray();
        start.SetResult();
        await Task.WhenAll(collisions);

        // Same sharedKey on a DIFFERENT tenant (tenant B) in Test MUST succeed (tenant isolation preserved).
        Guid tenantBPaymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var cmd = new RecordManualPaymentCommand(
                testInvoiceBId, 100m, ManualPaymentMethod.Cash,
                ExternalReference: $"xenv-b-{Guid.NewGuid():N}"[..24],
                Notes: "tenant B",
                IdempotencyKey: sharedKey);
            var created = await sender.Send(cmd);
            Assert.Equal(PaymentStatus.Succeeded, created.Status);
            tenantBPaymentId = created.Id;

            // Identical replay for tenant B in Test returns the exact same payment.
            var replay = await sender.Send(cmd);
            Assert.Equal(tenantBPaymentId, replay.Id);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var invA = await verifyDb.BillingInvoices.AsNoTracking().SingleAsync(i => i.Id == testInvoiceAId);
        Assert.Equal(InvoiceStatus.Unpaid, invA.Status);
        Assert.Equal(1, await verifyDb.BillingPayments.AsNoTracking()
            .CountAsync(p => p.TenantId == tenantAId && p.IdempotencyKey == sharedKey && p.Environment == BillingEnvironment.Live));
        Assert.Equal(0, await verifyDb.BillingPayments.AsNoTracking()
            .CountAsync(p => p.TenantId == tenantAId && p.IdempotencyKey == sharedKey && p.Environment == BillingEnvironment.Test));
        Assert.Equal(1, await verifyDb.BillingPayments.AsNoTracking()
            .CountAsync(p => p.TenantId == tenantBId && p.IdempotencyKey == sharedKey && p.Environment == BillingEnvironment.Test));
    }
}
