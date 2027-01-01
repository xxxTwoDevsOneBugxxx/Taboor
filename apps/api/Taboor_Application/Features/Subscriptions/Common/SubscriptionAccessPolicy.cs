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
        DateTime? utcNow = null) =>
        Evaluate(tenant.IsDeleted, tenant.Status, subscription, utcNow);

    public static SubscriptionAccessMode Evaluate(
        bool isDeleted,
        TenantStatus status,
        TenantSubscription? subscription,
        DateTime? utcNow = null)
    {
        if (isDeleted || status != TenantStatus.Active)
        {
            return SubscriptionAccessMode.Denied;
        }

        if (subscription is null)
        {
            return SubscriptionAccessMode.Restricted;
        }

        var now = utcNow ?? DateTime.UtcNow;
        if (!subscription.IsActiveOrInTrial(now) && !subscription.IsInGracePeriod(now))
        {
            return SubscriptionAccessMode.Restricted;
        }

        return SubscriptionAccessMode.Normal;
    }
}
