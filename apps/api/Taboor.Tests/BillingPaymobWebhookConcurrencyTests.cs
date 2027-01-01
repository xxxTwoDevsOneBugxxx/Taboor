using System.Net;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing;
using Taboor_Infrastructure.Services.Billing.Paymob;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public sealed class BillingPaymobWebhookConcurrencyTests : IAsyncLifetime
{
    private const string HmacSecret = "webhook_retry_test_hmac";
    private const string EventId = "tx:700002:TRANSACTION:1:0";
    private readonly SqlServerLocalDbFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Theory]
    [InlineData(WebhookProcessingStatus.Failed)]
    [InlineData(WebhookProcessingStatus.Received)]
    public async Task ExistingUnprocessedEvent_ConcurrentRetries_ResolveActualRowConflict(
        WebhookProcessingStatus initialStatus)
    {
        var coordinator = new ConfirmationCoordinator { BarrierForTwo = true };
        using var app = CreateApp(coordinator);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        await SeedEventAsync(app.Services, json, initialStatus);
        using var client = app.CreateClient();

        var responses = await Task.WhenAll(PostAsync(client, json), PostAsync(client, json));
        Assert.Equal(2, coordinator.Arrived);
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Contains(responses, r => r.Body.Contains("DuplicateIgnored", StringComparison.Ordinal));
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    [Fact]
    public async Task FirstTimeConcurrentInsert_OnlyAcknowledgesPersistedSuccess()
    {
        var lookupBarrier = new FirstEventLookupBarrier();
        using var app = CreateApp(interceptor: lookupBarrier);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        using var client = app.CreateClient();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<(HttpStatusCode StatusCode, string Body)> DeliverAsync()
        {
            await start.Task;
            return await PostAsync(client, json);
        }

        var first = DeliverAsync();
        var second = DeliverAsync();
        start.SetResult();
        var responses = await Task.WhenAll(first, second);
        Assert.Equal(2, lookupBarrier.Arrived);
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.Contains(r.StatusCode,
            new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.All(responses.Where(r => r.StatusCode == HttpStatusCode.OK),
            r => Assert.True(r.Body.Contains("Processed", StringComparison.Ordinal)
                || r.Body.Contains("DuplicateIgnored", StringComparison.Ordinal), r.Body));

        var retry = await PostAsync(client, json);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Contains("DuplicateIgnored", retry.Body);
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConflictingPayloads_ReachAuditLockTogether_AndRemainFinanciallyImmutable(bool identical)
    {
        var lockBarrier = new ConflictAuditLockBarrier();
        using var app = CreateApp(interceptor: lockBarrier);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var original = Payload(paymentId);
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, original)).StatusCode);

        string originalHash;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            originalHash = (await db.WebhookEventLogs.AsNoTracking()
                .SingleAsync(w => w.ExternalEventId == EventId)).PayloadHash;
        }

        var conflictA = original.Replace("\"amount_cents\":50000", "\"amount_cents\":25000", StringComparison.Ordinal);
        var conflictB = original.Replace("\"amount_cents\":50000", "\"amount_cents\":30000", StringComparison.Ordinal);
        Assert.NotEqual(original, conflictA);
        var simultaneous = await Task.WhenAll(
            PostAsync(client, conflictA), PostAsync(client, identical ? conflictA : conflictB));
        Assert.Equal(2, lockBarrier.Arrived);
        Assert.All(simultaneous, r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, conflictA)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, conflictB)).StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var log = await db.WebhookEventLogs.AsNoTracking().SingleAsync(w => w.ExternalEventId == EventId);
            Assert.Equal(originalHash, log.PayloadHash);
            Assert.Equal(WebhookProcessingStatus.Processed, log.Status);
            Assert.Equal(2, await db.AuditLogs.AsNoTracking().CountAsync(a =>
                a.Action == "billing.webhook_payload_conflict" && a.EntityId.StartsWith($"{log.Id}:")));
            Assert.Equal(PaymentStatus.Succeeded,
                (await db.BillingPayments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
        }
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    [Fact]
    public async Task ConcurrentInsert_IncompleteOwnerCannotProduceFalseSuccessAcknowledgement()
    {
        var coordinator = new ConfirmationCoordinator { HoldFirst = true, FailSecond = true };
        using var app = CreateApp(coordinator);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        using var client = app.CreateClient();

        var owner = PostAsync(client, json);
        await coordinator.FirstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var concurrent = await PostAsync(client, json);
        Assert.True(concurrent.StatusCode == HttpStatusCode.Conflict,
            $"Expected unresolved retry to fail, got {concurrent.StatusCode}: {concurrent.Body}");
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.NotEqual(WebhookProcessingStatus.Processed,
                (await db.WebhookEventLogs.AsNoTracking().SingleAsync(w => w.ExternalEventId == EventId)).Status);
        }
        await AssertUnfundedAsync(app.Services, paymentId, invoiceId);

        coordinator.ReleaseFirst.SetResult();
        var ownerResult = await owner;
        // Because the concurrent request wrote Failed (rotating ConcurrencyStamp) via FailSecond = true,
        // the owner's MarkProcessed hits the scoped DbUpdateConcurrencyException handler and deterministically
        // returns retryable Conflict rather than falsely claiming Processed over a Failed row.
        Assert.Equal(HttpStatusCode.Conflict, ownerResult.StatusCode);

        var replay = await PostAsync(client, json);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Contains("Processed", replay.Body, StringComparison.Ordinal);
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    [Fact]
    public async Task FailedFinancialAttempt_RemainsRetryable_AndNeverAcknowledgedAsProcessed()
    {
        var coordinator = new ConfirmationCoordinator { FailFirst = true };
        using var app = CreateApp(coordinator);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, json)).StatusCode);
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Pending,
            WebhookProcessingStatus.Failed, 0, 0m, 500m, 0);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, json)).StatusCode);
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    [Fact]
    public async Task ConflictingPayloadAndOutOfOrderFailure_DoNotRewriteConfirmedFunding()
    {
        using var app = CreateApp();
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, json)).StatusCode);
        var changedAmount = json.Replace("\"amount_cents\":50000", "\"amount_cents\":40000", StringComparison.Ordinal);
        Assert.NotEqual(json, changedAmount);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, changedAmount)).StatusCode);
        var lateFailure = json.Replace("\"success\":true", "\"success\":false", StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, lateFailure)).StatusCode);
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await db.WebhookEventLogs.AsNoTracking().CountAsync(w => w.ExternalTransactionId == "700002"));
        Assert.Equal(2, await db.WebhookEventLogs.AsNoTracking().CountAsync(w =>
            w.ExternalTransactionId == "700002" && w.Status == WebhookProcessingStatus.Processed));
    }

    [Fact]
    public async Task UnmatchedPayment_RemainsFailedAndRetryable_WithoutFalseAcknowledgement()
    {
        using var app = CreateApp();
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(Guid.NewGuid()).Replace("\"id\":778899", "\"id\":778898", StringComparison.Ordinal);
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, json)).StatusCode);
        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Pending,
            WebhookProcessingStatus.Failed, 0, 0m, 500m, 0);
    }

    [Fact]
    public async Task F1_ConflictingPayload_AuditsOnceWithoutDuplicates_AndPreservesOriginalEvent()
    {
        using var app = CreateApp();
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, json)).StatusCode);

        string originalHash;
        Guid originalEventId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ev = await db.WebhookEventLogs.AsNoTracking().SingleAsync(w => w.ExternalEventId == EventId);
            originalHash = ev.PayloadHash;
            originalEventId = ev.Id;
        }

        var changedAmount = json.Replace("\"amount_cents\":50000", "\"amount_cents\":40000", StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, changedAmount)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, changedAmount)).StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ev = await db.WebhookEventLogs.AsNoTracking().SingleAsync(w => w.Id == originalEventId);
            Assert.Equal(originalHash, ev.PayloadHash);
            Assert.Equal(WebhookProcessingStatus.Processed, ev.Status);

            var conflicts = await db.AuditLogs.AsNoTracking()
                .Where(a => a.Action == "billing.webhook_payload_conflict"
                    && a.EntityType == "WebhookEventLog"
                    && a.EntityId.StartsWith($"{originalEventId}:"))
                .ToListAsync();
            Assert.Single(conflicts);
        }

        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    [Fact]
    public async Task F2_CanonicalHash_AcceptsReorderedPropertiesAndWhitespace_AndRejectsDuplicateProperties()
    {
        using var app = CreateApp();
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        var json = Payload(paymentId);
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, json)).StatusCode);

        // Same semantics, reordered keys and extra whitespace -> DuplicateIgnored (200 OK)
        var reordered = $$$"""
            { "obj" : {
                "currency": "EGP", "success": true, "pending": false,
                "amount_cents": 50000, "id": 700002,
                "is_voided": false, "is_refunded": false, "is_live": false,
                "is_auth": false, "is_capture": false, "is_standalone_payment": true,
                "is_3d_secure": true, "integration_id": 6052506, "has_parent_transaction": false,
                "order": { "merchant_order_id": "{{{paymentId:N}}}", "id": 778899 },
                "created_at": "2026-12-28T10:00:00.000000", "error_occured": false,
                "owner": 1255704, "source_data": { "type": "card", "sub_type": "MasterCard", "pan": "2346" }
              }, "type" : "TRANSACTION" }
            """;
        var reorderedResp = await PostAsync(client, reordered);
        Assert.Equal(HttpStatusCode.OK, reorderedResp.StatusCode);
        Assert.Contains("DuplicateIgnored", reorderedResp.Body, StringComparison.Ordinal);

        // Duplicate JSON property -> 400 BadRequest
        var duplicateProp = json.Replace(
            "\"amount_cents\":50000,",
            "\"amount_cents\":50000,\"amount_cents\":40000,",
            StringComparison.Ordinal);
        var dupPropResp = await PostAsync(client, duplicateProp);
        Assert.Equal(HttpStatusCode.BadRequest, dupPropResp.StatusCode);

        await AssertStateAsync(app.Services, paymentId, invoiceId, PaymentStatus.Succeeded,
            WebhookProcessingStatus.Processed, 1, 500m, 0m, 1);
    }

    private WebApplicationFactory<Program> CreateApp(
        ConfirmationCoordinator? coordinator = null, DbCommandInterceptor? interceptor = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            if (interceptor is not null)
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor));
            if (coordinator is not null)
            {
                services.RemoveAll<IPaymentConfirmationProcessor>();
                services.AddScoped<IPaymentConfirmationProcessor>(sp => new CoordinatedProcessor(
                    ActivatorUtilities.CreateInstance<PaymentConfirmationProcessor>(sp), coordinator));
            }
        }));

    private static async Task<(Guid PaymentId, Guid InvoiceId)> SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();
        var gateway = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gateway.SetEnabled(true, isDefault: true);
        gateway.UpdateConfiguration(gateway.DisplayNameEn, gateway.DisplayNameAr,
            "1255704", "6052506", "1096362", null, "card");
        var credential = await db.PaymentGatewayCredentials.FirstOrDefaultAsync(c =>
            c.PaymentGatewayId == gateway.Id && c.Environment == BillingEnvironment.Test);
        if (credential is null)
        {
            credential = PaymentGatewayCredential.Create(gateway.Id, BillingEnvironment.Test);
            db.PaymentGatewayCredentials.Add(credential);
        }
        credential.ApplySecretUpdates(protector.Protect("test_api_key"), "_key", false,
            null, null, false, protector.Protect(HmacSecret), "hmac", false, "test");
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"WebhookRetry {suffix}", $"wr-{suffix}", $"wr-{suffix}@taboor.test", "01012345678");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling,
            "EGP", null, null, DateTime.UtcNow.AddDays(7), "Webhook retry", null, $"wr-{suffix}",
            [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
        var invoice = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
        var payment = BillingPayment.CreatePending(tenant.Id, "paymob", BillingEnvironment.Test,
            BillingWorkflowType.AutomaticOnline, 500m, "EGP", invoiceId: invoice.Id, paymentGatewayId: gateway.Id);
        payment.SetExternalReferences(externalOrderId: "778899");
        db.BillingPayments.Add(payment);
        await db.SaveChangesAsync();
        return (payment.Id, invoice.Id);
    }

    private static string Payload(Guid paymentId) => $$$"""
        {"type":"TRANSACTION","obj":{
          "id":700002,"pending":false,"amount_cents":50000,"success":true,
          "is_auth":false,"is_capture":false,"is_standalone_payment":true,
          "is_voided":false,"is_refunded":false,"is_3d_secure":true,"is_live":false,
          "integration_id":6052506,"has_parent_transaction":false,
          "order":{"id":778899,"merchant_order_id":"{{{paymentId:N}}}"},
          "created_at":"2026-12-28T10:00:00.000000","currency":"EGP","error_occured":false,
          "owner":1255704,"source_data":{"pan":"2346","sub_type":"MasterCard","type":"card"}
        }}
        """;

    private static async Task SeedEventAsync(IServiceProvider services, string json, WebhookProcessingStatus status)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var log = WebhookEventLog.CreateReceived("paymob", BillingEnvironment.Test, EventId,
            "TRANSACTION", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))),
            externalTransactionId: "700002", externalOrderId: "778899");
        if (status == WebhookProcessingStatus.Failed) log.MarkFailed("Previous attempt failed.");
        db.WebhookEventLogs.Add(log);
        await db.SaveChangesAsync();
    }

    private static async Task<(HttpStatusCode StatusCode, string Body)> PostAsync(HttpClient client, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var concatenated = PaymobHmacVerifier.BuildTransactionConcatenatedString(doc.RootElement.GetProperty("obj"));
        var signature = Convert.ToHexStringLower(HMACSHA512.HashData(
            Encoding.UTF8.GetBytes(HmacSecret), Encoding.UTF8.GetBytes(concatenated)));
        using var response = await client.PostAsync($"/api/webhooks/paymob?hmac={signature}",
            new StringContent(json, Encoding.UTF8, "application/json"));
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task AssertStateAsync(IServiceProvider services, Guid paymentId, Guid invoiceId,
        PaymentStatus paymentStatus, WebhookProcessingStatus eventStatus,
        int allocations, decimal amountPaid, decimal outstanding, int receipts)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var payment = await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        var invoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        var log = await db.WebhookEventLogs.AsNoTracking().SingleAsync(w => w.ExternalEventId == EventId);
        Assert.Equal(paymentStatus, payment.Status);
        Assert.Equal(eventStatus, log.Status);
        Assert.Equal(allocations, await db.BillingPaymentAllocations.CountAsync(a => a.PaymentId == paymentId));
        Assert.Equal(amountPaid, invoice.AmountPaid);
        Assert.Equal(outstanding, invoice.OutstandingBalance);
        Assert.Equal(receipts, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
    }

    private static async Task AssertUnfundedAsync(IServiceProvider services, Guid paymentId, Guid invoiceId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(PaymentStatus.Pending,
            (await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId)).Status);
        var invoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(0m, invoice.AmountPaid);
        Assert.Equal(500m, invoice.OutstandingBalance);
        Assert.Equal(0, await db.BillingPaymentAllocations.CountAsync(a => a.PaymentId == paymentId));
        Assert.Equal(0, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
    }

    private sealed class ConfirmationCoordinator
    {
        public bool BarrierForTwo { get; init; }
        public bool HoldFirst { get; init; }
        public bool FailFirst { get; init; }
        public bool FailSecond { get; init; }
        public int Arrived;
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FirstEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task BeforeConfirmationAsync()
        {
            var arrival = Interlocked.Increment(ref Arrived);
            if (FailFirst && arrival == 1)
                throw AppException.Conflict("Simulated pre-financial failure.");
            if (FailSecond && arrival == 2)
                throw AppException.Conflict("Simulated concurrent pre-financial failure.");
            if (HoldFirst && arrival == 1)
            {
                FirstEntered.SetResult();
                await ReleaseFirst.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }
            if (BarrierForTwo)
            {
                if (arrival == 2) _bothArrived.SetResult();
                await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
    }

    private sealed class FirstEventLookupBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothQueriesCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _seen;
        public int Arrived;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [WebhookEventLogs]", StringComparison.Ordinal)
                && command.CommandText.Contains("ExternalEventId", StringComparison.Ordinal)
                && command.CommandText.Contains("SELECT TOP(1)", StringComparison.Ordinal))
            {
                var count = Interlocked.Increment(ref _seen);
                if (count <= 2)
                {
                    Interlocked.Increment(ref Arrived);
                    if (count == 2) _bothQueriesCompleted.SetResult();
                    await _bothQueriesCompleted.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
                }
            }
            return result;
        }
    }

    private sealed class ConflictAuditLockBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothAtLock =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _seen;
        public int Arrived;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("WebhookEventLogs", StringComparison.Ordinal)
                && command.CommandText.Contains("ReceivedAtUtc", StringComparison.Ordinal))
            {
                var count = Interlocked.Increment(ref _seen);
                if (count <= 2)
                {
                    Interlocked.Increment(ref Arrived);
                    if (count == 2) _bothAtLock.SetResult();
                    await _bothAtLock.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
                }
            }
            return result;
        }
    }

    private sealed class CoordinatedProcessor(
        IPaymentConfirmationProcessor inner, ConfirmationCoordinator coordinator) : IPaymentConfirmationProcessor
    {
        public async Task<PaymentConfirmationResult> ConfirmPaymentAsync(
            PaymentConfirmationRequest request, CancellationToken ct = default)
        {
            await coordinator.BeforeConfirmationAsync();
            return await inner.ConfirmPaymentAsync(request, ct);
        }

        public Task<PaymentStatus> RecordNonSuccessOutcomeAsync(
            PaymentOutcomeRequest request, CancellationToken ct = default) =>
            inner.RecordNonSuccessOutcomeAsync(request, ct);
    }
}
