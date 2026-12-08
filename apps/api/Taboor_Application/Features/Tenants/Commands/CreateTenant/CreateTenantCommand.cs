using MediatR;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CreateTenant;

/// <summary>
/// Command to onboard a new tenant organization, bind its owner member, and create its initial subscription.
/// </summary>
public record CreateTenantCommand(
    string Name,
    string Slug,
    string ContactEmail,
    string ContactPhone,
    string? LogoUrl,
    string OwnerFullName,
    string OwnerEmail,
    string OwnerPhone,
    string? OwnerJobTitle,
    int PlanId,
    bool IsTrial = true,
    int? TrialDays = 14,
    BillingCycle? BillingCycle = null,
    Guid? PlanPriceId = null
) : IRequest<Guid>;
