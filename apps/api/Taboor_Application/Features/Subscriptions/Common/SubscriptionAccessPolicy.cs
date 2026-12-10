using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Common;

/// <summary>
/// Centralized access policy evaluating Tenant administrative status independently
/// from effective TenantSubscription state.
/// </summary>
public static class SubscriptionAccessPolicy
{
    public static SubscriptionAccessMode Evaluate(
        Tenant tenant,
        TenantSubscription? subscription,
        DateTime? utcNow = null)
    {
        if (tenant.IsDeleted || tenant.Status != TenantStatus.Active)
        {
            return SubscriptionAccessMode.Denied;
        }

        if (subscription is null)
        {
            return SubscriptionAccessMode.Restricted;
        }

        var now = utcNow ?? DateTime.UtcNow;
        if (!subscription.IsActiveOrInTrial(now))
        {
            return SubscriptionAccessMode.Restricted;
        }

        return SubscriptionAccessMode.Normal;
    }
}
