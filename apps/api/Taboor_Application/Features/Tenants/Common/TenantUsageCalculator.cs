using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Common;

/// <summary>
/// Computes privacy-safe aggregate resource usage metrics across all nine plan limits.
/// Unimplemented domains return explicit Unavailable state rather than fabricated zeros.
/// </summary>
public static class TenantUsageCalculator
{
    public static async Task<TenantUsageDto> CalculateAsync(
        IApplicationDbContext context,
        Guid tenantId,
        TenantSubscription? subscription,
        CancellationToken ct)
    {
        var activeBranches = await context.Branches
            .AsNoTracking()
            .CountAsync(b => b.TenantId == tenantId && b.IsActive, ct);

        var activeServices = await context.Services
            .AsNoTracking()
            .CountAsync(s => s.TenantId == tenantId && s.IsActive, ct);

        var activeStaff = await TenantMembershipRules.GetReservedStaffUsageAsync(context, tenantId, ct);

        var maxBranchServiceCount = await context.BranchServices
            .AsNoTracking()
            .Where(bs => bs.TenantId == tenantId && bs.IsActive && bs.Branch.IsActive && bs.Service.IsActive)
            .GroupBy(bs => bs.BranchId)
            .Select(g => (int?)g.Count())
            .MaxAsync(ct) ?? 0;

        var metrics = new List<TenantQuotaMetricDto>
        {
            BuildSupported("MaxBranches", activeBranches, subscription?.MaxBranches),
            BuildSupported("MaxStaff", activeStaff, subscription?.MaxStaff),
            BuildUnsupported("MaxStaffPerBranch", subscription?.MaxStaffPerBranch),
            BuildSupported("MaxServices", activeServices, subscription?.MaxServices),
            BuildSupported("MaxServicesPerBranch", maxBranchServiceCount, subscription?.MaxServicesPerBranch),
            BuildUnsupported("MaxCounters", subscription?.MaxCounters),
            BuildUnsupported("MaxCountersPerBranch", subscription?.MaxCountersPerBranch),
            BuildUnsupported("MaxMonthlyTickets", subscription?.MaxMonthlyTickets),
            BuildUnsupported("MaxMonthlyAppointments", subscription?.MaxMonthlyAppointments),
        };

        return new TenantUsageDto(metrics);
    }

    public static TenantQuotaMetricDto BuildSupported(string key, int used, int? limit)
    {
        if (!limit.HasValue)
        {
            return new TenantQuotaMetricDto(
                Key: key,
                Used: used,
                Limit: null,
                Remaining: null,
                IsUnlimited: true,
                IsSupported: true,
                Status: "Unlimited");
        }

        var cap = limit.Value;
        var remaining = Math.Max(0, cap - used);
        string status;
        if (used > cap)
        {
            status = "OverLimit";
        }
        else if (used == cap)
        {
            status = "AtLimit";
        }
        else if (cap > 0 && (double)used / cap >= 0.8)
        {
            status = "NearLimit";
        }
        else
        {
            status = "Normal";
        }

        return new TenantQuotaMetricDto(
            Key: key,
            Used: used,
            Limit: cap,
            Remaining: remaining,
            IsUnlimited: false,
            IsSupported: true,
            Status: status);
    }

    public static TenantQuotaMetricDto BuildUnsupported(string key, int? limit)
    {
        return new TenantQuotaMetricDto(
            Key: key,
            Used: null,
            Limit: limit,
            Remaining: null,
            IsUnlimited: !limit.HasValue,
            IsSupported: false,
            Status: "Unavailable");
    }
}
