using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;

public sealed class CreateDraftInvoiceCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<CreateDraftInvoiceCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(CreateDraftInvoiceCommand request, CancellationToken ct)
    {
        var hasDiscount = request.InvoiceLevelDiscount > 0m || request.LineItems.Any(l => l.DiscountAmount > 0m);
        if (hasDiscount)
        {
            var userId = currentUserService.UserId ?? string.Empty;
            if (!await permissionService.HasPermissionAsync(userId, Permissions.Billing.Override, ct))
            {
                throw AppException.Forbidden("Applying billing discounts requires Platform.Billing.Override permission.");
            }
        }

        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        var fingerprint = ComputeFingerprint(request);

        if (idempotencyKey is not null)
        {
            var existing = await context.BillingInvoices
                .AsNoTracking()
                .Include(i => i.LineItems)
                .FirstOrDefaultAsync(i => i.TenantId == request.TenantId && i.IdempotencyKey == idempotencyKey, ct);
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                {
                    throw AppException.Conflict("Idempotency key was already used for a different invoice request.");
                }

                return GetBillingInvoiceByIdQueryHandler.MapDetail(existing, [], []);
            }
        }

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        if (settings.ActiveEnvironment == BillingEnvironment.Live)
        {
            throw AppException.Conflict(
                "Live invoice creation is blocked until Step 06 Paymob production readiness is verified.");
        }

        var tenant = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == request.TenantId && !t.IsDeleted)
            .Select(t => new { t.Id, t.Name, t.ContactEmail, t.ContactPhone, t.HeadquartersAddress })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Tenant was not found.");

        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        string? planNameSnapshot = null;
        Guid? intendedBaseEntitlementId = null;
        if (request.TenantSubscriptionId.HasValue)
        {
            var sub = await context.TenantSubscriptions
                .AsNoTracking()
                .Include(s => s.Plan)
                .FirstOrDefaultAsync(s => s.Id == request.TenantSubscriptionId.Value, ct)
                ?? throw AppException.NotFound("Tenant subscription was not found.");

            if (sub.TenantId != tenant.Id)
                throw AppException.Conflict("Associated subscription does not belong to the specified tenant.");
            if (!string.Equals(sub.Currency, currency, StringComparison.OrdinalIgnoreCase))
                throw AppException.Conflict("Subscription currency does not match invoice currency.");

            planNameSnapshot = sub.Plan?.Name;
            if (request.Purpose is InvoicePurpose.InitialSubscription
                or InvoicePurpose.SubscriptionRenewal
                or InvoicePurpose.SubscriptionUpgrade)
            {
                intendedBaseEntitlementId = sub.CurrentEntitlementId;
            }
        }

        var calcInputs = request.LineItems
            .Select(l => new InvoiceLineCalculationInput(
                l.DescriptionEn,
                l.DescriptionAr,
                l.Quantity,
                l.UnitPrice,
                l.DiscountAmount,
                l.PlanId,
                l.PlanPriceId))
            .ToList();

        InvoiceCalculationResult calc;
        try
        {
            calc = InvoiceFinancialCalculator.Calculate(
                calcInputs,
                settings.TaxEnabled,
                settings.IsTaxInclusive,
                settings.TaxRatePercent,
                request.InvoiceLevelDiscount,
                isComplimentary: request.WorkflowType == BillingWorkflowType.Complimentary);
        }
        catch (ArgumentException ex)
        {
            throw AppException.Validation(ex.Message);
        }

        var draftNumber = $"DRAFT-{Guid.NewGuid():N}"[..18];
        var invoice = BillingInvoice.CreateDraft(
            tenant.Id,
            draftNumber,
            tenant.Name,
            settings.ActiveEnvironment,
            request.WorkflowType,
            currency,
            request.TenantSubscriptionId,
            planNameSnapshot,
            request.BillingPeriodStartUtc,
            request.BillingPeriodEndUtc,
            calc.IsTaxInclusive,
            calc.TaxRateSnapshot,
            request.DueAtUtc,
            request.Notes,
            currentUserService.UserId,
            request.Purpose,
            tenant.ContactEmail,
            tenant.ContactPhone,
            tenant.HeadquartersAddress,
            request.InternalNotes,
            idempotencyKey,
            fingerprint,
            intendedBaseEntitlementId);

        foreach (var line in calc.Lines)
        {
            invoice.AddLineItem(
                line.DescriptionEn,
                line.DescriptionAr,
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount,
                line.TaxAmount,
                line.PlanId,
                line.PlanPriceId);
        }

        invoice.ApplyCalculatedTotals(calc.Subtotal, calc.DiscountTotal, calc.TaxableAmount, calc.TaxTotal, calc.Total);
        context.BillingInvoices.Add(invoice);

        // Atomic: draft + audit log committed in the same SaveChangesAsync call.
        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingInvoiceDraftCreated,
                EntityType: "BillingInvoice",
                EntityId: invoice.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["DraftReference"] = invoice.InvoiceNumber,
                    ["Environment"] = invoice.Environment.ToString(),
                    ["WorkflowType"] = invoice.WorkflowType.ToString(),
                    ["Purpose"] = invoice.Purpose.ToString(),
                    ["Total"] = invoice.Total,
                    ["Currency"] = invoice.Currency
                },
                EventKey: HistoryEventKeys.BillingInvoiceDraftCreated,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return GetBillingInvoiceByIdQueryHandler.MapDetail(invoice, [], []);
    }

    private static string ComputeFingerprint(CreateDraftInvoiceCommand r)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            r.TenantId,
            r.TenantSubscriptionId,
            r.WorkflowType,
            r.Purpose,
            Currency = (r.Currency ?? "EGP").Trim().ToUpperInvariant(),
            r.BillingPeriodStartUtc,
            r.BillingPeriodEndUtc,
            r.DueAtUtc,
            r.InvoiceLevelDiscount,
            Lines = r.LineItems.Select(l => new
            {
                En = l.DescriptionEn.Trim(),
                Ar = l.DescriptionAr.Trim(),
                l.Quantity,
                l.UnitPrice,
                l.DiscountAmount,
                l.PlanId,
                l.PlanPriceId
            })
        });

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
