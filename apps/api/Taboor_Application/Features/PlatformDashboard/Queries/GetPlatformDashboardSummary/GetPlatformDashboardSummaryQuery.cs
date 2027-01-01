using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.PlatformDashboard.Common;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.Queries.GetCommercialReport;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardSummary;

public sealed record GetPlatformDashboardSummaryQuery(
    string? Period = null,
    string? Environment = null,
    string? Currency = null,
    string? InteractionId = null,
    string? PreviousEnvironment = null) : IRequest<PlatformDashboardSummaryDto>;

public sealed class GetPlatformDashboardSummaryValidator : AbstractValidator<GetPlatformDashboardSummaryQuery>
{
    public GetPlatformDashboardSummaryValidator()
    {
        RuleFor(x => x.Period)
            .Must(p => string.IsNullOrWhiteSpace(p) ||
                (Enum.TryParse<ReportPeriodPreset>(p.Trim(), true, out var preset) &&
                 PlatformDashboardHelpers.AllowedPeriods.Contains(preset)))
            .WithMessage("Period must be one of: Last7Days, Last30Days, Last90Days.");

        RuleFor(x => x.Environment)
            .Must(e => string.IsNullOrWhiteSpace(e) ||
                (Enum.TryParse<BillingEnvironment>(e.Trim(), true, out var env) && Enum.IsDefined(env)))
            .WithMessage("Environment must be either Live or Test.");

        RuleFor(x => x.Currency)
            .Must(c => string.IsNullOrWhiteSpace(c) || (c.Trim().Length == 3 && c.Trim().All(char.IsLetter)))
            .WithMessage("Currency must be a valid 3-letter ISO-4217 code.");

        RuleFor(x => x.InteractionId)
            .MaximumLength(128);

        RuleFor(x => x.InteractionId)
            .Must(id => !string.IsNullOrWhiteSpace(id))
            .When(x => PlatformDashboardHelpers.IsTestEnvironment(x.Environment))
            .WithMessage("InteractionId is required when Environment is Test.");
    }
}

public sealed class GetPlatformDashboardSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IBillingSettingsService billingSettingsService,
    IAuditLogService auditLogService,
    IPlatformSettingsService? platformSettingsService = null)
    : IRequestHandler<GetPlatformDashboardSummaryQuery, PlatformDashboardSummaryDto>
{
    public async Task<PlatformDashboardSummaryDto> Handle(GetPlatformDashboardSummaryQuery request, CancellationToken ct)
    {
        if (!PlatformDashboardHelpers.TryComputeEffectiveUserId(currentUser, out var userId))
            throw AppException.Unauthorized("Authentication is required.");

        var permissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);
        if (!permissions.Contains(Permissions.Dashboard.View))
            throw AppException.Forbidden("You do not have permission to view the platform dashboard.");

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;

        var periodPreset = PlatformDashboardHelpers.ParsePeriod(request.Period);
        var env = PlatformDashboardHelpers.ParseEnvironment(request.Environment, settings.ActiveEnvironment);
        var (currency, currencySupported) = PlatformDashboardHelpers.ResolveCurrency(request.Currency, settings);

        var utcNow = DateTime.UtcNow;
        var resolvedPeriod = ReportDateRangeResolver.Resolve(
            periodPreset,
            null,
            null,
            utcNowOverride: utcNow,
            timeZoneId: loc.DefaultTimeZone);
        var dateRange = PlatformDashboardHelpers.ToDateRangeDto(resolvedPeriod);
        var fromUtc = dateRange.FromUtc;
        var toUtc = dateRange.ToUtc;

        var isTestPreview = env == BillingEnvironment.Test;

        // 1. Active Tenants (Stock) — requires Platform.Tenants.View
        DashboardWidgetEnvelope<int?>? activeTenants = null;
        if (permissions.Contains(Permissions.Tenants.View))
        {
            try
            {
                var count = await context.Tenants
                    .AsNoTracking()
                    .CountAsync(t => !t.IsDeleted && t.Status == TenantStatus.Active, ct);

                activeTenants = new DashboardWidgetEnvelope<int?>(
                    count == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    count,
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                activeTenants = new DashboardWidgetEnvelope<int?>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
        }

        // 2 & 3. Active Paid Subscriptions & Active Trials (Stock) — requires Platform.Subscriptions.View
        DashboardWidgetEnvelope<int?>? activePaidSubscriptions = null;
        DashboardWidgetEnvelope<int?>? activeTrials = null;
        if (permissions.Contains(Permissions.Subscriptions.View))
        {
            try
            {
                // Authoritative DB invariant: UX_TenantSubscriptions_Tenant_ActiveOrTrialing
                var paidCount = await context.TenantSubscriptions
                    .AsNoTracking()
                    .CountAsync(s => !s.Tenant.IsDeleted
                        && s.Status == SubscriptionStatus.Active
                        && s.StartDate <= utcNow
                        && s.EndDate > utcNow
                        && s.AgreedPrice > 0m, ct);

                activePaidSubscriptions = new DashboardWidgetEnvelope<int?>(
                    paidCount == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    paidCount,
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                activePaidSubscriptions = new DashboardWidgetEnvelope<int?>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }

            try
            {
                var trialCount = await context.TenantSubscriptions
                    .AsNoTracking()
                    .CountAsync(s => !s.Tenant.IsDeleted
                        && s.Status == SubscriptionStatus.Trialing
                        && s.StartDate <= utcNow
                        && (s.TrialEndsAt ?? s.EndDate) > utcNow, ct);

                activeTrials = new DashboardWidgetEnvelope<int?>(
                    trialCount == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    trialCount,
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                activeTrials = new DashboardWidgetEnvelope<int?>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
        }

        // 4. MRCV (Stock, per currency — never sums distinct currencies) — requires Platform.Reports.ViewCommercial
        DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? mrcv = null;
        if (permissions.Contains(Permissions.Reports.ViewCommercial))
        {
            try
            {
                var activePaidRows = await context.TenantSubscriptions
                    .AsNoTracking()
                    .Where(s => !s.Tenant.IsDeleted
                        && s.Status == SubscriptionStatus.Active
                        && s.StartDate <= utcNow
                        && s.EndDate > utcNow
                        && s.AgreedPrice > 0m)
                    .Select(s => new { s.Currency, s.AgreedPrice, s.BillingCycle, s.Status })
                    .ToListAsync(ct);

                var perCurrency = activePaidRows
                    .GroupBy(s => BillingMoney.NormalizeCurrency(s.Currency))
                    .Select(g => new CurrencyMetricValueDto(
                        g.Key,
                        Math.Round(
                            g.Sum(x => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(
                                x.AgreedPrice, x.BillingCycle, x.Status)),
                            2,
                            MidpointRounding.AwayFromZero)))
                    .OrderBy(x => x.Currency, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                mrcv = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    perCurrency.Count == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    perCurrency,
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                mrcv = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
        }

        // 5 & 6. Net Collections (Flow) & Outstanding Balance (Stock) — requires Platform.Billing.View
        DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? netCollections = null;
        DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? outstandingBalance = null;
        if (permissions.Contains(Permissions.Billing.View))
        {
            var (liveAvailable, gatewayCheckFailed) = env == BillingEnvironment.Live
                ? await PlatformDashboardHelpers.TryCheckLiveGatewayAvailabilityAsync(context, ct)
                : (true, false);

            if (gatewayCheckFailed)
            {
                netCollections = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
                outstandingBalance = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
            else if (!liveAvailable)
            {
                netCollections = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Unavailable, null, DashboardReasonCodes.LiveModeDisabled, utcNow);
                outstandingBalance = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Unavailable, null, DashboardReasonCodes.LiveModeDisabled, utcNow);
            }
            else if (!currencySupported)
            {
                netCollections = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Unavailable, null, DashboardReasonCodes.UnsupportedCurrency, utcNow);
                outstandingBalance = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                    DashboardWidgetStates.Unavailable, null, DashboardReasonCodes.UnsupportedCurrency, utcNow);
            }
            else
            {
                var auditOk = true;
                if (isTestPreview)
                {
                    var prevEnv = string.IsNullOrWhiteSpace(request.PreviousEnvironment)
                        ? "None"
                        : request.PreviousEnvironment.Trim();
                    auditOk = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
                        auditLogService, userId, "summary", request.InteractionId, prevEnv, ct, context);
                }

                if (!auditOk)
                {
                    netCollections = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                        DashboardWidgetStates.Error, null, DashboardReasonCodes.AuditPersistenceFailed, utcNow);
                    outstandingBalance = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                        DashboardWidgetStates.Error, null, DashboardReasonCodes.AuditPersistenceFailed, utcNow);
                }
                else
                {
                    try
                    {
                        var grossCollections = await context.BillingPayments
                            .AsNoTracking()
                            .Where(p => p.Environment == env
                                && p.Currency == currency
                                && p.WorkflowType != BillingWorkflowType.Complimentary
                                && p.WorkflowType != BillingWorkflowType.FreePlan
                                && (p.Status == PaymentStatus.Succeeded
                                    || p.Status == PaymentStatus.PartiallyRefunded
                                    || p.Status == PaymentStatus.Refunded)
                                && (p.PaidAtUtc ?? p.CreatedAtUtc) >= fromUtc
                                && (p.PaidAtUtc ?? p.CreatedAtUtc) < toUtc)
                            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

                        var confirmedRefunds = await context.BillingRefunds
                            .AsNoTracking()
                            .Where(r => r.Environment == env
                                && r.Currency == currency
                                && r.Status == RefundStatus.Confirmed
                                && r.ConfirmedAtUtc >= fromUtc
                                && r.ConfirmedAtUtc < toUtc)
                            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

                        // Preserved Phase 11 formula: Net Collections = Gross Collections - Confirmed Refunds
                        var net = BillingMoney.Round(BillingMoney.Round(grossCollections) - BillingMoney.Round(confirmedRefunds));
                        netCollections = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                            DashboardWidgetStates.Available,
                            [new CurrencyMetricValueDto(currency, net)],
                            DataAsOfUtc: utcNow);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        netCollections = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                            DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
                    }

                    try
                    {
                        var outstanding = await context.BillingInvoices
                            .AsNoTracking()
                            .Where(i => i.Environment == env
                                && i.Currency == currency
                                && (i.Status == InvoiceStatus.Unpaid
                                    || i.Status == InvoiceStatus.PartiallyPaid
                                    || i.Status == InvoiceStatus.Overdue))
                            .SumAsync(i => (decimal?)i.OutstandingBalance, ct) ?? 0m;

                        outstandingBalance = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                            DashboardWidgetStates.Available,
                            [new CurrencyMetricValueDto(currency, BillingMoney.Round(outstanding))],
                            DataAsOfUtc: utcNow);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        outstandingBalance = new DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>(
                            DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
                    }
                }
            }
        }

        return new PlatformDashboardSummaryDto(
            GeneratedAtUtc: utcNow,
            Period: periodPreset.ToString(),
            Environment: env.ToString(),
            Currency: currency,
            IsTestPreview: isTestPreview,
            DateRange: dateRange,
            ActiveTenants: activeTenants,
            ActivePaidSubscriptions: activePaidSubscriptions,
            ActiveTrials: activeTrials,
            MonthlyRecurringContractedValue: mrcv,
            NetCollections: netCollections,
            OutstandingBalance: outstandingBalance);
    }
}
