using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Support.Reports;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Exports.Providers;

public sealed class SupportTicketsExportProvider(
    IApplicationDbContext context,
    IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "support";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Support.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context1) =>
    [
        new("ticketNumber", "Ticket #", "string", true),
        new("subject", "Subject", "string", true),
        new("status", "Status", "string", true),
        new("priority", "Priority", "string", true),
        new("source", "Source", "string", true),
        new("category", "Category", "string", true),
        new("ownerName", "Customer", "string", true),
        new("ownerEmail", "Customer Email", "string", false, Permissions.Support.ViewAll),
        new("assignedAgent", "Assigned Agent", "string", true),
        new("slaBreached", "SLA Breached", "boolean", true),
        new("createdAt", "Created At", "date", true),
        new("lastActivityAt", "Last Activity", "date", true)
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext execCtx, CancellationToken ct)
    {
        return await BuildFilteredQuery(execCtx).CountAsync(ct);
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(
        ExportExecutionContext execCtx,
        Action<int, int>? onProgress,
        CancellationToken ct)
    {
        var query = BuildFilteredQuery(execCtx);
        var total = await query.CountAsync(ct);

        if (execCtx.Scope == Taboor_Domain.Entities.ExportScope.CurrentPage)
        {
            var page = Math.Max(1, execCtx.Parameters.PageNumber);
            var size = Math.Clamp(execCtx.Parameters.PageSize, 1, 100);
            query = query.OrderByDescending(t => t.LastActivityAtUtc).Skip((page - 1) * size).Take(size);
        }
        else
        {
            query = query.OrderByDescending(t => t.LastActivityAtUtc);
        }

        var tickets = await query.ToListAsync(ct);
        var catMap = await context.SupportCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var userIds = tickets.Select(t => t.OwnerUserId)
            .Concat(tickets.Where(t => t.AssignedAgentId != null).Select(t => t.AssignedAgentId!))
            .Distinct().ToList();
        var userMap = await context.ApplicationUsers.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        var isAr = execCtx.Language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var rows = tickets.Select(t =>
        {
            catMap.TryGetValue(t.CategoryId, out var cat);
            userMap.TryGetValue(t.OwnerUserId, out var owner);
            var agentName = t.AssignedAgentId != null && userMap.TryGetValue(t.AssignedAgentId, out var ag)
                ? (ag.FullName ?? ag.Email)
                : string.Empty;

            return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["ticketNumber"] = t.TicketNumber,
                ["subject"] = t.Subject,
                ["status"] = t.Status.ToString(),
                ["priority"] = t.Priority.ToString(),
                ["source"] = t.Source.ToString(),
                ["category"] = isAr ? (cat?.NameAr ?? string.Empty) : (cat?.NameEn ?? string.Empty),
                ["ownerName"] = owner?.FullName ?? owner?.Email ?? t.OwnerUserId,
                ["ownerEmail"] = owner?.Email ?? string.Empty,
                ["assignedAgent"] = agentName,
                ["slaBreached"] = t.FirstResponseBreached || t.ResolutionBreached,
                ["createdAt"] = t.CreatedAtUtc,
                ["lastActivityAt"] = t.LastActivityAtUtc
            };
        }).ToList();

        return new ExportDatasetResult(
            isAr ? "تذاكر الدعم الفني" : "Support Tickets",
            isAr ? "قائمة تذاكر الدعم" : "Support Tickets Export",
            localizer.Get("AllTime"),
            [],
            [],
            GetColumns(execCtx),
            rows,
            total);
    }

    private IQueryable<SupportTicket> BuildFilteredQuery(ExportExecutionContext execCtx)
    {
        var query = context.SupportTickets.AsNoTracking().Where(t => !t.IsArchived);
        if (!execCtx.IsPlatformAdmin && !execCtx.EffectivePermissions.Contains(Permissions.Support.ViewAll))
        {
            var canAssigned = execCtx.EffectivePermissions.Contains(Permissions.Support.ViewAssigned);
            var canUnassigned = execCtx.EffectivePermissions.Contains(Permissions.Support.ViewUnassigned);
            query = query.Where(t =>
                (canAssigned && t.AssignedAgentId == execCtx.UserId) ||
                (canUnassigned && t.AssignedAgentId == null));
        }

        if (!string.IsNullOrWhiteSpace(execCtx.Parameters.Search))
        {
            var term = execCtx.Parameters.Search.Trim().ToLower();
            query = query.Where(t => t.TicketNumber.ToLower().Contains(term) || t.Subject.ToLower().Contains(term));
        }

        if (execCtx.Parameters.Filters.TryGetValue("status", out var statusStr) &&
            Enum.TryParse<TicketStatus>(statusStr, true, out var status))
        {
            query = query.Where(t => t.Status == status);
        }

        if (execCtx.Parameters.Filters.TryGetValue("priority", out var prioStr) &&
            Enum.TryParse<TicketPriority>(prioStr, true, out var prio))
        {
            query = query.Where(t => t.Priority == prio);
        }

        return query;
    }
}

public sealed class SupportReportsExportProvider(IApplicationDbContext dbContext) : IExportDatasetProvider
{
    public string ModuleKey => "reports.support";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Support.ViewReports, Permissions.Support.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("agentName", "Agent", "string", true),
        new("teamName", "Team", "string", true),
        new("assignedTickets", "Assigned Tickets", "number", true),
        new("activeTickets", "Active Tickets", "number", true),
        new("resolvedTickets", "Resolved Tickets", "number", true),
        new("avgFirstResponseMinutes", "Avg First Response (min)", "number", true),
        new("avgResolutionMinutes", "Avg Resolution (min)", "number", true),
        new("slaCompliancePercent", "SLA Compliance (%)", "number", true),
        new("csatAverage", "CSAT", "number", true)
    ];

    public Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) => Task.FromResult(50);

    public async Task<ExportDatasetResult> BuildDatasetAsync(
        ExportExecutionContext context,
        Action<int, int>? onProgress,
        CancellationToken ct)
    {
        if (!context.IsPlatformAdmin && !context.EffectivePermissions.Contains(Permissions.Support.ViewReports))
        {
            throw AppException.Forbidden("You do not have permission to view support reports.");
        }

        var report = await GetSupportReportQueryHandler.ComputeAsync(
            dbContext,
            context.Parameters.Preset,
            context.Parameters.StartDate,
            context.Parameters.EndDate,
            ct);

        var isAr = context.Language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var kpis = new List<ExportKpiItem>
        {
            new(isAr ? "إجمالي التذاكر" : "Total Tickets", report.TotalTickets.ToString()),
            new(isAr ? "التذاكر المفتوحة" : "Open Tickets", report.OpenTickets.ToString()),
            new(isAr ? "نسبة الحل" : "Resolution Rate", report.ResolutionRatePercent.HasValue ? $"{report.ResolutionRatePercent}%" : "—"),
            new(isAr ? "نسبة الالتزام بـ SLA" : "SLA Compliance", report.SlaCompliancePercent.HasValue ? $"{report.SlaCompliancePercent}%" : "—"),
            new(isAr ? "متوسط الاستجابة الأولى (دقيقة)" : "Avg First Response (min)", report.AvgFirstResponseMinutes.HasValue ? report.AvgFirstResponseMinutes.Value.ToString("0.#") : "—"),
            new(isAr ? "تقييم العملاء" : "Customer Satisfaction", report.CsatAverage.HasValue ? $"{report.CsatAverage}/5" : "—")
        };

        var charts = new List<ExportChartSeriesData>
        {
            new(
                isAr ? "التذاكر عبر الزمن" : "Ticket Volume Over Time",
                "line",
                (report.VolumeTrend ?? []).Select(v => (isAr ? v.LabelAr : v.LabelEn, (decimal)v.CreatedCount, (decimal?)v.ResolvedCount)).ToList()),
            new(
                isAr ? "توزيع حالات التذاكر" : "Ticket Status Distribution",
                "bar",
                report.ByStatus.Select(s => (isAr ? s.LabelAr : s.LabelEn, (decimal)s.Count, (decimal?)null)).ToList()),
            new(
                isAr ? "التذاكر حسب الأولوية" : "Ticket Priority Distribution",
                "bar",
                report.ByPriority.Select(p => (isAr ? p.LabelAr : p.LabelEn, (decimal)p.Count, (decimal?)null)).ToList()),
            new(
                isAr ? "التوزيع حسب التصنيف" : "Ticket Category Distribution",
                "bar",
                report.ByCategory.Select(c => (isAr ? c.LabelAr : c.LabelEn, (decimal)c.Count, (decimal?)null)).ToList()),
            new(
                isAr ? "مصادر التذاكر" : "Ticket Source Distribution",
                "bar",
                report.BySource.Select(s => (isAr ? s.LabelAr : s.LabelEn, (decimal)s.Count, (decimal?)null)).ToList())
        };

        var rows = report.Agents.Select(a => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["agentName"] = a.AgentName,
            ["teamName"] = isAr ? (a.TeamNameAr ?? "—") : (a.TeamNameEn ?? "—"),
            ["assignedTickets"] = a.AssignedTickets,
            ["activeTickets"] = a.ActiveTickets,
            ["resolvedTickets"] = a.ResolvedTickets,
            ["avgFirstResponseMinutes"] = a.AvgFirstResponseMinutes,
            ["avgResolutionMinutes"] = a.AvgResolutionMinutes,
            ["slaCompliancePercent"] = a.SlaCompliancePercent,
            ["csatAverage"] = a.CsatAverage
        }).ToList();

        return new ExportDatasetResult(
            isAr ? "تقارير الدعم الفني" : "Support Reports",
            isAr ? "أداء الدعم واتفاقية مستوى الخدمة" : "Support SLA & Agent Performance",
            context.Parameters.Preset ?? "Last30Days",
            kpis,
            charts,
            GetColumns(context),
            rows,
            rows.Count);
    }
}
