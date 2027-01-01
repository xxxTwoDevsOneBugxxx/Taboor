using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;

namespace Taboor_Application.Features.Subscriptions.Common;

/// <summary>
/// Enforces deterministic lock acquisition order across subscription-related entities
/// (Tenant -> Plan -> TenantSubscription) to prevent deadlocks and lost updates on SQL Server.
/// </summary>
public static class SubscriptionLockHelper
{
    public static async Task LockPlanAsync(IApplicationDbContext context, int planId, CancellationToken ct)
    {
        await context.Plans
            .Where(p => p.Id == planId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);
    }

    public static async Task LockPlansInOrderAsync(
        IApplicationDbContext context,
        IEnumerable<int> planIds,
        CancellationToken ct)
    {
        foreach (var planId in planIds.Distinct().OrderBy(id => id))
        {
            await LockPlanAsync(context, planId, ct);
        }
    }

    public static async Task LockSubscriptionAsync(IApplicationDbContext context, Guid subscriptionId, CancellationToken ct)
    {
        await context.TenantSubscriptions
            .Where(s => s.Id == subscriptionId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConcurrencyStamp, x => x.ConcurrencyStamp), ct);
    }
}
