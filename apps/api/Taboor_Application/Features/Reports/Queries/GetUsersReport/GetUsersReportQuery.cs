using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Reports.Queries.GetUsersReport;

public sealed record GetUsersReportQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true,
    string? AccountStatus = null,
    string? RoleName = null
) : IRequest<UsersReportDto>;

public sealed class GetUsersReportQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IReportLocalizer localizer,
    IMemoryCache cache,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetUsersReportQuery, UsersReportDto>
{
    public async Task<UsersReportDto> Handle(GetUsersReportQuery request, CancellationToken ct)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, timeZoneId: loc.DefaultTimeZone);
        var compareEnabled = request.Compare && period.CanCompare;
        var userId = currentUserService.UserId ?? string.Empty;
        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.Users.View, ct);

        var lang = localizer.IsRtl ? "ar" : "en";
        var cacheKey = $"rpt:users:{lang}:{period.TimeZoneId}:{loc.SectionVersion}:{canViewSensitive}:{period.Preset}:{period.StartDateCairo}:{period.EndDateCairo}:{compareEnabled}:{request.AccountStatus}:{request.RoleName}";

        if (cache.TryGetValue(cacheKey, out UsersReportDto? cached) && cached is not null)
        {
            return cached;
        }

        var utcNow = DateTime.UtcNow;

        var users = await context.ApplicationUsers
            .AsNoTracking()
            .Select(u => new
            {
                u.Id,
                u.IsDeleted,
                u.IsBlocked,
                u.BlockedUntil,
                u.IsActivated,
                u.CreatedAt
            })
            .ToListAsync(ct);

        var totalUsers = users.Count(u => !u.IsDeleted);
        var blockedUsers = users.Count(u => !u.IsDeleted && u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > utcNow));
        var activeAccounts = users.Count(u => !u.IsDeleted && u.IsActivated && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > utcNow)));
        var deletedAccounts = users.Count(u => u.IsDeleted);
        var newUsers = users.Count(u => !u.IsDeleted && u.CreatedAt < period.EndUtc && (!period.StartUtc.HasValue || u.CreatedAt >= period.StartUtc.Value));

        var invitations = await context.UserInvitations
            .AsNoTracking()
            .Select(i => new { i.UserId, i.Status, i.ExpiresAt, i.CreatedAt })
            .ToListAsync(ct);

        var pendingInvitations = invitations.Count(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > utcNow);
        var acceptedInvitations = invitations.Count(i => i.Status == InvitationStatus.Accepted);
        var expiredInvitations = invitations.Count(i => i.Status == InvitationStatus.Pending && i.ExpiresAt <= utcNow);
        var cancelledInvitations = invitations.Count(i => i.Status is InvitationStatus.Cancelled or InvitationStatus.Revoked);
        var invitedUserIds = invitations.Select(i => i.UserId).ToHashSet();

        // Engagement instrumentation coverage
        var coverage = await context.AnalyticsCoverageStates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Key == "UserEngagement", ct);

        var todayCairo = ReportDateRangeResolver.ToCairoDate(utcNow);
        var wauStart = todayCairo.AddDays(-6);
        var mauStart = todayCairo.AddDays(-29);

        var activities = await context.UserDailyActivities
            .AsNoTracking()
            .Where(a => a.ActivityDateCairo >= (period.StartDateCairo ?? mauStart.AddDays(-365)) && a.ActivityDateCairo <= period.EndDateCairo)
            .Select(a => new { a.UserId, a.ActivityDateCairo })
            .ToListAsync(ct);

        var dau = await context.UserDailyActivities.AsNoTracking().Where(a => a.ActivityDateCairo == todayCairo).Select(a => a.UserId).Distinct().CountAsync(ct);
        var wau = await context.UserDailyActivities.AsNoTracking().Where(a => a.ActivityDateCairo >= wauStart && a.ActivityDateCairo <= todayCairo).Select(a => a.UserId).Distinct().CountAsync(ct);
        var mau = await context.UserDailyActivities.AsNoTracking().Where(a => a.ActivityDateCairo >= mauStart && a.ActivityDateCairo <= todayCairo).Select(a => a.UserId).Distinct().CountAsync(ct);

        var returningUsers = activities.GroupBy(a => a.UserId).Count(g => g.Select(x => x.ActivityDateCairo).Distinct().Count() >= 2);
        var periodActiveUsers = activities.Select(a => a.UserId).Distinct().Count();
        var returnRate = ReportDateRangeResolver.ComputeRatePercent(returningUsers, periodActiveUsers);

        var hasFullCoverage = coverage is not null &&
            (!period.StartUtc.HasValue || coverage.StartedAtUtc <= period.StartUtc.Value);

        var kpis = new List<ReportKpiCardDto>
        {
            new("totalUsers", localizer.Get("Kpi.TotalUsers"), totalUsers, totalUsers.ToString("N0"), "number"),
            new("activeAccounts", localizer.Get("Kpi.ActiveAccounts"), activeAccounts, activeAccounts.ToString("N0"), "number"),
            new("pendingInvitations", localizer.Get("Kpi.PendingInvitations"), pendingInvitations, pendingInvitations.ToString("N0"), "number"),
            new("blockedUsers", localizer.Get("Kpi.BlockedUsers"), blockedUsers, blockedUsers.ToString("N0"), "number"),
            new("newUsers", localizer.Get("Kpi.NewUsers"), newUsers, newUsers.ToString("N0"), "number", IsPeriodMetric: true),
            new("deletedAccounts", localizer.Get("Kpi.DeletedAccounts"), deletedAccounts, deletedAccounts.ToString("N0"), "number")
        };

        var engagementKpis = coverage is null
            ? new List<ReportKpiCardDto>
            {
                new("dau", localizer.Get("Kpi.Dau"), null, localizer.Get("Unavailable"), "unavailable"),
                new("wau", localizer.Get("Kpi.Wau"), null, localizer.Get("Unavailable"), "unavailable"),
                new("mau", localizer.Get("Kpi.Mau"), null, localizer.Get("Unavailable"), "unavailable"),
                new("returningUsers", localizer.Get("Kpi.ReturningUsers"), null, localizer.Get("Unavailable"), "unavailable"),
                new("returnRate", localizer.Get("Kpi.ReturnRate"), null, localizer.Get("Unavailable"), "unavailable")
            }
            : new List<ReportKpiCardDto>
            {
                new("dau", localizer.Get("Kpi.Dau"), dau, dau.ToString("N0"), "number"),
                new("wau", localizer.Get("Kpi.Wau"), wau, wau.ToString("N0"), "number"),
                new("mau", localizer.Get("Kpi.Mau"), mau, mau.ToString("N0"), "number"),
                new("returningUsers", localizer.Get("Kpi.ReturningUsers"), returningUsers, returningUsers.ToString("N0"), "number", IsPeriodMetric: true),
                new("returnRate", localizer.Get("Kpi.ReturnRate"), returnRate,
                    returnRate.HasValue ? $"{returnRate.Value:0.##}%" : localizer.Get("Unavailable"),
                    returnRate.HasValue ? "percent" : "unavailable", IsPeriodMetric: true)
            };

        var earliest = users.Count > 0 ? ReportDateRangeResolver.ToCairoDate(users.Min(u => u.CreatedAt)) : (DateOnly?)null;
        var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, localizer.IsRtl);
        var growthCounts = new int[buckets.Count];
        foreach (var u in users.Where(u => !u.IsDeleted))
        {
            if (period.StartUtc.HasValue && u.CreatedAt < period.StartUtc.Value) continue;
            if (u.CreatedAt >= period.EndUtc) continue;
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, ReportDateRangeResolver.ToCairoDate(u.CreatedAt));
            if (idx >= 0) growthCounts[idx]++;
        }

        var roleCounts = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            join u in context.ApplicationUsers.AsNoTracking() on ur.UserId equals u.Id
            where !u.IsDeleted
            group r by r.Name into g
            select new { RoleName = g.Key ?? "Unknown", Count = g.Count() }
        ).OrderByDescending(x => x.Count).ToListAsync(ct);

        var engagementBuckets = new HashSet<string>[buckets.Count];
        for (var i = 0; i < buckets.Count; i++) engagementBuckets[i] = [];
        foreach (var a in activities)
        {
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, a.ActivityDateCairo);
            if (idx >= 0) engagementBuckets[idx].Add(a.UserId);
        }

        var charts = new List<ReportChartSeriesDto>
        {
            new("usersGrowth", localizer.Get("Chart.UsersGrowth"), "line",
                buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, growthCounts[i])).ToList(),
                localizer.Get("Kpi.NewUsers")),
            new("registrationSources", localizer.Get("Chart.RegistrationSources"), "donut",
                [
                    new ReportChartPointDto("Invitation", localizer.Get("Source.Invitation"), users.Count(u => !u.IsDeleted && invitedUserIds.Contains(u.Id))),
                    new ReportChartPointDto("Direct", localizer.Get("Source.DirectOrSelfRegistered"), users.Count(u => !u.IsDeleted && !invitedUserIds.Contains(u.Id)))
                ]),
            new("accountStatusDistribution", localizer.Get("Chart.AccountStatusDistribution"), "donut",
                [
                    new ReportChartPointDto("Active", localizer.Get("Status.Active"), activeAccounts, FilterKey: "accountStatus", FilterValue: "Active"),
                    new ReportChartPointDto("Blocked", localizer.Get("Status.Blocked"), blockedUsers, FilterKey: "accountStatus", FilterValue: "Blocked"),
                    new ReportChartPointDto("Inactive", localizer.Get("Status.Inactive"), Math.Max(0, totalUsers - activeAccounts - blockedUsers), FilterKey: "accountStatus", FilterValue: "Inactive"),
                    new ReportChartPointDto("Deleted", localizer.Get("Status.Deleted"), deletedAccounts, FilterKey: "accountStatus", FilterValue: "Deleted")
                ]),
            new("roleDistribution", localizer.Get("Chart.RoleDistribution"), "bar",
                roleCounts.Select(r => new ReportChartPointDto(r.RoleName, r.RoleName, r.Count, FilterKey: "roleName", FilterValue: r.RoleName)).ToList(),
                localizer.Get("Kpi.TotalUsers")),
            new("invitationOutcomes", localizer.Get("Chart.InvitationOutcomes"), "bar",
                [
                    new ReportChartPointDto("Accepted", localizer.Get("Invitation.Accepted"), acceptedInvitations),
                    new ReportChartPointDto("Pending", localizer.Get("Invitation.Pending"), pendingInvitations),
                    new ReportChartPointDto("Expired", localizer.Get("Invitation.Expired"), expiredInvitations),
                    new ReportChartPointDto("Cancelled", localizer.Get("Invitation.Cancelled"), cancelledInvitations)
                ],
                localizer.Get("Kpi.PendingInvitations")),
            new("engagementTrend", localizer.Get("Chart.EngagementTrend"), "line",
                buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, engagementBuckets[i].Count)).ToList(),
                localizer.Get("Kpi.Dau"))
        };

        var result = new UsersReportDto(
            new ReportPeriodMetadataDto(
                period.Preset.ToString(),
                period.StartDateCairo,
                period.EndDateCairo,
                period.CanCompare,
                compareEnabled,
                period.Granularity.ToString(),
                period.TimeZoneId,
                coverage?.StartedAtUtc,
                hasFullCoverage),
            kpis,
            charts,
            engagementKpis);

        cache.Set(cacheKey, result, TimeSpan.FromSeconds(60));
        return result;
    }
}

public sealed record GetUsersReportTableQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    string? AccountStatus = null,
    string? RoleName = null,
    string? Search = null,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<UserReportRowDto>>;

public sealed class GetUsersReportTableQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer) : IRequestHandler<GetUsersReportTableQuery, PagedResult<UserReportRowDto>>
{
    public async Task<PagedResult<UserReportRowDto>> Handle(GetUsersReportTableQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate);
        var utcNow = DateTime.UtcNow;

        var query = context.ApplicationUsers.AsNoTracking().AsQueryable();

        if (period.StartUtc.HasValue && request.Preset != ReportPeriodPreset.AllTime)
        {
            query = query.Where(u => u.CreatedAt >= period.StartUtc.Value && u.CreatedAt < period.EndUtc);
        }

        query = request.AccountStatus switch
        {
            "Deleted" => query.Where(u => u.IsDeleted),
            "Blocked" => query.Where(u => !u.IsDeleted && u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > utcNow)),
            "Active" => query.Where(u => !u.IsDeleted && u.IsActivated && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > utcNow))),
            "Inactive" => query.Where(u => !u.IsDeleted && !u.IsActivated && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > utcNow))),
            _ => query.Where(u => !u.IsDeleted)
        };

        if (!string.IsNullOrWhiteSpace(request.RoleName))
        {
            var rName = request.RoleName.Trim();
            query = query.Where(u => (
                from ur in context.UserRoles
                join r in context.Roles on ur.RoleId equals r.Id
                where ur.UserId == u.Id && r.Name == rName
                select ur.RoleId).Any());
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(term) ||
                (u.Email != null && u.Email.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.IsDeleted,
                u.IsBlocked,
                u.BlockedUntil,
                u.IsActivated,
                u.CreatedAt,
                u.LastLoginAt,
                TenantsCount = context.TenantMembers.Count(m => m.UserId == u.Id && m.IsActive)
            })
            .ToListAsync(ct);

        var userIds = rows.Select(r => r.Id).ToList();
        var rolesMap = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where userIds.Contains(ur.UserId)
            select new { ur.UserId, RoleName = r.Name ?? "" }
        ).ToListAsync(ct);

        var rolesByUser = rolesMap.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.RoleName).ToList());

        var items = rows.Select(r =>
        {
            var status = r.IsDeleted ? "Deleted"
                : (r.IsBlocked && (!r.BlockedUntil.HasValue || r.BlockedUntil.Value > utcNow)) ? "Blocked"
                : r.IsActivated ? "Active" : "Inactive";
            return new UserReportRowDto(
                r.Id,
                r.FullName,
                r.Email,
                r.PhoneNumber,
                status,
                localizer.Get($"Status.{status}"),
                rolesByUser.GetValueOrDefault(r.Id, []),
                r.TenantsCount,
                r.CreatedAt,
                r.LastLoginAt);
        }).ToList();

        return new PagedResult<UserReportRowDto>(items, page, pageSize, totalCount);
    }
}
