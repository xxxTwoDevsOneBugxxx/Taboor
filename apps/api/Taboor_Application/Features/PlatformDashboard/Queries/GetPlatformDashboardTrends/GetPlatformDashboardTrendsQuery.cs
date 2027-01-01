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
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardTrends;

public sealed record GetPlatformDashboardTrendsQuery(
    string? Period = null,
    string? Environment = null,
    string? Currency = null,
    string? InteractionId = null,
    string? PreviousEnvironment = null) : IRequest<PlatformDashboardTrendsDto>;

public sealed class GetPlatformDashboardTrendsValidator : AbstractValidator<GetPlatformDashboardTrendsQuery>
{
    public GetPlatformDashboardTrendsValidator()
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

public sealed class GetPlatformDashboardTrendsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IBillingSettingsService billingSettingsService,
    IAuditLogService auditLogService,
    IPlatformSettingsService? platformSettingsService = null)
    : IRequestHandler<GetPlatformDashboardTrendsQuery, PlatformDashboardTrendsDto>
{
    public async Task<PlatformDashboardTrendsDto> Handle(GetPlatformDashboardTrendsQuery request, CancellationToken ct)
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
            periodPreset, null, null, utcNowOverride: utcNow, timeZoneId: loc.DefaultTimeZone);
        var dateRange = PlatformDashboardHelpers.ToDateRangeDto(resolvedPeriod);
        var tz = ReportDateRangeResolver.ResolveTimeZone(resolvedPeriod.TimeZoneId);
        var isTestPreview = env == BillingEnvironment.Test;

        var days = Enumerable.Range(0, dateRange.EndDate.DayNumber - dateRange.StartDate.DayNumber + 1)
            .Take(90)
            .Select(offset => dateRange.StartDate.AddDays(offset))
            .ToList();

        // 1. Tenant Growth — requires Platform.Reports.ViewTenants
        DashboardWidgetEnvelope<DashboardTrendSeriesDto>? tenantGrowth = null;
        if (permissions.Contains(Permissions.Reports.ViewTenants))
        {
            try
            {
                var tenantBuckets = await context.Tenants
                    .AsNoTracking()
                    .Where(t => !t.IsDeleted && t.CreatedAt >= dateRange.FromUtc && t.CreatedAt < dateRange.ToUtc)
                    .GroupBy(t => new
                    {
                        t.CreatedAt.Year,
                        t.CreatedAt.Month,
                        t.CreatedAt.Day,
                        t.CreatedAt.Hour,
                        Quarter = t.CreatedAt.Minute / 15
                    })
                    .Select(g => new
                    {
                        g.Key.Year,
                        g.Key.Month,
                        g.Key.Day,
                        g.Key.Hour,
                        g.Key.Quarter,
                        Count = g.Count()
                    })
                    .ToListAsync(ct);

                var totalTenants = tenantBuckets.Sum(b => b.Count);
                var byDay = tenantBuckets
                    .GroupBy(b => ReportDateRangeResolver.ToZoneDate(
                        new DateTime(b.Year, b.Month, b.Day, b.Hour, b.Quarter * 15, 0, DateTimeKind.Utc), tz))
                    .ToDictionary(g => g.Key, g => g.Sum(x => x.Count));

                var points = days
                    .Select(d => new DashboardTrendPointDto(
                        d.ToString("yyyy-MM-dd"),
                        d.ToString("MM/dd"),
                        byDay.TryGetValue(d, out var count) ? count : 0m))
                    .ToList();

                tenantGrowth = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                    totalTenants == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    new DashboardTrendSeriesDto("tenantGrowth", "Tenant Growth", "line", points, Unit: "tenants"),
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                tenantGrowth = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
        }

        // 2. Collections Trend — requires Platform.Billing.View
        DashboardWidgetEnvelope<DashboardTrendSeriesDto>? collectionsTrend = null;
        if (permissions.Contains(Permissions.Billing.View))
        {
            var (liveAvailable, gatewayCheckFailed) = env == BillingEnvironment.Live
                ? await PlatformDashboardHelpers.TryCheckLiveGatewayAvailabilityAsync(context, ct)
                : (true, false);

            if (gatewayCheckFailed)
            {
                collectionsTrend = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
            else if (!liveAvailable)
            {
                collectionsTrend = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                    DashboardWidgetStates.Unavailable, null, DashboardReasonCodes.LiveModeDisabled, utcNow);
            }
            else if (!currencySupported)
            {
                collectionsTrend = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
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
                        auditLogService, userId, "trends", request.InteractionId, prevEnv, ct, context);
                }

                if (!auditOk)
                {
                    collectionsTrend = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                        DashboardWidgetStates.Error, null, DashboardReasonCodes.AuditPersistenceFailed, utcNow);
                }
                else
                {
                    try
                    {
                        var paymentBuckets = await context.BillingPayments
                            .AsNoTracking()
                            .Where(p => p.Environment == env
                                && p.Currency == currency
                                && p.WorkflowType != BillingWorkflowType.Complimentary
                                && p.WorkflowType != BillingWorkflowType.FreePlan
                                && (p.Status == PaymentStatus.Succeeded
                                    || p.Status == PaymentStatus.PartiallyRefunded
                                    || p.Status == PaymentStatus.Refunded)
                                && (p.PaidAtUtc ?? p.CreatedAtUtc) >= dateRange.FromUtc
                                && (p.PaidAtUtc ?? p.CreatedAtUtc) < dateRange.ToUtc)
                            .GroupBy(p => new
                            {
                                (p.PaidAtUtc ?? p.CreatedAtUtc).Year,
                                (p.PaidAtUtc ?? p.CreatedAtUtc).Month,
                                (p.PaidAtUtc ?? p.CreatedAtUtc).Day,
                                (p.PaidAtUtc ?? p.CreatedAtUtc).Hour,
                                Quarter = (p.PaidAtUtc ?? p.CreatedAtUtc).Minute / 15
                            })
                            .Select(g => new
                            {
                                g.Key.Year,
                                g.Key.Month,
                                g.Key.Day,
                                g.Key.Hour,
                                g.Key.Quarter,
                                Total = g.Sum(x => x.Amount),
                                Count = g.Count()
                            })
                            .ToListAsync(ct);

                        var refundBuckets = await context.BillingRefunds
                            .AsNoTracking()
                            .Where(r => r.Environment == env
                                && r.Currency == currency
                                && r.Status == RefundStatus.Confirmed
                                && r.ConfirmedAtUtc >= dateRange.FromUtc
                                && r.ConfirmedAtUtc < dateRange.ToUtc)
                            .GroupBy(r => new
                            {
                                r.ConfirmedAtUtc!.Value.Year,
                                r.ConfirmedAtUtc!.Value.Month,
                                r.ConfirmedAtUtc!.Value.Day,
                                r.ConfirmedAtUtc!.Value.Hour,
                                Quarter = r.ConfirmedAtUtc!.Value.Minute / 15
                            })
                            .Select(g => new
                            {
                                g.Key.Year,
                                g.Key.Month,
                                g.Key.Day,
                                g.Key.Hour,
                                g.Key.Quarter,
                                Total = g.Sum(x => x.Amount),
                                Count = g.Count()
                            })
                            .ToListAsync(ct);

                        var grossByDay = paymentBuckets
                            .GroupBy(p => ReportDateRangeResolver.ToZoneDate(
                                new DateTime(p.Year, p.Month, p.Day, p.Hour, p.Quarter * 15, 0, DateTimeKind.Utc), tz))
                            .ToDictionary(g => g.Key, g => g.Sum(x => x.Total));

                        var refundByDay = refundBuckets
                            .GroupBy(r => ReportDateRangeResolver.ToZoneDate(
                                new DateTime(r.Year, r.Month, r.Day, r.Hour, r.Quarter * 15, 0, DateTimeKind.Utc), tz))
                            .ToDictionary(g => g.Key, g => g.Sum(x => x.Total));

                        var points = days
                            .Select(d =>
                            {
                                var gross = grossByDay.TryGetValue(d, out var g) ? g : 0m;
                                var refAmt = refundByDay.TryGetValue(d, out var r) ? r : 0m;
                                return new DashboardTrendPointDto(
                                    d.ToString("yyyy-MM-dd"),
                                    d.ToString("MM/dd"),
                                    BillingMoney.Round(BillingMoney.Round(gross) - BillingMoney.Round(refAmt)));
                            })
                            .ToList();

                        var hasAny = paymentBuckets.Any(b => b.Count > 0) || refundBuckets.Any(b => b.Count > 0);
                        collectionsTrend = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                            hasAny ? DashboardWidgetStates.Available : DashboardWidgetStates.Empty,
                            new DashboardTrendSeriesDto(
                                "collectionsTrend",
                                "Collections Trend",
                                "line",
                                points,
                                Unit: "currency",
                                Currency: currency),
                            DataAsOfUtc: utcNow);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        collectionsTrend = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                            DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
                    }
                }
            }
        }

        // 3. Subscription Distribution — requires Platform.Reports.ViewSubscriptions
        DashboardWidgetEnvelope<DashboardTrendSeriesDto>? subscriptionDistribution = null;
        if (permissions.Contains(Permissions.Reports.ViewSubscriptions))
        {
            try
            {
                var statusBuckets = await context.TenantSubscriptions
                    .AsNoTracking()
                    .Where(s => !s.Tenant.IsDeleted)
                    .Select(s =>
                        s.Status == SubscriptionStatus.Active && s.EndDate <= utcNow
                            ? SubscriptionStatus.Expired
                            : s.Status == SubscriptionStatus.Trialing && (s.TrialEndsAt ?? s.EndDate) <= utcNow
                                ? SubscriptionStatus.Expired
                                : s.Status)
                    .GroupBy(status => status)
                    .Select(g => new { Status = g.Key, Count = g.Count() })
                    .OrderBy(x => x.Status)
                    .ToListAsync(ct);

                var grouped = statusBuckets
                    .Select(g => new DashboardTrendPointDto(
                        g.Status.ToString(),
                        g.Status.ToString(),
                        g.Count))
                    .ToList();

                subscriptionDistribution = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                    grouped.Count == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    new DashboardTrendSeriesDto(
                        "subscriptionDistribution",
                        "Subscription Distribution",
                        "donut",
                        grouped,
                        Unit: "subscriptions"),
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                subscriptionDistribution = new DashboardWidgetEnvelope<DashboardTrendSeriesDto>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
        }

        return new PlatformDashboardTrendsDto(
            GeneratedAtUtc: utcNow,
            Period: periodPreset.ToString(),
            Environment: env.ToString(),
            Currency: currency,
            IsTestPreview: isTestPreview,
            DateRange: dateRange,
            TenantGrowth: tenantGrowth,
            CollectionsTrend: collectionsTrend,
            SubscriptionDistribution: subscriptionDistribution);
    }
}
