using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.Commands.UpdatePlan;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;
using Xunit;

namespace Taboor.Tests;

public class PlansDomainAndValidatorsTests
{
    [Fact]
    public void Plan_Create_And_Prices_Support_Free_Monthly_Yearly_And_Unlimited_Limits()
    {
        var limits = new PlanResourceLimits(
            MaxBranches: null,
            MaxStaff: 0,
            MaxStaffPerBranch: 0,
            MaxServices: 10,
            MaxServicesPerBranch: 5,
            MaxCounters: null,
            MaxCountersPerBranch: null,
            MaxMonthlyTickets: 1000,
            MaxMonthlyAppointments: null);

        var plan = Plan.Create("Growth", "Flexible plan", limits, isActive: false);
        Assert.False(plan.IsActive);
        Assert.Null(plan.MaxBranches);
        Assert.Equal(0, plan.MaxStaff);
        Assert.NotEmpty(plan.ConcurrencyStamp);

        var monthly = plan.AddPrice(BillingCycle.Monthly, 0m, "egp", isActive: true);
        var yearly = plan.AddPrice(BillingCycle.Yearly, 4800m, "EGP", isActive: true);

        Assert.Equal(2, plan.Prices.Count);
        Assert.Equal("EGP", monthly.Currency);
        Assert.Equal(4800m, yearly.Amount);
        Assert.True(plan.Activate());
        Assert.True(plan.IsActive);
    }

    [Fact]
    public void Plan_Activate_Without_Active_Price_Throws()
    {
        var plan = Plan.Create("Draft", null, PlanResourceLimits.UnlimitedAll(), isActive: false);
        Assert.Throws<InvalidOperationException>(() => plan.Activate());

        plan.AddPrice(BillingCycle.Monthly, 100m, "EGP", isActive: false);
        Assert.Throws<InvalidOperationException>(() => plan.Activate());
    }

    [Fact]
    public void Plan_AddPrice_Rejects_Duplicate_Cycle_And_Currency()
    {
        var plan = Plan.Create("Pro", null, PlanResourceLimits.UnlimitedAll(), isActive: false);
        plan.AddPrice(BillingCycle.Monthly, 200m, "EGP", true);

        Assert.Throws<InvalidOperationException>(() => plan.AddPrice(BillingCycle.Monthly, 300m, "EGP", true));
    }

    [Fact]
    public void PlanResourceLimits_Rejects_Negative_And_Validator_Rejects_PerBranch_Exceeding_Total()
    {
        var negLimits = new PlanResourceLimits(-1, 1, 1, 1, 1, 1, 1, 1, 1);
        Assert.True(negLimits.HasAnyNegativeLimit());
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan.Create("Bad", null, negLimits));

        var validator = new CreatePlanValidator();
        var invalidStaff = new CreatePlanCommand(
            "Test",
            null,
            false,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(1, 5, 6, 5, 5, 5, 5, null, null));
        Assert.False(validator.Validate(invalidStaff).IsValid);

        var invalidServices = new CreatePlanCommand(
            "Test",
            null,
            false,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 6, 5, 5, null, null));
        Assert.False(validator.Validate(invalidServices).IsValid);

        var invalidCounters = new CreatePlanCommand(
            "Test",
            null,
            false,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 5, 6, null, null));
        Assert.False(validator.Validate(invalidCounters).IsValid);
    }

    [Fact]
    public void PlanPricingResolver_Resolves_Explicit_Preferred_And_Fallback_Prices()
    {
        var plan = Plan.Create("Scale", null, PlanResourceLimits.UnlimitedAll(), isActive: false);
        var monthly = plan.AddPrice(BillingCycle.Monthly, 500m, "EGP", true);
        var yearly = plan.AddPrice(BillingCycle.Yearly, 4800m, "EGP", true);
        plan.Activate();

        var resolvedExplicit = PlanPricingResolver.ResolveActivePrice(plan, yearly.Id, null);
        Assert.Equal(yearly.Id, resolvedExplicit.Id);

        var resolvedByCycle = PlanPricingResolver.ResolveActivePrice(plan, null, BillingCycle.Monthly);
        Assert.Equal(monthly.Id, resolvedByCycle.Id);

        var resolvedDefault = PlanPricingResolver.ResolveActivePrice(plan, null, null);
        Assert.Equal(monthly.Id, resolvedDefault.Id);

        var eq = PlanPricingResolver.CalculateMonthlyEquivalent(4800m);
        var savings = PlanPricingResolver.CalculateAnnualSavingsPercent(500m, 4800m);
        Assert.Equal(400m, eq);
        Assert.Equal(20m, savings);
        Assert.Null(PlanPricingResolver.CalculateMonthlyEquivalent(null));
        Assert.Null(PlanPricingResolver.CalculateAnnualSavingsPercent(0m, 0m));
        Assert.Null(PlanPricingResolver.CalculateAnnualSavingsPercent(100m, 1500m));

        // PlanPrice domain transitions & guards
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanPrice.Create(1, BillingCycle.Monthly, -1m));
        Assert.Throws<ArgumentException>(() => PlanPrice.Create(1, BillingCycle.Monthly, 10m, " "));
        monthly.Update(350m, true);
        Assert.Equal(350m, monthly.Amount);
        Assert.Throws<ArgumentOutOfRangeException>(() => monthly.Update(-1m, true));
        monthly.Deactivate();
        Assert.False(monthly.IsActive);
        monthly.Deactivate();
        monthly.Activate();
        Assert.True(monthly.IsActive);
        monthly.Activate();

        // PlanPricingResolver error branches
        Assert.Throws<Taboor_Application.Common.Exceptions.AppException>(() =>
            PlanPricingResolver.ResolveActivePrice(plan, Guid.NewGuid(), null));
        monthly.Deactivate();
        Assert.Throws<Taboor_Application.Common.Exceptions.AppException>(() =>
            PlanPricingResolver.ResolveActivePrice(plan, monthly.Id, null));
        Assert.Throws<Taboor_Application.Common.Exceptions.AppException>(() =>
            PlanPricingResolver.ResolveActivePrice(plan, null, BillingCycle.Monthly));
        plan.Deactivate();
        Assert.Throws<Taboor_Application.Common.Exceptions.AppException>(() =>
            PlanPricingResolver.ResolveActivePrice(plan, null, null));
    }

    [Fact]
    public void TenantSubscription_Snapshots_And_TermHistory_Work_As_Expected()
    {
        var tenantId = Guid.NewGuid();
        var limitsV1 = new PlanResourceLimits(2, 10, 5, 10, 5, 4, 2, 500, 100);
        var start = DateTime.UtcNow;
        var sub = TenantSubscription.CreateActive(
            tenantId,
            planId: 1,
            planPriceId: Guid.NewGuid(),
            agreedPrice: 500m,
            currency: "EGP",
            billingCycle: BillingCycle.Monthly,
            limits: limitsV1,
            startDate: start,
            endDate: start.AddMonths(1));

        Assert.Equal(500m, sub.AgreedPrice);
        Assert.Equal(2, sub.MaxBranches);
        Assert.Single(sub.TermHistory);

        sub.RenewKeepingTerms(start.AddMonths(2), "ext-1");
        Assert.Equal(500m, sub.AgreedPrice);
        Assert.Equal(2, sub.TermHistory.Count);

        var limitsV2 = new PlanResourceLimits(5, 25, 10, 30, 15, 10, 5, 2000, 500);
        var history = sub.RenewApplyingCurrentTerms(
            newEndDate: start.AddMonths(3),
            newPlanPriceId: Guid.NewGuid(),
            newAgreedPrice: 700m,
            newCurrency: "EGP",
            newBillingCycle: BillingCycle.Monthly,
            newLimits: limitsV2,
            externalSubscriptionId: "ext-2",
            actorUserId: "admin-1");

        Assert.Equal(700m, sub.AgreedPrice);
        Assert.Equal(5, sub.MaxBranches);
        Assert.Equal(3, sub.TermHistory.Count);
        Assert.Equal(500m, history.AgreedPrice);
        Assert.Equal(2, history.MaxBranches);
        Assert.Equal("RenewedWithCurrentTerms", history.ChangeType);
    }

    [Fact]
    public void CreateAndUpdatePlanValidators_Enforce_All_Business_Rules()
    {
        var createValidator = new CreatePlanValidator();
        var validLimits = new PlanLimitsInput(2, 10, 5, 10, 5, 4, 2, 500, 100);

        var invalidNoPrices = new CreatePlanCommand("Test", null, false, [], validLimits);
        Assert.False(createValidator.Validate(invalidNoPrices).IsValid);

        var valid = new CreatePlanCommand(
            "Test",
            "Desc",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 0m, "EGP", true)],
            new PlanLimitsInput(null, 0, 0, null, null, 0, 0, null, null));
        Assert.True(createValidator.Validate(valid).IsValid);

        var updateValidator = new UpdatePlanValidator();
        var invalidUpdate = new UpdatePlanCommand(0, "", null, null, null, null);
        Assert.False(updateValidator.Validate(invalidUpdate).IsValid);
    }
}
