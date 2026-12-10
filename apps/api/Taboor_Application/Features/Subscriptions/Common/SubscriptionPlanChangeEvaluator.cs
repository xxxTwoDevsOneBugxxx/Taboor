using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Common;

/// <summary>
/// Evaluates plan upgrade/downgrade direction and enforces tenant-wide and branch-level
/// resource quota eligibility for immediate plan changes.
/// </summary>
public static class SubscriptionPlanChangeEvaluator
{
    public static readonly IReadOnlyList<string> UnavailableQuotaKeys =
    [
        "MaxStaffPerBranch",
        "MaxCounters",
        "MaxCountersPerBranch",
        "MaxMonthlyTickets",
        "MaxMonthlyAppointments"
    ];

    public static async Task<PlanChangeEligibilityDto> EvaluateAsync(
        IApplicationDbContext context,
        TenantSubscription currentSub,
        Plan targetPlan,
        PlanPrice targetPrice,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var currentLimits = currentSub.GetEffectiveLimits();
        var targetLimits = targetPlan.GetLimits();

        var violations = new List<QuotaViolationDto>();

        var activeBranches = await context.Branches
            .AsNoTracking()
            .CountAsync(b => b.TenantId == currentSub.TenantId && b.IsActive, ct);

        if (targetLimits.MaxBranches.HasValue && activeBranches > targetLimits.MaxBranches.Value)
        {
            violations.Add(new QuotaViolationDto(
                "MaxBranches",
                null,
                null,
                activeBranches,
                targetLimits.MaxBranches.Value,
                activeBranches - targetLimits.MaxBranches.Value));
        }

        var activeStaff = await TenantMembershipRules.GetReservedStaffUsageAsync(context, currentSub.TenantId, ct);
        if (targetLimits.MaxStaff.HasValue && activeStaff > targetLimits.MaxStaff.Value)
        {
            violations.Add(new QuotaViolationDto(
                "MaxStaff",
                null,
                null,
                activeStaff,
                targetLimits.MaxStaff.Value,
                activeStaff - targetLimits.MaxStaff.Value));
        }

        var activeServices = await context.Services
            .AsNoTracking()
            .CountAsync(s => s.TenantId == currentSub.TenantId && s.IsActive, ct);

        if (targetLimits.MaxServices.HasValue && activeServices > targetLimits.MaxServices.Value)
        {
            violations.Add(new QuotaViolationDto(
                "MaxServices",
                null,
                null,
                activeServices,
                targetLimits.MaxServices.Value,
                activeServices - targetLimits.MaxServices.Value));
        }

        if (targetLimits.MaxServicesPerBranch.HasValue)
        {
            var branchServiceCounts = await context.BranchServices
                .AsNoTracking()
                .Where(bs => bs.TenantId == currentSub.TenantId && bs.IsActive && bs.Branch.IsActive && bs.Service.IsActive)
                .GroupBy(bs => new { bs.BranchId, bs.Branch.Name })
                .Select(g => new
                {
                    g.Key.BranchId,
                    g.Key.Name,
                    Count = g.Count()
                })
                .Where(x => x.Count > targetLimits.MaxServicesPerBranch.Value)
                .OrderByDescending(x => x.Count)
                .ToListAsync(ct);

            foreach (var branch in branchServiceCounts)
            {
                violations.Add(new QuotaViolationDto(
                    "MaxServicesPerBranch",
                    branch.BranchId,
                    branch.Name,
                    branch.Count,
                    targetLimits.MaxServicesPerBranch.Value,
                    branch.Count - targetLimits.MaxServicesPerBranch.Value));
            }
        }

        var direction = ClassifyDirection(currentLimits, currentSub.AgreedPrice, targetLimits, targetPrice.Amount);
        var currentPlanName = string.IsNullOrWhiteSpace(currentSub.PlanNameSnapshot)
            ? currentSub.Plan?.Name ?? $"Plan #{currentSub.PlanId}"
            : currentSub.PlanNameSnapshot;

        var preservesCurrentPeriod = currentSub.Status == SubscriptionStatus.Active && currentSub.EndDate > now;
        var projectedEndDate = preservesCurrentPeriod
            ? currentSub.EndDate
            : TenantSubscription.AddBillingCycle(now, targetPrice.BillingCycle);

        return new PlanChangeEligibilityDto(
            IsEligible: violations.Count == 0,
            Direction: direction,
            CurrentPlanId: currentSub.PlanId,
            CurrentPlanName: currentPlanName,
            TargetPlanId: targetPlan.Id,
            TargetPlanName: targetPlan.Name,
            TargetPlanPriceId: targetPrice.Id,
            TargetPrice: targetPrice.Amount,
            TargetCurrency: targetPrice.Currency,
            TargetBillingCycle: targetPrice.BillingCycle,
            EffectiveAt: now,
            CurrentEndDate: projectedEndDate,
            Violations: violations,
            UnavailableResources: UnavailableQuotaKeys);
    }

    public static string ClassifyDirection(
        PlanResourceLimits currentLimits,
        decimal currentPrice,
        PlanResourceLimits targetLimits,
        decimal targetPrice)
    {
        var limitComparisons = new[]
        {
            CompareNullableLimit(currentLimits.MaxBranches, targetLimits.MaxBranches),
            CompareNullableLimit(currentLimits.MaxStaff, targetLimits.MaxStaff),
            CompareNullableLimit(currentLimits.MaxStaffPerBranch, targetLimits.MaxStaffPerBranch),
            CompareNullableLimit(currentLimits.MaxServices, targetLimits.MaxServices),
            CompareNullableLimit(currentLimits.MaxServicesPerBranch, targetLimits.MaxServicesPerBranch),
            CompareNullableLimit(currentLimits.MaxCounters, targetLimits.MaxCounters),
            CompareNullableLimit(currentLimits.MaxCountersPerBranch, targetLimits.MaxCountersPerBranch),
            CompareNullableLimit(currentLimits.MaxMonthlyTickets, targetLimits.MaxMonthlyTickets),
            CompareNullableLimit(currentLimits.MaxMonthlyAppointments, targetLimits.MaxMonthlyAppointments)
        };

        var hasIncrease = limitComparisons.Any(c => c > 0);
        var hasDecrease = limitComparisons.Any(c => c < 0);

        if (hasDecrease && !hasIncrease)
            return "Downgrade";

        if (hasIncrease && !hasDecrease)
            return "Upgrade";

        if (!hasIncrease && !hasDecrease)
        {
            if (targetPrice > currentPrice) return "Upgrade";
            if (targetPrice < currentPrice) return "Downgrade";
            return "Lateral";
        }

        // Mixed entitlement changes: use price or treat as Downgrade if price also decreases, else Lateral
        if (targetPrice < currentPrice) return "Downgrade";
        if (targetPrice > currentPrice) return "Upgrade";
        return "Lateral";
    }

    private static int CompareNullableLimit(int? current, int? target)
    {
        if (current == target) return 0;
        if (!current.HasValue && target.HasValue) return -1; // unlimited -> finite is a decrease
        if (current.HasValue && !target.HasValue) return 1;  // finite -> unlimited is an increase
        return target!.Value.CompareTo(current!.Value);
    }
}
