using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Reports.Queries.GetCommercialReport;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Reports.Queries.GetReportsLanding;

public sealed record GetReportsLandingQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true) : IRequest<ReportsLandingDto>;

public sealed class GetReportsLandingQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IFeatureRegistry featureRegistry,
    IReportLocalizer localizer,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetReportsLandingQuery, ReportsLandingDto>
{
    public async Task<ReportsLandingDto> Handle(GetReportsLandingQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var isAdmin = await permissionService.IsPlatformAdminAsync(userId, ct);
        var perms = isAdmin
            ? null
            : await permissionService.GetEffectivePermissionsAsync(userId, ct);

        bool Has(string perm) => isAdmin || (perms is not null && perms.Contains(perm));

        if (!Has(Permissions.Reports.View))
        {
            throw AppException.Forbidden("Missing Platform.Reports.View permission.");
        }

        var utcNow = DateTime.UtcNow;
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, utcNow, loc.DefaultTimeZone);
        var canCompare = request.Compare && period.CanCompare;
        var isArabic = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            .Equals("ar", StringComparison.OrdinalIgnoreCase);

        static decimal? ComputeTrend(int current, int previous)
        {
            if (previous <= 0) return null;
            return Math.Round(((decimal)(current - previous) / previous) * 100m, 1, MidpointRounding.AwayFromZero);
        }

        static decimal? ComputeDecimalTrend(decimal current, decimal previous)
        {
            if (previous <= 0m) return null;
            return Math.Round(((current - previous) / previous) * 100m, 1, MidpointRounding.AwayFromZero);
        }

        static IReadOnlyList<decimal> BucketCounts(
            IReadOnlyList<DateTime> timestampsUtc,
            ResolvedReportPeriod resolved,
            bool arabic)
        {
            var earliest = timestampsUtc.Count > 0
                ? ReportDateRangeResolver.ToCairoDate(timestampsUtc.Min())
                : resolved.EndDateCairo.AddDays(-29);
            var buckets = ReportTimeSeriesHelper.BuildBuckets(resolved, earliest, arabic);
            if (buckets.Count == 0) return [];
            var dates = timestampsUtc.Select(ReportDateRangeResolver.ToCairoDate).ToList();
            return buckets
                .Select(b => (decimal)dates.Count(d => d >= b.StartCairo && d <= b.EndCairo))
                .ToList();
        }

        static bool HasMeaningfulTrend(IReadOnlyList<decimal> points)
        {
            if (points.Count < 2) return false;
            var nonZeroCount = points.Count(v => v > 0m);
            var distinctCount = points.Distinct().Count();
            return nonZeroCount >= 2 && distinctCount >= 2;
        }

        var cards = new List<ReportLandingCardDto>();

        if (Has(Permissions.Reports.ViewTenants))
        {
            var tenants = await context.Tenants.AsNoTracking()
                .Where(t => !t.IsDeleted)
                .Select(t => new { t.Status, t.CreatedAt })
                .ToListAsync(ct);

            var total = tenants.Count;
            var active = tenants.Count(t => t.Status == TenantStatus.Active);
            var pending = tenants.Count(t => t.Status == TenantStatus.Pending);
            var suspended = tenants.Count(t => t.Status == TenantStatus.Suspended);

            decimal? trend = null;
            if (canCompare && period.StartUtc.HasValue && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue)
            {
                var curr = tenants.Count(t => t.CreatedAt >= period.StartUtc.Value && t.CreatedAt <= period.EndUtc);
                var prev = tenants.Count(t => t.CreatedAt >= period.PreviousStartUtc.Value && t.CreatedAt < period.PreviousEndUtc.Value);
                trend = ComputeTrend(curr, prev);
            }

            var spark = BucketCounts(tenants.Select(t => t.CreatedAt).ToList(), period, isArabic);
            var chartType = HasMeaningfulTrend(spark) ? "area" : "segmented";
            var segments = new List<ReportLandingSegmentDto>
            {
                new(localizer.Get("Kpi.ActiveCompanies"), active, "success"),
                new(localizer.Get("Kpi.PendingCompanies"), pending, "warning"),
                new(localizer.Get("Kpi.SuspendedCompanies"), suspended, "danger"),
            };

            cards.Add(new ReportLandingCardDto(
                "tenants",
                "/platform-reports/tenants",
                localizer.Get("Reports.Tenants.Title"),
                localizer.Get("Reports.Tenants.Description"),
                localizer.Get("Kpi.TotalCompanies"),
                total.ToString("N0"),
                localizer.Get("Kpi.ActiveCompanies"),
                active.ToString("N0"),
                trend,
                spark,
                chartType,
                [
                    new(localizer.Get("Kpi.ActiveCompanies"), active.ToString("N0"), active, "number"),
                    new(localizer.Get("Kpi.PendingCompanies"), pending.ToString("N0"), pending, "number"),
                    new(localizer.Get("Kpi.SuspendedCompanies"), suspended.ToString("N0"), suspended, "number"),
                ],
                canCompare,
                total,
                "number",
                segments));
        }

        if (Has(Permissions.Reports.ViewSubscriptions))
        {
            var subs = await context.TenantSubscriptions.AsNoTracking()
                .Where(s => !s.Tenant.IsDeleted)
                .Select(s => new { s.Status, s.EndDate, s.TrialEndsAt, s.CreatedAt })
                .ToListAsync(ct);

            var activeSubs = subs.Count(s => s.Status == SubscriptionStatus.Active && s.EndDate > utcNow);
            var trialingSubs = subs.Count(s => s.Status == SubscriptionStatus.Trialing && (s.TrialEndsAt ?? s.EndDate) > utcNow);
            var soonCutoff = utcNow.AddDays(7);
            var expiringSoon = subs.Count(s =>
                (s.Status == SubscriptionStatus.Active && s.EndDate > utcNow && s.EndDate <= soonCutoff) ||
                (s.Status == SubscriptionStatus.Trialing && (s.TrialEndsAt ?? s.EndDate) > utcNow && (s.TrialEndsAt ?? s.EndDate) <= soonCutoff));
            var expiredSubs = subs.Count(s =>
                s.Status == SubscriptionStatus.Expired ||
                ((s.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing) &&
                 (s.Status == SubscriptionStatus.Trialing ? (s.TrialEndsAt ?? s.EndDate) : s.EndDate) <= utcNow));

            decimal? trend = null;
            if (canCompare && period.StartUtc.HasValue && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue)
            {
                var curr = subs.Count(s => s.CreatedAt >= period.StartUtc.Value && s.CreatedAt <= period.EndUtc);
                var prev = subs.Count(s => s.CreatedAt >= period.PreviousStartUtc.Value && s.CreatedAt < period.PreviousEndUtc.Value);
                trend = ComputeTrend(curr, prev);
            }

            var spark = BucketCounts(subs.Select(s => s.CreatedAt).ToList(), period, isArabic);
            var chartType = HasMeaningfulTrend(spark) ? "area" : "segmented";
            var segments = new List<ReportLandingSegmentDto>
            {
                new(localizer.Get("Kpi.ActiveSubscriptions"), activeSubs, "primary"),
                new(localizer.Get("Kpi.TrialingSubscriptions"), trialingSubs, "warning"),
                new(localizer.Get("Kpi.ExpiredSubscriptions"), expiredSubs, "muted"),
            };

            cards.Add(new ReportLandingCardDto(
                "subscriptions",
                "/platform-reports/subscriptions",
                localizer.Get("Reports.Subscriptions.Title"),
                localizer.Get("Reports.Subscriptions.Description"),
                localizer.Get("Kpi.ActiveSubscriptions"),
                activeSubs.ToString("N0"),
                localizer.Get("Kpi.TrialingSubscriptions"),
                trialingSubs.ToString("N0"),
                trend,
                spark,
                chartType,
                [
                    new(localizer.Get("Kpi.TrialingSubscriptions"), trialingSubs.ToString("N0"), trialingSubs, "number"),
                    new(localizer.Get("Kpi.ExpiringSoon"), expiringSoon.ToString("N0"), expiringSoon, "number"),
                    new(localizer.Get("Kpi.ExpiredSubscriptions"), expiredSubs.ToString("N0"), expiredSubs, "number"),
                ],
                canCompare,
                activeSubs,
                "number",
                segments));
        }

        if (Has(Permissions.Reports.ViewPlans))
        {
            var plans = await context.Plans.AsNoTracking()
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Name, p.IsActive })
                .ToListAsync(ct);

            var activePlans = plans.Count(p => p.IsActive);
            var inactivePlans = plans.Count - activePlans;
            var totalPlans = plans.Count;
            var activeSubCountsByPlan = await context.TenantSubscriptions.AsNoTracking()
                .Where(s => !s.Tenant.IsDeleted && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing) && s.EndDate > utcNow)
                .GroupBy(s => s.PlanId)
                .Select(g => new { PlanId = g.Key, Count = g.Count() })
                .ToListAsync(ct);

            var countLookup = activeSubCountsByPlan.ToDictionary(x => x.PlanId, x => (decimal)x.Count);
            var barPoints = plans.Count > 0
                ? plans.Select(p => countLookup.GetValueOrDefault(p.Id, 0m)).ToList()
                : [];
            var hasMultiBar = barPoints.Count(v => v > 0m) >= 2;
            var totalSubscribing = activeSubCountsByPlan.Sum(x => x.Count);
            var topPlan = activeSubCountsByPlan.OrderByDescending(x => x.Count).FirstOrDefault();
            var mostPopularName = topPlan is not null
                ? (plans.FirstOrDefault(p => p.Id == topPlan.PlanId)?.Name ?? "—")
                : "—";

            var segments = new List<ReportLandingSegmentDto>
            {
                new(localizer.Get("Kpi.ActivePlans"), activePlans, "primary"),
                new(localizer.Get("Kpi.TotalPlans"), inactivePlans, "muted"),
            };

            cards.Add(new ReportLandingCardDto(
                "plans",
                "/platform-reports/plans",
                localizer.Get("Reports.Plans.Title"),
                localizer.Get("Reports.Plans.Description"),
                localizer.Get("Kpi.ActivePlans"),
                activePlans.ToString("N0"),
                localizer.Get("Kpi.TotalPlans"),
                totalPlans.ToString("N0"),
                null,
                barPoints,
                hasMultiBar ? "bar" : "segmented",
                [
                    new(localizer.Get("Kpi.TotalPlans"), totalPlans.ToString("N0"), totalPlans, "number"),
                    new(localizer.Get("Kpi.MostPopularPlan"), mostPopularName, null, "text"),
                    new(localizer.Get("Kpi.ActiveSubscriptions"), totalSubscribing.ToString("N0"), totalSubscribing, "number"),
                ],
                false,
                activePlans,
                "number",
                segments));
        }

        if (Has(Permissions.Reports.ViewUsers))
        {
            var users = await context.ApplicationUsers.AsNoTracking()
                .Where(u => !u.IsDeleted)
                .Select(u => new { u.IsActivated, u.IsBlocked, u.CreatedAt })
                .ToListAsync(ct);

            var totalUsers = users.Count;
            var activeUsers = users.Count(u => u.IsActivated && !u.IsBlocked);
            var blockedUsers = users.Count(u => u.IsBlocked);
            var pendingInvites = await context.UserInvitations.AsNoTracking()
                .CountAsync(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > utcNow, ct);

            decimal? trend = null;
            if (canCompare && period.StartUtc.HasValue && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue)
            {
                var curr = users.Count(u => u.CreatedAt >= period.StartUtc.Value && u.CreatedAt <= period.EndUtc);
                var prev = users.Count(u => u.CreatedAt >= period.PreviousStartUtc.Value && u.CreatedAt < period.PreviousEndUtc.Value);
                trend = ComputeTrend(curr, prev);
            }

            var spark = BucketCounts(users.Select(u => u.CreatedAt).ToList(), period, isArabic);
            var chartType = HasMeaningfulTrend(spark) ? "area" : "segmented";
            var segments = new List<ReportLandingSegmentDto>
            {
                new(localizer.Get("Kpi.ActiveAccounts"), activeUsers, "success"),
                new(localizer.Get("Kpi.PendingInvitations"), pendingInvites, "warning"),
                new(localizer.Get("Kpi.BlockedUsers"), blockedUsers, "danger"),
            };

            cards.Add(new ReportLandingCardDto(
                "users",
                "/platform-reports/users",
                localizer.Get("Reports.Users.Title"),
                localizer.Get("Reports.Users.Description"),
                localizer.Get("Kpi.TotalUsers"),
                totalUsers.ToString("N0"),
                localizer.Get("Kpi.ActiveAccounts"),
                activeUsers.ToString("N0"),
                trend,
                spark,
                chartType,
                [
                    new(localizer.Get("Kpi.ActiveAccounts"), activeUsers.ToString("N0"), activeUsers, "number"),
                    new(localizer.Get("Kpi.PendingInvitations"), pendingInvites.ToString("N0"), pendingInvites, "number"),
                    new(localizer.Get("Kpi.BlockedUsers"), blockedUsers.ToString("N0"), blockedUsers, "number"),
                ],
                canCompare,
                totalUsers,
                "number",
                segments));
        }

        if (Has(Permissions.Reports.ViewFeatures))
        {
            var available = featureRegistry.All.Count(f => f.LifecycleStatus == FeatureLifecycleStatus.Available);
            var planned = featureRegistry.All.Count(f => f.LifecycleStatus == FeatureLifecycleStatus.Planned);
            var restrictedGlobal = await context.GlobalFeatureFlags.AsNoTracking()
                .CountAsync(g => g.RestrictionMode != FeatureRestrictionMode.None && (!g.ExpiresAt.HasValue || g.ExpiresAt.Value > utcNow), ct);
            var activeOverrides = await context.FeatureOverrides.AsNoTracking()
                .Where(o => o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > utcNow))
                .Select(o => o.Scope)
                .ToListAsync(ct);

            var tenantOverrides = activeOverrides.Count(s => s == FeatureOverrideScope.Tenant);
            var branchOverrides = activeOverrides.Count(s => s == FeatureOverrideScope.Branch);
            var barPoints = new List<decimal> { available, planned, restrictedGlobal, tenantOverrides, branchOverrides };
            var segments = new List<ReportLandingSegmentDto>
            {
                new(localizer.Get("Kpi.AvailableFeatures"), available, "primary"),
                new(localizer.Get("Kpi.PlannedFeatures"), planned, "muted"),
                new(localizer.Get("Kpi.RestrictedFeatures"), restrictedGlobal, "danger"),
            };

            cards.Add(new ReportLandingCardDto(
                "features",
                "/platform-reports/features",
                localizer.Get("Reports.Features.Title"),
                localizer.Get("Reports.Features.Description"),
                localizer.Get("Kpi.AvailableFeatures"),
                available.ToString("N0"),
                localizer.Get("Kpi.TenantOverrides"),
                activeOverrides.Count.ToString("N0"),
                null,
                barPoints,
                "segmented",
                [
                    new(localizer.Get("Kpi.PlannedFeatures"), planned.ToString("N0"), planned, "number"),
                    new(localizer.Get("Kpi.RestrictedFeatures"), restrictedGlobal.ToString("N0"), restrictedGlobal, "number"),
                    new(localizer.Get("Kpi.TenantOverrides"), activeOverrides.Count.ToString("N0"), activeOverrides.Count, "number"),
                ],
                false,
                available,
                "number",
                segments));
        }

        if (Has(Permissions.Reports.ViewCommercial))
        {
            var allPaidSubs = await context.TenantSubscriptions.AsNoTracking()
                .Where(s => !s.Tenant.IsDeleted && s.Status == SubscriptionStatus.Active)
                .Select(s => new { s.TenantId, s.PlanId, s.AgreedPrice, s.BillingCycle, s.StartDate, s.EndDate, s.CreatedAt })
                .ToListAsync(ct);

            var activePaid = allPaidSubs
                .Where(s => s.EndDate > utcNow)
                .GroupBy(s => s.TenantId)
                .Select(g => g.OrderByDescending(x => x.StartDate).ThenByDescending(x => x.CreatedAt).First())
                .ToList();

            var mrcv = Math.Round(
                activePaid.Sum(s => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active)),
                2, MidpointRounding.AwayFromZero);

            var newContracted = period.StartUtc.HasValue
                ? Math.Round(
                    allPaidSubs
                        .Where(s => s.StartDate >= period.StartUtc.Value && s.StartDate <= period.EndUtc)
                        .Sum(s => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active)),
                    2, MidpointRounding.AwayFromZero)
                : mrcv;

            decimal? trend = null;
            if (canCompare && period.StartUtc.HasValue && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue)
            {
                var currVal = allPaidSubs
                    .Where(s => s.StartDate >= period.StartUtc.Value && s.StartDate <= period.EndUtc)
                    .Sum(s => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active));
                var prevVal = allPaidSubs
                    .Where(s => s.StartDate >= period.PreviousStartUtc.Value && s.StartDate < period.PreviousEndUtc.Value)
                    .Sum(s => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active));
                trend = ComputeDecimalTrend(currVal, prevVal);
            }

            var earliest = allPaidSubs.Count > 0
                ? ReportDateRangeResolver.ToCairoDate(allPaidSubs.Min(s => s.StartDate))
                : period.EndDateCairo.AddDays(-29);
            var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, isArabic);
            var barPoints = buckets.Select(b =>
            {
                var sum = allPaidSubs
                    .Where(s =>
                    {
                        var d = ReportDateRangeResolver.ToCairoDate(s.StartDate);
                        return d >= b.StartCairo && d <= b.EndCairo;
                    })
                    .Sum(s => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active));
                return Math.Round(sum, 2, MidpointRounding.AwayFromZero);
            }).ToList();

            // If time buckets don't have >= 2 non-zero bars, fall back to contracted value distribution across plans
            var chartType = barPoints.Count(v => v > 0m) >= 2 ? "bar" : "segmented";
            if (chartType != "bar")
            {
                var byPlan = activePaid
                    .GroupBy(s => s.PlanId)
                    .Select(g => Math.Round(
                        g.Sum(s => GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active)),
                        2, MidpointRounding.AwayFromZero))
                    .Where(v => v > 0m)
                    .ToList();
                if (byPlan.Count >= 2)
                {
                    barPoints = byPlan;
                    chartType = "bar";
                }
            }

            var arcv = Math.Round(mrcv * 12m, 2, MidpointRounding.AwayFromZero);

            cards.Add(new ReportLandingCardDto(
                "commercial",
                "/platform-reports/commercial",
                localizer.Get("Reports.Commercial.Title"),
                localizer.Get("Reports.Commercial.Description"),
                localizer.Get("Kpi.Mrcv"),
                $"EGP {mrcv:N2}",
                localizer.Get("Kpi.Arcv"),
                $"EGP {arcv:N2}",
                trend,
                barPoints,
                chartType,
                [
                    new(localizer.Get("Kpi.Arcv"), $"EGP {arcv:N2}", arcv, "currency"),
                    new(localizer.Get("Kpi.NewContractedValue"), $"EGP {newContracted:N2}", newContracted, "currency"),
                    new(localizer.Get("Kpi.ActiveSubscriptions"), activePaid.Count.ToString("N0"), activePaid.Count, "number"),
                ],
                canCompare,
                mrcv,
                "currency"));
        }

        if (Has(Permissions.Support.ViewReports))
        {
            var tickets = await context.SupportTickets
                .AsNoTracking()
                .Where(t => !t.MergedIntoTicketId.HasValue)
                .Select(t => new { t.Status, t.CreatedAtUtc, t.FirstResponseBreached, t.ResolutionBreached, t.IsArchived })
                .ToListAsync(ct);

            var periodTickets = tickets
                .Where(t => (!period.StartUtc.HasValue || t.CreatedAtUtc >= period.StartUtc.Value) && t.CreatedAtUtc <= period.EndUtc)
                .ToList();
            var prevTickets = canCompare && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue
                ? tickets.Count(t => t.CreatedAtUtc >= period.PreviousStartUtc.Value && t.CreatedAtUtc <= period.PreviousEndUtc.Value)
                : 0;

            var openCount = tickets.Count(t => t.Status != Taboor_Domain.Entities.Support.TicketStatus.Closed &&
                                               t.Status != Taboor_Domain.Entities.Support.TicketStatus.Resolved &&
                                               !t.IsArchived);
            var resolvedCount = periodTickets.Count(t => t.Status is Taboor_Domain.Entities.Support.TicketStatus.Resolved or Taboor_Domain.Entities.Support.TicketStatus.Closed);
            var breachedCount = periodTickets.Count(t => t.FirstResponseBreached || t.ResolutionBreached);
            var trend = canCompare && period.PreviousStartUtc.HasValue
                ? ComputeDecimalTrend(periodTickets.Count, prevTickets)
                : null;
            var spark = BucketCounts(periodTickets.Select(t => t.CreatedAtUtc).ToList(), period, isArabic);

            cards.Add(new ReportLandingCardDto(
                "support",
                "/support-tickets/reports",
                localizer.Get("Reports.Support.Title"),
                localizer.Get("Reports.Support.Description"),
                localizer.Get("Kpi.TotalTickets"),
                periodTickets.Count.ToString("N0"),
                localizer.Get("Kpi.OpenTickets"),
                openCount.ToString("N0"),
                trend,
                spark,
                "area",
                [
                    new(localizer.Get("Kpi.OpenTickets"), openCount.ToString("N0"), openCount, "number"),
                    new(localizer.Get("Kpi.ResolvedTickets"), resolvedCount.ToString("N0"), resolvedCount, "number"),
                    new(localizer.Get("Kpi.SlaBreaches"), breachedCount.ToString("N0"), breachedCount, "number")
                ],
                canCompare,
                periodTickets.Count,
                "number"));
        }

        return new ReportsLandingDto(cards, utcNow);
    }
}
