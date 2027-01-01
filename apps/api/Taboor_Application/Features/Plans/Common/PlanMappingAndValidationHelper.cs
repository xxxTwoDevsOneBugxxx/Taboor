using FluentValidation;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Common;

public static class PlanMappingAndValidationHelper
{
    public static PlanDto ToDto(
        Plan plan,
        int? activeSubscribersCount = null,
        int? trialingSubscribersCount = null,
        int? totalSubscriptionsCount = null)
    {
        var prices = plan.Prices
            .OrderBy(pp => pp.BillingCycle)
            .ThenBy(pp => pp.Currency)
            .Select(pp => new PlanPriceDto(
                pp.Id,
                pp.BillingCycle,
                pp.Amount,
                pp.Currency,
                pp.IsActive,
                pp.CreatedAt,
                pp.UpdatedAt,
                pp.ConcurrencyStamp))
            .ToList();

        var activeMonthly = prices.FirstOrDefault(pp => pp.BillingCycle == BillingCycle.Monthly && pp.IsActive);
        var activeYearly = prices.FirstOrDefault(pp => pp.BillingCycle == BillingCycle.Yearly && pp.IsActive);
        var currency = activeMonthly?.Currency
            ?? activeYearly?.Currency
            ?? prices.FirstOrDefault()?.Currency
            ?? "EGP";

        var monthlyEquivalent = PlanPricingResolver.CalculateMonthlyEquivalent(activeYearly?.Amount);
        var annualSavings = PlanPricingResolver.CalculateAnnualSavingsPercent(activeMonthly?.Amount, activeYearly?.Amount);

        return new PlanDto(
            plan.Id,
            plan.Name,
            plan.Description,
            plan.IsActive,
            plan.CreatedAt,
            plan.UpdatedAt,
            plan.ConcurrencyStamp,
            new PlanLimitsDto(
                plan.MaxBranches,
                plan.MaxStaff,
                plan.MaxStaffPerBranch,
                plan.MaxServices,
                plan.MaxServicesPerBranch,
                plan.MaxCounters,
                plan.MaxCountersPerBranch,
                plan.MaxMonthlyTickets,
                plan.MaxMonthlyAppointments),
            prices,
            activeMonthly?.Amount,
            activeYearly?.Amount,
            monthlyEquivalent,
            annualSavings,
            currency,
            activeSubscribersCount,
            trialingSubscribersCount,
            totalSubscriptionsCount);
    }

    public static PlanResourceLimits ToDomainLimits(PlanLimitsInput input) => new(
        input.MaxBranches,
        input.MaxStaff,
        input.MaxStaffPerBranch,
        input.MaxServices,
        input.MaxServicesPerBranch,
        input.MaxCounters,
        input.MaxCountersPerBranch,
        input.MaxMonthlyTickets,
        input.MaxMonthlyAppointments);

    public static void ConfigurePriceListRules<T>(IRuleBuilderInitial<T, IReadOnlyList<PlanPriceInput>> rule)
    {
        rule
            .NotEmpty().WithMessage("At least one pricing option is required.")
            .Must(prices => prices.Select(p => (p.BillingCycle, (p.Currency ?? string.Empty).Trim().ToUpperInvariant())).Distinct().Count() == prices.Count)
            .WithMessage("Duplicate pricing options for the same billing cycle and currency are not allowed.");
    }

    public static void ConfigurePriceItemRules(AbstractValidator<PlanPriceInput> validator)
    {
        validator.RuleFor(p => p.BillingCycle)
            .IsInEnum().WithMessage("Invalid billing cycle.");

        validator.RuleFor(p => p.Amount)
            .GreaterThanOrEqualTo(0).WithMessage("Price amount must be greater than or equal to 0.");

        validator.RuleFor(p => p.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Length(3).WithMessage("Currency must be a 3-letter ISO 4217 code.");
    }

    public static void ConfigureLimitsRules(AbstractValidator<PlanLimitsInput> validator)
    {
        validator.RuleFor(l => l.MaxBranches).GreaterThanOrEqualTo(0).When(l => l.MaxBranches.HasValue)
            .WithMessage("MaxBranches cannot be negative.");
        validator.RuleFor(l => l.MaxStaff).GreaterThanOrEqualTo(0).When(l => l.MaxStaff.HasValue)
            .WithMessage("MaxStaff cannot be negative.");
        validator.RuleFor(l => l.MaxStaffPerBranch).GreaterThanOrEqualTo(0).When(l => l.MaxStaffPerBranch.HasValue)
            .WithMessage("MaxStaffPerBranch cannot be negative.");
        validator.RuleFor(l => l.MaxServices).GreaterThanOrEqualTo(0).When(l => l.MaxServices.HasValue)
            .WithMessage("MaxServices cannot be negative.");
        validator.RuleFor(l => l.MaxServicesPerBranch).GreaterThanOrEqualTo(0).When(l => l.MaxServicesPerBranch.HasValue)
            .WithMessage("MaxServicesPerBranch cannot be negative.");
        validator.RuleFor(l => l.MaxCounters).GreaterThanOrEqualTo(0).When(l => l.MaxCounters.HasValue)
            .WithMessage("MaxCounters cannot be negative.");
        validator.RuleFor(l => l.MaxCountersPerBranch).GreaterThanOrEqualTo(0).When(l => l.MaxCountersPerBranch.HasValue)
            .WithMessage("MaxCountersPerBranch cannot be negative.");
        validator.RuleFor(l => l.MaxMonthlyTickets).GreaterThanOrEqualTo(0).When(l => l.MaxMonthlyTickets.HasValue)
            .WithMessage("MaxMonthlyTickets cannot be negative.");
        validator.RuleFor(l => l.MaxMonthlyAppointments).GreaterThanOrEqualTo(0).When(l => l.MaxMonthlyAppointments.HasValue)
            .WithMessage("MaxMonthlyAppointments cannot be negative.");

        validator.RuleFor(l => l)
            .Must(l => !l.MaxStaff.HasValue || !l.MaxStaffPerBranch.HasValue || l.MaxStaffPerBranch.Value <= l.MaxStaff.Value)
            .WithMessage("MaxStaffPerBranch cannot exceed MaxStaff.")
            .Must(l => !l.MaxServices.HasValue || !l.MaxServicesPerBranch.HasValue || l.MaxServicesPerBranch.Value <= l.MaxServices.Value)
            .WithMessage("MaxServicesPerBranch cannot exceed MaxServices.")
            .Must(l => !l.MaxCounters.HasValue || !l.MaxCountersPerBranch.HasValue || l.MaxCountersPerBranch.Value <= l.MaxCounters.Value)
            .WithMessage("MaxCountersPerBranch cannot exceed MaxCounters.");
    }
}
