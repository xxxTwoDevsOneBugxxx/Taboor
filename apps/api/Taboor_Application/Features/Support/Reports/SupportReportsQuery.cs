using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Support.Common;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Reports;

public sealed record SupportDistributionItemDto(
    string Key,
    string LabelEn,
    string LabelAr,
    int Count,
    string? FilterValue = null);

public sealed record SupportAgentPerformanceDto(
    string AgentUserId,
    string AgentName,
    int ActiveTickets,
    int ResolvedTickets,
    double? AvgFirstResponseMinutes,
    double? AvgResolutionMinutes,
    double? CsatAverage,
    int AssignedTickets = 0,
    string? TeamNameEn = null,
    string? TeamNameAr = null,
    double? SlaCompliancePercent = null);

public sealed record SupportTeamPerformanceDto(
    Guid TeamId,
    string TeamNameEn,
    string TeamNameAr,
    int TotalTickets,
    int ResolvedTickets,
    double? SlaCompliancePercent,
    int ActiveTickets = 0);

public sealed record SupportPeakHourDto(int HourCairo, int Count);

public sealed record SupportPeakHeatmapCellDto(int DayOfWeek, int HourCairo, int Count);

public sealed record SupportCsatTrendPointDto(string DateLabel, double AverageRating, int Responses);

public sealed record SupportCsatRatingCountDto(int Rating, int Count);

public sealed record SupportVolumeTrendPointDto(
    string BucketKey,
    string LabelEn,
    string LabelAr,
    int CreatedCount,
    int ResolvedCount);

public sealed record SupportSlaTrendPointDto(
    string BucketKey,
    string LabelEn,
    string LabelAr,
    double? FirstResponseCompliancePercent,
    double? ResolutionCompliancePercent,
    double? OverallCompliancePercent,
    int ObligationCount);

public sealed record SupportReportDto(
    int TotalTickets,
    int OpenTickets,
    int UnassignedTickets,
    int ResolvedTickets,
    double? ResolutionRatePercent,
    double? AvgFirstResponseMinutes,
    double? AvgResolutionMinutes,
    double? SlaCompliancePercent,
    int SlaBreaches,
    double? ReopenRatePercent,
    double? CsatAverage,
    int CsatResponseCount,
    double? FeedbackResponseRatePercent,
    IReadOnlyList<SupportAgentPerformanceDto> Agents,
    IReadOnlyList<SupportTeamPerformanceDto> Teams,
    IReadOnlyList<SupportDistributionItemDto> ByCategory,
    IReadOnlyList<SupportDistributionItemDto> ByPriority,
    IReadOnlyList<SupportDistributionItemDto> ByStatus,
    IReadOnlyList<SupportDistributionItemDto> BySource,
    IReadOnlyList<SupportPeakHourDto> PeakHours,
    IReadOnlyList<SupportCsatTrendPointDto> CsatTrend,
    int FirstResponseBreaches = 0,
    int ResolutionBreaches = 0,
    int? PreviousTotalTickets = null,
    double? PreviousResolutionRatePercent = null,
    double? PreviousSlaCompliancePercent = null,
    double? PreviousAvgFirstResponseMinutes = null,
    double? PreviousCsatAverage = null,
    bool CanCompare = false,
    DateTime? PeriodStartUtc = null,
    DateTime? PeriodEndUtc = null,
    string TimeZoneId = "Africa/Cairo",
    IReadOnlyList<SupportVolumeTrendPointDto>? VolumeTrend = null,
    IReadOnlyList<SupportSlaTrendPointDto>? SlaTrend = null,
    IReadOnlyList<SupportPeakHeatmapCellDto>? PeakHeatmap = null,
    IReadOnlyList<SupportCsatRatingCountDto>? CsatDistribution = null);

public sealed record GetSupportReportQuery(
    string? Preset = "Last30Days",
    DateOnly? StartDate = null,
    DateOnly? EndDate = null
) : IRequest<SupportReportDto>;

public sealed class GetSupportReportQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportReportQuery, SupportReportDto>
{
    public async Task<SupportReportDto> Handle(GetSupportReportQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ViewReports);

        return await ComputeAsync(context, request.Preset, request.StartDate, request.EndDate, ct);
    }

    public static async Task<SupportReportDto> ComputeAsync(
        IApplicationDbContext context,
        string? presetName,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken ct)
    {
        var preset = Enum.TryParse<ReportPeriodPreset>(presetName, true, out var parsedPreset)
            ? parsedPreset
            : ReportPeriodPreset.Last30Days;
        var period = ReportDateRangeResolver.Resolve(preset, startDate, endDate);
        var cairoTz = ReportDateRangeResolver.GetCairoTimeZone();

        var allTickets = await context.SupportTickets
            .AsNoTracking()
            .Where(t => !t.MergedIntoTicketId.HasValue)
            .Select(t => new TicketProjection(
                t.Id,
                t.CategoryId,
                t.Priority,
                t.Status,
                t.Source,
                t.AssignedAgentId,
                t.AssignedTeamId,
                t.IsArchived,
                t.CreatedAtUtc,
                t.FirstResponseAtUtc,
                t.ResolvedAtUtc,
                t.ClosedAtUtc,
                t.ResolutionPausedDurationSeconds,
                t.FirstResponseBreached,
                t.ResolutionBreached,
                t.ReopenCount))
            .ToListAsync(ct);

        var periodTickets = allTickets
            .Where(t => (!period.StartUtc.HasValue || t.CreatedAtUtc >= period.StartUtc.Value) && t.CreatedAtUtc <= period.EndUtc)
            .ToList();

        var total = periodTickets.Count;
        var open = allTickets.Count(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved && !t.IsArchived);
        var unassigned = allTickets.Count(t => t.AssignedAgentId == null && t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved && !t.IsArchived);
        var resolved = periodTickets.Count(t => t.Status is TicketStatus.Resolved or TicketStatus.Closed);
        double? resolutionRate = total > 0 ? Math.Round(resolved * 100.0 / total, 1) : null;

        var firstRespDurations = periodTickets
            .Where(t => t.FirstResponseAtUtc.HasValue)
            .Select(t => Math.Max(0, (t.FirstResponseAtUtc!.Value - t.CreatedAtUtc).TotalMinutes))
            .ToList();
        double? avgFirstResp = firstRespDurations.Count > 0 ? Math.Round(firstRespDurations.Average(), 1) : null;

        var resDurations = periodTickets
            .Where(t => t.ResolvedAtUtc.HasValue)
            .Select(t => Math.Max(0, (t.ResolvedAtUtc!.Value - t.CreatedAtUtc).TotalMinutes - t.ResolutionPausedDurationSeconds / 60.0))
            .ToList();
        double? avgRes = resDurations.Count > 0 ? Math.Round(resDurations.Average(), 1) : null;

        var firstRespBreaches = periodTickets.Count(t => t.FirstResponseBreached);
        var resBreaches = periodTickets.Count(t => t.ResolutionBreached);
        var breaches = periodTickets.Count(t => t.FirstResponseBreached || t.ResolutionBreached);
        var slaCompliance = ComputeSlaCompliance(periodTickets);

        var reopened = periodTickets.Count(t => t.ReopenCount > 0);
        double? reopenRate = resolved > 0 ? Math.Round(reopened * 100.0 / resolved, 1) : null;

        var periodTicketIds = periodTickets.Select(t => t.Id).ToHashSet();
        var allCsats = await context.SupportTicketCsats
            .AsNoTracking()
            .Select(c => new { c.TicketId, c.Rating, c.SubmittedAtUtc })
            .ToListAsync(ct);

        var periodCsats = allCsats.Where(c => periodTicketIds.Contains(c.TicketId)).ToList();
        var closedInPeriod = periodTickets.Count(t => t.Status == TicketStatus.Closed);
        double? csatAvg = periodCsats.Count > 0 ? Math.Round(periodCsats.Average(c => c.Rating), 2) : null;
        double? feedbackRate = closedInPeriod > 0 ? Math.Round(periodCsats.Count * 100.0 / closedInPeriod, 1) : null;

        var csatDistribution = Enumerable.Range(1, 5)
            .Select(r => new SupportCsatRatingCountDto(r, periodCsats.Count(c => c.Rating == r)))
            .ToList();

        // Previous period comparison
        int? prevTotal = null;
        double? prevResRate = null;
        double? prevSla = null;
        double? prevAvgFirstResp = null;
        double? prevCsatAvg = null;

        if (period.CanCompare && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue)
        {
            var prevTickets = allTickets
                .Where(t => t.CreatedAtUtc >= period.PreviousStartUtc.Value && t.CreatedAtUtc <= period.PreviousEndUtc.Value)
                .ToList();
            prevTotal = prevTickets.Count;
            var prevResolved = prevTickets.Count(t => t.Status is TicketStatus.Resolved or TicketStatus.Closed);
            prevResRate = prevTotal > 0 ? Math.Round(prevResolved * 100.0 / prevTotal.Value, 1) : null;
            prevSla = ComputeSlaCompliance(prevTickets);

            var prevFr = prevTickets
                .Where(t => t.FirstResponseAtUtc.HasValue)
                .Select(t => Math.Max(0, (t.FirstResponseAtUtc!.Value - t.CreatedAtUtc).TotalMinutes))
                .ToList();
            prevAvgFirstResp = prevFr.Count > 0 ? Math.Round(prevFr.Average(), 1) : null;

            var prevTicketIds = prevTickets.Select(t => t.Id).ToHashSet();
            var prevCsats = allCsats.Where(c => prevTicketIds.Contains(c.TicketId)).ToList();
            prevCsatAvg = prevCsats.Count > 0 ? Math.Round(prevCsats.Average(c => c.Rating), 2) : null;
        }

        // Transfer-aware CSAT attribution
        var csatTicketIds = periodCsats.Select(c => c.TicketId).ToList();
        var responderCountsByTicket = csatTicketIds.Count > 0
            ? (await context.SupportTicketMessages.AsNoTracking()
                .Where(m => csatTicketIds.Contains(m.TicketId) && m.MessageType == TicketMessageType.PublicReply)
                .Select(m => new { m.TicketId, m.SenderUserId })
                .Distinct()
                .ToListAsync(ct))
                .GroupBy(x => x.TicketId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.SenderUserId).ToList())
            : new Dictionary<Guid, List<string>>();

        var teams = await context.SupportTeams.AsNoTracking().ToListAsync(ct);
        var teamById = teams.ToDictionary(tm => tm.Id);
        var teamMembers = await context.SupportTeamMembers.AsNoTracking()
            .Select(m => new { m.AgentUserId, m.TeamId })
            .ToListAsync(ct);
        var primaryTeamByAgent = teamMembers
            .GroupBy(m => m.AgentUserId)
            .ToDictionary(g => g.Key, g => g.First().TeamId);

        var agentProfiles = await context.SupportAgentProfiles.AsNoTracking().ToListAsync(ct);
        var agentIds = agentProfiles.Select(p => p.UserId)
            .Concat(allTickets.Where(t => t.AssignedAgentId != null).Select(t => t.AssignedAgentId!))
            .Distinct()
            .ToList();
        var agentNames = await context.ApplicationUsers.AsNoTracking()
            .Where(u => agentIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName ?? u.Email ?? u.Id, ct);

        var agentsPerf = agentIds.Select(aid =>
        {
            var assignedInPeriod = periodTickets.Where(t => t.AssignedAgentId == aid).ToList();
            var active = allTickets.Count(t => t.AssignedAgentId == aid && t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved && !t.IsArchived);
            var agResolved = assignedInPeriod.Count(t => t.Status is TicketStatus.Resolved or TicketStatus.Closed);
            var fr = assignedInPeriod.Where(t => t.FirstResponseAtUtc.HasValue)
                .Select(t => Math.Max(0, (t.FirstResponseAtUtc!.Value - t.CreatedAtUtc).TotalMinutes)).ToList();
            var rs = assignedInPeriod.Where(t => t.ResolvedAtUtc.HasValue)
                .Select(t => Math.Max(0, (t.ResolvedAtUtc!.Value - t.CreatedAtUtc).TotalMinutes - t.ResolutionPausedDurationSeconds / 60.0)).ToList();
            var agSla = ComputeSlaCompliance(assignedInPeriod);

            var contributedRatings = new List<double>();
            foreach (var c in periodCsats)
            {
                if (responderCountsByTicket.TryGetValue(c.TicketId, out var responders) && responders.Contains(aid))
                {
                    contributedRatings.Add(c.Rating);
                }
            }

            SupportTeam? primaryTeam = primaryTeamByAgent.TryGetValue(aid, out var tid) && teamById.TryGetValue(tid, out var foundTm)
                ? foundTm
                : null;

            return new SupportAgentPerformanceDto(
                aid,
                agentNames.GetValueOrDefault(aid, aid),
                active,
                agResolved,
                fr.Count > 0 ? Math.Round(fr.Average(), 1) : null,
                rs.Count > 0 ? Math.Round(rs.Average(), 1) : null,
                contributedRatings.Count > 0 ? Math.Round(contributedRatings.Average(), 2) : null,
                assignedInPeriod.Count,
                primaryTeam?.NameEn,
                primaryTeam?.NameAr,
                agSla);
        }).OrderByDescending(a => a.AssignedTickets + a.ActiveTickets + a.ResolvedTickets).ToList();

        var teamPerf = teams.Select(tm =>
        {
            var tmTickets = periodTickets.Where(t => t.AssignedTeamId == tm.Id).ToList();
            var tmActive = allTickets.Count(t => t.AssignedTeamId == tm.Id && t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved && !t.IsArchived);
            var tmResolved = tmTickets.Count(t => t.Status is TicketStatus.Resolved or TicketStatus.Closed);
            var tmCompliance = ComputeSlaCompliance(tmTickets);
            return new SupportTeamPerformanceDto(tm.Id, tm.NameEn, tm.NameAr, tmTickets.Count, tmResolved, tmCompliance, tmActive);
        }).ToList();

        var categories = await context.SupportCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var byCategory = periodTickets.GroupBy(t => t.CategoryId)
            .Select(g =>
            {
                categories.TryGetValue(g.Key, out var cat);
                return new SupportDistributionItemDto(
                    cat?.Code ?? g.Key.ToString(),
                    cat?.NameEn ?? "Other",
                    cat?.NameAr ?? "أخرى",
                    g.Count(),
                    g.Key.ToString());
            }).OrderByDescending(x => x.Count).ToList();

        var byPriority = Enum.GetValues<TicketPriority>()
            .Select(p =>
            {
                var (en, ar) = GetPriorityLabel(p);
                return new SupportDistributionItemDto(p.ToString(), en, ar, periodTickets.Count(t => t.Priority == p), p.ToString());
            }).ToList();

        var byStatus = Enum.GetValues<TicketStatus>()
            .Select(s =>
            {
                var (en, ar) = GetStatusLabel(s);
                return new SupportDistributionItemDto(s.ToString(), en, ar, periodTickets.Count(t => t.Status == s), s.ToString());
            }).ToList();

        var bySource = Enum.GetValues<TicketSource>()
            .Select(s =>
            {
                var (en, ar) = GetSourceLabel(s);
                return new SupportDistributionItemDto(s.ToString(), en, ar, periodTickets.Count(t => t.Source == s), s.ToString());
            }).ToList();

        var cairoCreatedTimes = periodTickets
            .Select(t => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t.CreatedAtUtc, DateTimeKind.Utc), cairoTz))
            .ToList();

        var peakHours = cairoCreatedTimes
            .GroupBy(dt => dt.Hour)
            .Select(g => new SupportPeakHourDto(g.Key, g.Count()))
            .OrderBy(x => x.HourCairo)
            .ToList();

        var peakHeatmap = cairoCreatedTimes
            .GroupBy(dt => ((int)dt.DayOfWeek, dt.Hour))
            .Select(g => new SupportPeakHeatmapCellDto(g.Key.Item1, g.Key.Item2, g.Count()))
            .OrderBy(x => x.DayOfWeek)
            .ThenBy(x => x.HourCairo)
            .ToList();

        var csatTrend = periodCsats
            .GroupBy(c => c.SubmittedAtUtc.ToString("yyyy-MM-dd"))
            .OrderBy(g => g.Key)
            .Select(g => new SupportCsatTrendPointDto(g.Key, Math.Round(g.Average(x => x.Rating), 2), g.Count()))
            .ToList();

        var (volumeTrend, slaTrend) = BuildTimeSeriesTrends(allTickets, periodTickets, period);

        return new SupportReportDto(
            total, open, unassigned, resolved, resolutionRate, avgFirstResp, avgRes,
            slaCompliance, breaches, reopenRate, csatAvg, periodCsats.Count, feedbackRate,
            agentsPerf, teamPerf, byCategory, byPriority, byStatus, bySource, peakHours, csatTrend,
            firstRespBreaches, resBreaches,
            prevTotal, prevResRate, prevSla, prevAvgFirstResp, prevCsatAvg,
            period.CanCompare, period.StartUtc, period.EndUtc, period.TimeZoneId,
            volumeTrend, slaTrend, peakHeatmap, csatDistribution);
    }

    private static double? ComputeSlaCompliance(IReadOnlyList<TicketProjection> tickets)
    {
        var eligible = tickets
            .Where(t =>
                t.FirstResponseAtUtc.HasValue || t.FirstResponseBreached ||
                t.ResolvedAtUtc.HasValue || t.ResolutionBreached)
            .ToList();
        if (eligible.Count == 0) return null;
        var compliant = eligible.Count(t => !t.FirstResponseBreached && !t.ResolutionBreached);
        return Math.Round(compliant * 100.0 / eligible.Count, 1);
    }

    private static (IReadOnlyList<SupportVolumeTrendPointDto> Volume, IReadOnlyList<SupportSlaTrendPointDto> Sla)
        BuildTimeSeriesTrends(
            IReadOnlyList<TicketProjection> allTickets,
            IReadOnlyList<TicketProjection> periodTickets,
            ResolvedReportPeriod period)
    {
        var startDate = period.StartDateCairo
            ?? (allTickets.Count > 0
                ? ReportDateRangeResolver.ToCairoDate(allTickets.Min(t => t.CreatedAtUtc))
                : period.EndDateCairo);
        var endDate = period.EndDateCairo;
        if (endDate < startDate) endDate = startDate;

        var buckets = BuildBuckets(startDate, endDate, period.Granularity);
        var createdLookup = periodTickets
            .GroupBy(t => GetBucketKey(ReportDateRangeResolver.ToCairoDate(t.CreatedAtUtc), period.Granularity))
            .ToDictionary(g => g.Key, g => g.ToList());

        var resolvedLookup = allTickets
            .Where(t => t.ResolvedAtUtc.HasValue
                && (!period.StartUtc.HasValue || t.ResolvedAtUtc.Value >= period.StartUtc.Value)
                && t.ResolvedAtUtc.Value <= period.EndUtc)
            .GroupBy(t => GetBucketKey(ReportDateRangeResolver.ToCairoDate(t.ResolvedAtUtc!.Value), period.Granularity))
            .ToDictionary(g => g.Key, g => g.Count());

        var volume = new List<SupportVolumeTrendPointDto>(buckets.Count);
        var sla = new List<SupportSlaTrendPointDto>(buckets.Count);

        foreach (var b in buckets)
        {
            createdLookup.TryGetValue(b.Key, out var bucketTickets);
            bucketTickets ??= [];
            resolvedLookup.TryGetValue(b.Key, out var resolvedCount);

            volume.Add(new SupportVolumeTrendPointDto(b.Key, b.LabelEn, b.LabelAr, bucketTickets.Count, resolvedCount));

            var frEligible = bucketTickets.Where(t => t.FirstResponseAtUtc.HasValue || t.FirstResponseBreached).ToList();
            double? frPct = frEligible.Count > 0
                ? Math.Round(frEligible.Count(t => !t.FirstResponseBreached) * 100.0 / frEligible.Count, 1)
                : null;

            var resEligible = bucketTickets.Where(t => t.ResolvedAtUtc.HasValue || t.ResolutionBreached).ToList();
            double? resPct = resEligible.Count > 0
                ? Math.Round(resEligible.Count(t => !t.ResolutionBreached) * 100.0 / resEligible.Count, 1)
                : null;

            var overallEligibleCount = bucketTickets.Count(t =>
                t.FirstResponseAtUtc.HasValue || t.FirstResponseBreached ||
                t.ResolvedAtUtc.HasValue || t.ResolutionBreached);
            var overallPct = ComputeSlaCompliance(bucketTickets);

            sla.Add(new SupportSlaTrendPointDto(b.Key, b.LabelEn, b.LabelAr, frPct, resPct, overallPct, overallEligibleCount));
        }

        return (volume, sla);
    }

    private static List<(string Key, string LabelEn, string LabelAr)> BuildBuckets(
        DateOnly start,
        DateOnly end,
        ReportGranularity granularity)
    {
        var enCulture = CultureInfo.GetCultureInfo("en-US");
        var arCulture = CultureInfo.GetCultureInfo("ar-EG");
        var list = new List<(string Key, string LabelEn, string LabelAr)>();
        var seen = new HashSet<string>();

        if (granularity == ReportGranularity.Monthly)
        {
            var cur = new DateOnly(start.Year, start.Month, 1);
            var endMonth = new DateOnly(end.Year, end.Month, 1);
            while (cur <= endMonth)
            {
                var key = cur.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                if (seen.Add(key))
                {
                    list.Add((key, cur.ToString("MMM yyyy", enCulture), cur.ToString("MMM yyyy", arCulture)));
                }
                cur = cur.AddMonths(1);
            }
            return list;
        }

        if (granularity == ReportGranularity.Weekly)
        {
            var cur = start;
            while (cur <= end)
            {
                var key = GetBucketKey(cur, ReportGranularity.Weekly);
                if (seen.Add(key))
                {
                    var weekStart = cur.AddDays(-(int)cur.DayOfWeek);
                    list.Add((key, weekStart.ToString("MMM d", enCulture), weekStart.ToString("d MMM", arCulture)));
                }
                cur = cur.AddDays(1);
            }
            return list;
        }

        var d = start;
        while (d <= end)
        {
            var key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            list.Add((key, d.ToString("MMM d", enCulture), d.ToString("d MMM", arCulture)));
            d = d.AddDays(1);
        }
        return list;
    }

    private static string GetBucketKey(DateOnly date, ReportGranularity granularity) =>
        granularity switch
        {
            ReportGranularity.Monthly => date.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            ReportGranularity.Weekly => date.AddDays(-(int)date.DayOfWeek).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };

    private static (string En, string Ar) GetPriorityLabel(TicketPriority p) => p switch
    {
        TicketPriority.Low => ("Low", "منخفضة"),
        TicketPriority.Medium => ("Medium", "متوسطة"),
        TicketPriority.High => ("High", "عالية"),
        TicketPriority.Urgent => ("Urgent", "عاجلة"),
        _ => (p.ToString(), p.ToString()),
    };

    private static (string En, string Ar) GetStatusLabel(TicketStatus s) => s switch
    {
        TicketStatus.Open => ("Open", "مفتوحة"),
        TicketStatus.InProgress => ("In Progress", "قيد التنفيذ"),
        TicketStatus.WaitingForCustomer => ("Waiting for Customer", "بانتظار العميل"),
        TicketStatus.WaitingForInternalTeam => ("Waiting for Internal Team", "بانتظار الفريق الداخلي"),
        TicketStatus.Resolved => ("Resolved", "تم الحل"),
        TicketStatus.Closed => ("Closed", "مغلقة"),
        TicketStatus.Reopened => ("Reopened", "معاد فتحها"),
        _ => (s.ToString(), s.ToString()),
    };

    private static (string En, string Ar) GetSourceLabel(TicketSource s) => s switch
    {
        TicketSource.MobileApp => ("Mobile App", "تطبيق الجوال"),
        TicketSource.BusinessDashboard => ("Business Dashboard", "لوحة الأعمال"),
        TicketSource.PlatformAdmin => ("Platform Admin", "إدارة المنصة"),
        _ => (s.ToString(), s.ToString()),
    };

    private sealed record TicketProjection(
        Guid Id,
        Guid CategoryId,
        TicketPriority Priority,
        TicketStatus Status,
        TicketSource Source,
        string? AssignedAgentId,
        Guid? AssignedTeamId,
        bool IsArchived,
        DateTime CreatedAtUtc,
        DateTime? FirstResponseAtUtc,
        DateTime? ResolvedAtUtc,
        DateTime? ClosedAtUtc,
        long ResolutionPausedDurationSeconds,
        bool FirstResponseBreached,
        bool ResolutionBreached,
        int ReopenCount);
}
