using Taboor_Application.Common.Exceptions;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Common;

public static class PlanPricingResolver
{
    public static PlanPrice ResolveActivePrice(
        Plan plan,
        Guid? planPriceId,
        BillingCycle? billingCycle)
    {
        if (!plan.IsActive)
        {
            throw AppException.Conflict($"Plan '{plan.Name}' is currently inactive and cannot be selected.");
        }

        if (planPriceId.HasValue)
        {
            var byId = plan.Prices.FirstOrDefault(pp => pp.Id == planPriceId.Value);
            if (byId is null)
            {
                throw AppException.NotFound($"Pricing option '{planPriceId.Value}' was not found for plan '{plan.Name}'.");
            }

            if (!byId.IsActive)
            {
                throw AppException.Conflict($"Selected pricing option ({byId.BillingCycle} {byId.Currency}) on plan '{plan.Name}' is disabled.");
            }

            return byId;
        }

        if (billingCycle.HasValue)
        {
            var byCycle = plan.Prices
                .Where(pp => pp.BillingCycle == billingCycle.Value && pp.IsActive)
                .OrderBy(pp => pp.Currency)
                .FirstOrDefault();

            if (byCycle is null)
            {
                throw AppException.Conflict($"Plan '{plan.Name}' does not have an active {billingCycle.Value} pricing option.");
            }

            return byCycle;
        }

        var defaultActive = plan.Prices
            .Where(pp => pp.IsActive)
            .OrderBy(pp => pp.BillingCycle)
            .ThenBy(pp => pp.Currency)
            .FirstOrDefault();

        if (defaultActive is null)
        {
            throw AppException.Conflict($"Plan '{plan.Name}' does not have any active pricing options.");
        }

        return defaultActive;
    }

    public static decimal? CalculateMonthlyEquivalent(decimal? yearlyAmount)
    {
        if (!yearlyAmount.HasValue) return null;
        return decimal.Round(yearlyAmount.Value / 12m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal? CalculateAnnualSavingsPercent(decimal? monthlyAmount, decimal? yearlyAmount)
    {
        if (!monthlyAmount.HasValue || !yearlyAmount.HasValue || monthlyAmount.Value <= 0m)
        {
            return null;
        }

        var annualMonthlyTotal = monthlyAmount.Value * 12m;
        var savings = (1m - (yearlyAmount.Value / annualMonthlyTotal)) * 100m;
        if (savings <= 0m) return null;
        return decimal.Round(savings, 2, MidpointRounding.AwayFromZero);
    }
}
