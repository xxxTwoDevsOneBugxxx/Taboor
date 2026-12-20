using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Gateways;
using Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing;
using Taboor_Infrastructure.Services.Billing.Paymob;
using Xunit;

namespace Taboor.Tests;

public sealed class BillingPhase11FinalRemediationTests
{
    private sealed class StubSettingsService : IBillingSettingsService
    {
        public BillingSettingsSnapshot Snapshot { get; set; } = new(
            Guid.NewGuid(), BillingEnvironment.Test, true, true, "EGP", ["EGP"],
            false, 0m, false, null, null, null, null, null, null, null, null, null, null,
            "INV", "REC", "CN", "REF", true, 6, 7, true, 3, 24, null,
            true, true, true, true, true, null, null, null, null, null, null,
            [7, 3, 1], [3, 1], 24, 30, [], 1, DateTime.UtcNow, null, null, "stamp");

        public Task<BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default) => Task.FromResult(Snapshot);
        public Task<BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default) => Task.FromResult(Snapshot);
        public Task IncrementVersionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void InvalidateLocalCache() { }
    }

    private sealed class StubCurrentUser : ICurrentUserService
    {
        public string? UserId => "admin-p11";
        public string? Email => "admin@taboor.local";
        public bool IsAuthenticated => true;
        public Guid? ActiveTenantId => null;
        public string? RequestedTenantIdRaw => null;
        public string? IpAddress => "127.0.0.1";
        public string? UserAgent => "p11-test";
        public string? GetClaim(string claimType) => null;
    }

    private sealed class StubNumberAllocator : IBillingDocumentNumberAllocator
    {
        private int _seq;
        public Task<AllocatedDocumentNumber> AllocateNextAsync(BillingDocumentType documentType, BillingEnvironment environment, BillingSettingsSnapshot settings, DateTime? issuedAtUtc = null, CancellationToken ct = default)
        {
            var n = ++_seq;
            var year = (issuedAtUtc ?? DateTime.UtcNow).Year;
            return Task.FromResult(new AllocatedDocumentNumber($"TEST-{documentType}-{year}-{n:000000}", year, n));
        }
    }

    private sealed class StubProofStorage : IBillingProofStorage
    {
        public Task<StoredBillingProof> SaveAsync(Guid tenantId, Guid paymentId, string originalFileName, string contentType, Stream content, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<(Stream Stream, string ContentType, string DownloadFileName)?> OpenReadAsync(string relativePath, CancellationToken ct = default) =>
            Task.FromResult<(Stream Stream, string ContentType, string DownloadFileName)?>(null);

        public void DeleteIfExists(string? relativePath) { }
    }

    private sealed class ConfigurableAuditLogService(ApplicationDbContext db) : IAuditLogService
    {
        public string? FailOnAction { get; set; }

        public async Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
        {
            if (FailOnAction is not null && string.Equals(entry.Action, FailOnAction, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Simulated audit failure for '{entry.Action}'.");
            }

            var log = AuditLog.Create(
                actorUserId: entry.ActorUserIdOverride ?? "admin-p11",
                actorEmailSnapshot: "admin@taboor.local",
                actorNameSnapshot: "Admin",
                action: entry.Action,
                entityType: entry.EntityType,
                entityId: entry.EntityId,
                targetUserId: null,
                previousValuesJson: null,
                newValuesJson: null,
                metadataJson: null,
                ipAddress: null,
                correlationId: null,
                outcome: entry.Outcome,
                eventKey: entry.EventKey,
                actionKey: entry.ActionKey,
                moduleKey: entry.ModuleKey,
                resourceNameSnapshot: entry.ResourceNameSnapshot,
                scope: entry.Scope ?? HistoryScope.Platform,
                tenantId: entry.TenantId);

            db.AuditLogs.Add(log);
            if (saveChanges)
            {
                await db.SaveChangesAsync(ct);
            }
        }

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default) =>
            Task.FromResult(false);
    }

    private sealed class StubSender(ApplicationDbContext db) : ISender
    {
        public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is GetBillingPaymentByIdQuery q)
            {
                var p = await db.BillingPayments.AsNoTracking().FirstAsync(x => x.Id == q.Id, cancellationToken);
                var dto = new BillingPaymentDetailDto(
                    p.Id, p.TenantId, "P11 Clinic", p.InvoiceId, null, p.TenantSubscriptionId, p.PaymentGatewayId,
                    p.GatewayKey, p.Environment, p.WorkflowType, p.ManualPaymentMethod, p.Status, p.InternalReference,
                    p.Amount, p.RefundedAmount, p.Currency, p.ExternalPaymentId, p.ExternalOrderId, null,
                    p.PaidAtUtc, p.Notes, p.RecordedByUserId, p.ProofStoragePath is not null,
                    p.CreatedAtUtc, p.UpdatedAtUtc, p.ConcurrencyStamp, [], [], null, null);
                return (TResponse)(object)dto;
            }
            throw new NotSupportedException($"Unexpected request {request.GetType().Name}");
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest =>
            throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static async Task<(
        SqliteConnection Connection,
        ApplicationDbContext Db,
        DataProtectionBillingCredentialProtector Protector,
        ConfigurableAuditLogService Audit,
        PaymentConfirmationProcessor Confirmation,
        RecordManualPaymentCommandHandler ManualHandler,
        Tenant Tenant)> CreateHarnessAsync()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
        var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);

        var protector = new DataProtectionBillingCredentialProtector(new EphemeralDataProtectionProvider());
        var settings = new StubSettingsService();
        var audit = new ConfigurableAuditLogService(db);
        var docs = new BillingDocumentIssuanceService(db, settings, new StubNumberAllocator(), audit);
        var confirmation = new PaymentConfirmationProcessor(db, docs, audit);
        var manualHandler = new RecordManualPaymentCommandHandler(
            db, settings, confirmation, new StubProofStorage(), new StubCurrentUser(), audit, new StubSender(db));

        var tenant = Tenant.Create("P11 Clinic", $"p11-{Guid.NewGuid():N}"[..16], "p11@taboor.local", "01012345678");
        db.Tenants.Add(tenant);

        var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
        gw.SetEnabled(true, isDefault: true);
        var cred = PaymentGatewayCredential.Create(gw.Id, BillingEnvironment.Test);
        cred.ApplySecretUpdates(
            protector.Protect("api_p11"), "_p11", false,
            null, null, false,
            protector.Protect("hmac_p11"), "_p11", false,
            "admin-p11");
        db.PaymentGatewayCredentials.Add(cred);
        await db.SaveChangesAsync();

        return (conn, db, protector, audit, confirmation, manualHandler, tenant);
    }

    private static async Task<BillingInvoice> CreateIssuedInvoiceAsync(
        ApplicationDbContext db,
        Tenant tenant,
        decimal amount,
        string invoiceNumber)
    {
        var inv = BillingInvoice.CreateDraft(
            tenantId: tenant.Id,
            invoiceNumber: invoiceNumber,
            tenantNameSnapshot: tenant.Name,
            environment: BillingEnvironment.Test,
            workflowType: BillingWorkflowType.OnlinePaymentLink,
            tenantEmailSnapshot: "p11@taboor.local",
            purpose: InvoicePurpose.ManualBilling,
            createdByUserId: "admin-p11");
        inv.AddLineItem("Test Service", "خدمة اختبار", 1, amount);
        inv.Issue(DateTime.UtcNow, DateTime.UtcNow.AddDays(7));
        db.BillingInvoices.Add(inv);
        await db.SaveChangesAsync();
        return inv;
    }

    [Fact]
    public async Task P11_01_LatePaymobSuccessAfterManualSettlement_PreservesSucceededPaymentAndCreatesDiscrepancy()
    {
        var (conn, db, _, _, confirmation, manualHandler, tenant) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var invoice = await CreateIssuedInvoiceAsync(db, tenant, 100.00m, "TEST-INV-P11-0001");

        // Create pending Paymob payment before manual settlement
        var paymobPayment = BillingPayment.CreatePending(
            tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
            100.00m, "EGP", invoiceId: invoice.Id);
        paymobPayment.SetExternalReferences(externalOrderId: "777001");
        db.BillingPayments.Add(paymobPayment);
        await db.SaveChangesAsync();

        // Legitimate manual payment settles invoice completely
        await manualHandler.Handle(new RecordManualPaymentCommand(
            invoice.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "CASH-001", IdempotencyKey: "manual-k1"), CancellationToken.None);

        // Delayed valid Paymob success arrives
        var confirmResult = await confirmation.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            PaymentId: paymobPayment.Id,
            ExternalPaymentId: "999001",
            ExternalOrderId: "777001",
            VerifiedAmount: 100.00m,
            VerifiedCurrency: "EGP",
            PaidAtUtc: DateTime.UtcNow,
            Source: "PaymobWebhook",
            VerifiedMerchantOrderId: paymobPayment.Id.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: "6052506",
            VerifiedOutcome: PaymentAttemptStatus.Succeeded));

        Assert.Equal(PaymentStatus.Succeeded, confirmResult.Status);
        Assert.False(confirmResult.AlreadyConfirmed);
        Assert.Null(confirmResult.ReceiptId);

        var reloadedInvoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, reloadedInvoice.Status);
        Assert.Equal(100.00m, reloadedInvoice.AmountPaid);
        Assert.Equal(0.00m, reloadedInvoice.OutstandingBalance);

        // Zero allocation for late duplicate payment; no over-allocation
        var paymobAllocSum = await db.BillingPaymentAllocations.AsNoTracking()
            .Where(a => a.PaymentId == paymobPayment.Id).SumAsync(a => (decimal?)a.AllocatedAmount) ?? 0m;
        Assert.Equal(0.00m, paymobAllocSum);

        var discrepancies = await db.ReconciliationDiscrepancies.AsNoTracking()
            .Where(d => d.PaymentId == paymobPayment.Id && d.Status == ReconciliationDiscrepancyStatus.Open)
            .ToListAsync();
        Assert.Single(discrepancies);
        Assert.Equal(ReconciliationDiscrepancyType.AmountMismatch, discrepancies[0].DiscrepancyType);
        Assert.Contains("100.00 EGP unallocated", discrepancies[0].Summary);

        // Duplicate callback replay is idempotent
        var replay = await confirmation.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            PaymentId: paymobPayment.Id,
            ExternalPaymentId: "999001",
            ExternalOrderId: "777001",
            VerifiedAmount: 100.00m,
            VerifiedCurrency: "EGP",
            Source: "PaymobWebhook",
            VerifiedMerchantOrderId: paymobPayment.Id.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: "6052506",
            VerifiedOutcome: PaymentAttemptStatus.Succeeded));
        Assert.True(replay.AlreadyConfirmed);
        Assert.Single(await db.ReconciliationDiscrepancies.AsNoTracking().Where(d => d.PaymentId == paymobPayment.Id).ToListAsync());
    }

    [Fact]
    public async Task P11_01_PartialRemainingBalance_AllocatesOnlyRemainingAndFlagsExcess()
    {
        var (conn, db, _, _, confirmation, manualHandler, tenant) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var invoice = await CreateIssuedInvoiceAsync(db, tenant, 200.00m, "TEST-INV-P11-0002");
        var paymobPayment = BillingPayment.CreatePending(
            tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
            200.00m, "EGP", invoiceId: invoice.Id);
        paymobPayment.SetExternalReferences(externalOrderId: "777002");
        db.BillingPayments.Add(paymobPayment);
        await db.SaveChangesAsync();

        // Manual partial payment of 120 EGP (SQLite TEXT-safe comparison: "120.0" <= "200.0")
        await manualHandler.Handle(new RecordManualPaymentCommand(
            invoice.Id, 120.00m, ManualPaymentMethod.BankTransfer, ExternalReference: "BNK-001", IdempotencyKey: "manual-partial"), CancellationToken.None);

        var confirmResult = await confirmation.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            PaymentId: paymobPayment.Id,
            ExternalPaymentId: "999002",
            ExternalOrderId: "777002",
            VerifiedAmount: 200.00m,
            VerifiedCurrency: "EGP",
            PaidAtUtc: DateTime.UtcNow,
            Source: "PaymobWebhook",
            VerifiedMerchantOrderId: paymobPayment.Id.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: "6052506",
            VerifiedOutcome: PaymentAttemptStatus.Succeeded));

        Assert.Equal(PaymentStatus.Succeeded, confirmResult.Status);
        Assert.NotNull(confirmResult.ReceiptId);

        var receipt = await db.BillingReceipts.AsNoTracking().FirstAsync(r => r.Id == confirmResult.ReceiptId);
        Assert.Equal(80.00m, receipt.Amount);

        var reloadedInvoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, reloadedInvoice.Status);
        Assert.Equal(200.00m, reloadedInvoice.AmountPaid);
        Assert.Equal(0.00m, reloadedInvoice.OutstandingBalance);

        var disc = await db.ReconciliationDiscrepancies.AsNoTracking()
            .SingleAsync(d => d.PaymentId == paymobPayment.Id);
        Assert.Contains("120.00 EGP unallocated", disc.Summary);
    }

    [Fact]
    public async Task P11_02_ManualPaymentIdempotencyKey_AllowsIdenticalReplay_RejectsAnyConflict()
    {
        var (conn, db, _, _, _, manualHandler, tenant) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var invA = await CreateIssuedInvoiceAsync(db, tenant, 200.00m, "TEST-INV-P11-A");
        var invB = await CreateIssuedInvoiceAsync(db, tenant, 200.00m, "TEST-INV-P11-B");

        var first = await manualHandler.Handle(new RecordManualPaymentCommand(
            invA.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "REF-1", Notes: "Note 1", IdempotencyKey: "KEY-SHARED"), CancellationToken.None);

        // Identical replay returns same payment
        var replay = await manualHandler.Handle(new RecordManualPaymentCommand(
            invA.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "REF-1", Notes: "Note 1", IdempotencyKey: "KEY-SHARED"), CancellationToken.None);
        Assert.Equal(first.Id, replay.Id);

        // Different invoice -> Conflict
        var exInv = await Assert.ThrowsAsync<AppException>(() => manualHandler.Handle(new RecordManualPaymentCommand(
            invB.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "REF-1", Notes: "Note 1", IdempotencyKey: "KEY-SHARED"), CancellationToken.None));
        Assert.Equal(ErrorType.Conflict, exInv.ErrorType);

        // Different amount -> Conflict
        var exAmt = await Assert.ThrowsAsync<AppException>(() => manualHandler.Handle(new RecordManualPaymentCommand(
            invA.Id, 120.00m, ManualPaymentMethod.Cash, ExternalReference: "REF-1", Notes: "Note 1", IdempotencyKey: "KEY-SHARED"), CancellationToken.None));
        Assert.Equal(ErrorType.Conflict, exAmt.ErrorType);

        // Different method -> Conflict
        var exMethod = await Assert.ThrowsAsync<AppException>(() => manualHandler.Handle(new RecordManualPaymentCommand(
            invA.Id, 100.00m, ManualPaymentMethod.InstaPay, ExternalReference: "REF-1", Notes: "Note 1", IdempotencyKey: "KEY-SHARED"), CancellationToken.None));
        Assert.Equal(ErrorType.Conflict, exMethod.ErrorType);

        // Different notes -> Conflict
        var exNotes = await Assert.ThrowsAsync<AppException>(() => manualHandler.Handle(new RecordManualPaymentCommand(
            invA.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "REF-1", Notes: "DIFFERENT", IdempotencyKey: "KEY-SHARED"), CancellationToken.None));
        Assert.Equal(ErrorType.Conflict, exNotes.ErrorType);

        // Invoice B remains completely untouched
        var reloadedB = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invB.Id);
        Assert.Equal(InvoiceStatus.Unpaid, reloadedB.Status);
        Assert.Equal(200.00m, reloadedB.OutstandingBalance);
    }

    [Fact]
    public async Task P11_03_ManualPaymentAuditFailure_RollsBackAtomically_AndRetryRecordsExactlyOnce()
    {
        var (conn, db, _, audit, _, manualHandler, tenant) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var invoice = await CreateIssuedInvoiceAsync(db, tenant, 100.00m, "TEST-INV-P11-AUDIT");

        audit.FailOnAction = HistoryEventKeys.BillingManualPaymentRecorded;
        await Assert.ThrowsAsync<InvalidOperationException>(() => manualHandler.Handle(
            new RecordManualPaymentCommand(
                invoice.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "CASH-A1", IdempotencyKey: "AUDIT-KEY-1"),
            CancellationToken.None));

        // Entire transaction rolled back — zero divergence between financial state and audit evidence
        Assert.Equal(0, await db.BillingPayments.AsNoTracking().CountAsync());
        Assert.Equal(0, await db.BillingPaymentAllocations.AsNoTracking().CountAsync());
        Assert.Equal(0, await db.BillingReceipts.AsNoTracking().CountAsync());
        var invAfterFail = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Unpaid, invAfterFail.Status);
        Assert.Equal(100.00m, invAfterFail.OutstandingBalance);

        // Retry after audit recovers succeeds atomically with exactly-once audit entries
        audit.FailOnAction = null;
        var ok = await manualHandler.Handle(
            new RecordManualPaymentCommand(
                invoice.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "CASH-A1", IdempotencyKey: "AUDIT-KEY-1"),
            CancellationToken.None);
        Assert.Equal(PaymentStatus.Succeeded, ok.Status);

        Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == HistoryEventKeys.BillingManualPaymentRecorded));
        Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == HistoryEventKeys.BillingPaymentConfirmed));

        // Repeated identical replay does not duplicate audit events
        var replay = await manualHandler.Handle(
            new RecordManualPaymentCommand(
                invoice.Id, 100.00m, ManualPaymentMethod.Cash, ExternalReference: "CASH-A1", IdempotencyKey: "AUDIT-KEY-1"),
            CancellationToken.None);
        Assert.Equal(ok.Id, replay.Id);
        Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == HistoryEventKeys.BillingManualPaymentRecorded));
    }

    [Fact]
    public async Task P11_04_WebhookConflictAudit_DeduplicatesIdenticalConflicts_AndAuditFailureStillReturns409()
    {
        var (conn, db, protector, audit, confirmation, _, tenant) = await CreateHarnessAsync();
        await using var _ = conn;
        await using var __ = db;

        var invoice = await CreateIssuedInvoiceAsync(db, tenant, 100.00m, "TEST-INV-P11-WH");
        var payment = BillingPayment.CreatePending(
            tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
            100.00m, "EGP", invoiceId: invoice.Id);
        payment.SetExternalReferences(externalOrderId: "888111");
        db.BillingPayments.Add(payment);
        await db.SaveChangesAsync();

        var processor = new PaymobWebhookProcessor(
            db, protector, confirmation, audit, NullLogger<PaymobWebhookProcessor>.Instance);

        string BuildPayload(int amountCents) => $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 555777,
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
            "integration_id": 6052506,
            "has_parent_transaction": false,
            "order": { "id": 888111, "merchant_order_id": "{{payment.Id:N}}" },
            "created_at": "2026-12-30T10:00:00.000000",
            "currency": "EGP",
            "error_occured": false,
            "owner": 1255704,
            "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;

        string Sign(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var concat = PaymobHmacVerifier.BuildTransactionConcatenatedString(doc.RootElement.GetProperty("obj"));
            using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes("hmac_p11"));
            return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(concat)));
        }

        var originalJson = BuildPayload(10000);
        var originalResult = await processor.ProcessAsync(originalJson, Sign(originalJson));
        Assert.Equal("Processed", originalResult.Status);

        var originalEvent = await db.WebhookEventLogs.AsNoTracking().SingleAsync();

        // Repeated identical conflicts -> still 409 Conflict, single audit log
        var conflictA = BuildPayload(20000);
        var ex1 = await Assert.ThrowsAsync<AppException>(() => processor.ProcessAsync(conflictA, Sign(conflictA)));
        var ex2 = await Assert.ThrowsAsync<AppException>(() => processor.ProcessAsync(conflictA, Sign(conflictA)));
        Assert.Equal(ErrorType.Conflict, ex1.ErrorType);
        Assert.Equal(ErrorType.Conflict, ex2.ErrorType);

        Assert.Equal(1, await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == "billing.webhook_payload_conflict"));

        // Different incoming conflict hash -> distinct audit log entry
        var conflictB = BuildPayload(30000);
        var ex3 = await Assert.ThrowsAsync<AppException>(() => processor.ProcessAsync(conflictB, Sign(conflictB)));
        Assert.Equal(ErrorType.Conflict, ex3.ErrorType);
        Assert.Equal(2, await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == "billing.webhook_payload_conflict"));

        // Audit failure still preserves 409 Conflict and never alters original WebhookEventLog
        audit.FailOnAction = "billing.webhook_payload_conflict";
        var conflictC = BuildPayload(40000);
        var ex4 = await Assert.ThrowsAsync<AppException>(() => processor.ProcessAsync(conflictC, Sign(conflictC)));
        Assert.Equal(ErrorType.Conflict, ex4.ErrorType);

        var reloadedEvent = await db.WebhookEventLogs.AsNoTracking().SingleAsync();
        Assert.Equal(originalEvent.PayloadHash, reloadedEvent.PayloadHash);
        Assert.Equal(originalEvent.Status, reloadedEvent.Status);
    }
}
