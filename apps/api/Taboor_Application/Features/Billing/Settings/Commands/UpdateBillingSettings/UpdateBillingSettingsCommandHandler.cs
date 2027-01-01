using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.ServiceInterfaces;
using Taboor_Application.Features.Billing.Settings.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings;

public sealed class UpdateBillingSettingsCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateBillingSettingsCommand, BillingSettingsDto>
{
    public async Task<BillingSettingsDto> Handle(UpdateBillingSettingsCommand request, CancellationToken ct)
    {
        var entity = await context.BillingSettings
            .FirstOrDefaultAsync(x => x.SingletonKey == BillingSettings.DefaultSingletonKey, ct);

        if (entity is null)
        {
            await billingSettingsService.GetCurrentAsync(ct);
            entity = await context.BillingSettings
                .FirstOrDefaultAsync(x => x.SingletonKey == BillingSettings.DefaultSingletonKey, ct)
                ?? throw AppException.NotFound("Billing settings could not be initialized.");
        }

        if (!string.Equals(entity.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Billing settings were modified by another administrator. Please reload and try again.");
        }

        if (request.ActiveEnvironment != entity.ActiveEnvironment && request.ActiveEnvironment == BillingEnvironment.Live)
        {
            throw AppException.Conflict("Live billing environment cannot be activated through general settings updates. Use the controlled Live activation workflow after provider verification is complete.");
        }

        if (request.TaxEnabled)
        {
            throw AppException.Conflict("Operational tax activation is blocked pending legal and accounting confirmation (PD-04).");
        }

        if (!request.IsTaxInclusive)
        {
            throw AppException.Conflict("Tax-exclusive pricing is not supported; approved customer pricing is tax-inclusive (D-08).");
        }

        var beforeEnvironment = entity.ActiveEnvironment;
        var beforeCurrency = entity.DefaultCurrency;
        var beforeTaxEnabled = entity.TaxEnabled;
        var beforeTaxRate = entity.TaxRatePercent;
        var beforeGraceDays = entity.GracePeriodDays;
        var beforeDueDays = entity.DefaultPaymentDueDays;

        entity.Update(
            request.ActiveEnvironment,
            request.AllowManualBilling,
            request.AllowComplimentarySubscriptions,
            request.DefaultCurrency,
            string.Join(',', request.SupportedCurrencies),
            request.TaxEnabled,
            request.TaxRatePercent,
            request.IsTaxInclusive,
            request.TaxLabelEn,
            request.TaxLabelAr,
            request.TaxRegistrationNumber,
            request.LegalBusinessNameEn,
            request.LegalBusinessNameAr,
            request.BillingAddressEn,
            request.BillingAddressAr,
            request.CommercialRegistrationNumber,
            request.SupportBillingEmail,
            request.SupportBillingPhone,
            request.InvoiceNumberPrefix,
            request.ReceiptNumberPrefix,
            request.CreditNoteNumberPrefix,
            request.RefundNumberPrefix,
            request.IncludeYearInDocumentNumber,
            request.DocumentSequencePadding,
            request.DefaultPaymentDueDays,
            request.AllowPartialPayments,
            request.GracePeriodDays,
            request.PaymentRetryIntervalHours,
            request.MaxPaymentRetryAttempts,
            request.EnableCashPayments,
            request.EnableBankTransferPayments,
            request.EnableInstaPayPayments,
            request.EnableMobileWalletPayments,
            request.EnableOtherManualPayments,
            request.BankTransferInstructionsEn,
            request.BankTransferInstructionsAr,
            request.InstaPayInstructionsEn,
            request.InstaPayInstructionsAr,
            request.MobileWalletInstructionsEn,
            request.MobileWalletInstructionsAr,
            string.Join(',', request.RenewalReminderDays),
            string.Join(',', request.TrialEndingReminderDays),
            request.GracePeriodReminderHours,
            request.PriceChangeNoticeMinimumDays,
            currentUserService.UserId);

        var previousValues = new Dictionary<string, object?>
        {
            ["ActiveEnvironment"] = beforeEnvironment.ToString(),
            ["DefaultCurrency"] = beforeCurrency,
            ["TaxEnabled"] = beforeTaxEnabled,
            ["TaxRatePercent"] = beforeTaxRate,
            ["GracePeriodDays"] = beforeGraceDays,
            ["DefaultPaymentDueDays"] = beforeDueDays
        };

        var newValues = new Dictionary<string, object?>
        {
            ["ActiveEnvironment"] = entity.ActiveEnvironment.ToString(),
            ["DefaultCurrency"] = entity.DefaultCurrency,
            ["TaxEnabled"] = entity.TaxEnabled,
            ["TaxRatePercent"] = entity.TaxRatePercent,
            ["GracePeriodDays"] = entity.GracePeriodDays,
            ["DefaultPaymentDueDays"] = entity.DefaultPaymentDueDays,
            ["Version"] = entity.Version
        };

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            if (request.NotificationEvents is { Count: > 0 })
            {
                var existingEvents = await context.BillingNotificationEventConfigs
                    .Where(e => e.BillingSettingsId == entity.Id)
                    .ToDictionaryAsync(e => e.EventKey, StringComparer.Ordinal, ct);

                foreach (var evReq in request.NotificationEvents)
                {
                    if (existingEvents.TryGetValue(evReq.EventKey, out var evEntity))
                    {
                        evEntity.UpdateChannels(evReq.WebInAppEnabled, evReq.EmailEnabled, evReq.MobilePushEnabled);
                    }
                }
            }

            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    Action: HistoryEventKeys.BillingSettingsUpdated,
                    EntityType: "BillingSettings",
                    EntityId: entity.Id.ToString(),
                    PreviousValues: previousValues,
                    NewValues: newValues,
                    EventKey: HistoryEventKeys.BillingSettingsUpdated,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Billing,
                    ResourceNameSnapshot: "Platform Billing Settings",
                    Scope: HistoryScope.Platform),
                saveChanges: false,
                ct: ct);

            await context.SaveChangesAsync(ct);
            await billingSettingsService.IncrementVersionAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Billing settings were modified by another administrator. Please reload and try again.");
        }

        billingSettingsService.InvalidateLocalCache();

        var refreshed = await billingSettingsService.GetAuthoritativeAsync(ct);
        return new BillingSettingsDto(
            refreshed.Id,
            refreshed.ActiveEnvironment,
            refreshed.AllowManualBilling,
            refreshed.AllowComplimentarySubscriptions,
            refreshed.DefaultCurrency,
            refreshed.SupportedCurrencies,
            refreshed.TaxEnabled,
            refreshed.TaxRatePercent,
            refreshed.IsTaxInclusive,
            refreshed.TaxLabelEn,
            refreshed.TaxLabelAr,
            refreshed.TaxRegistrationNumber,
            refreshed.LegalBusinessNameEn,
            refreshed.LegalBusinessNameAr,
            refreshed.BillingAddressEn,
            refreshed.BillingAddressAr,
            refreshed.CommercialRegistrationNumber,
            refreshed.SupportBillingEmail,
            refreshed.SupportBillingPhone,
            refreshed.InvoiceNumberPrefix,
            refreshed.ReceiptNumberPrefix,
            refreshed.CreditNoteNumberPrefix,
            refreshed.RefundNumberPrefix,
            refreshed.IncludeYearInDocumentNumber,
            refreshed.DocumentSequencePadding,
            refreshed.DefaultPaymentDueDays,
            refreshed.AllowPartialPayments,
            refreshed.GracePeriodDays,
            refreshed.PaymentRetryIntervalHours,
            refreshed.MaxPaymentRetryAttempts,
            refreshed.EnableCashPayments,
            refreshed.EnableBankTransferPayments,
            refreshed.EnableInstaPayPayments,
            refreshed.EnableMobileWalletPayments,
            refreshed.EnableOtherManualPayments,
            refreshed.BankTransferInstructionsEn,
            refreshed.BankTransferInstructionsAr,
            refreshed.InstaPayInstructionsEn,
            refreshed.InstaPayInstructionsAr,
            refreshed.MobileWalletInstructionsEn,
            refreshed.MobileWalletInstructionsAr,
            refreshed.RenewalReminderDays,
            refreshed.TrialEndingReminderDays,
            refreshed.GracePeriodReminderHours,
            refreshed.PriceChangeNoticeMinimumDays,
            refreshed.NotificationEvents,
            refreshed.Version,
            refreshed.CreatedAtUtc,
            refreshed.UpdatedAtUtc,
            refreshed.UpdatedByUserId,
            refreshed.ConcurrencyStamp);
    }
}
