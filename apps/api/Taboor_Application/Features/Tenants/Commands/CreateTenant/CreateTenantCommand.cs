using MediatR;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CreateTenant;

/// <summary>
/// Command to onboard a new tenant organization, bind or invite its owner, and optionally assign an initial subscription.
/// </summary>
public record CreateTenantCommand(
    string Name,
    string? Slug,
    string ContactEmail,
    string ContactPhone,
    string? LogoUrl,
    string? OwnerFullName,
    string? OwnerEmail,
    string? OwnerPhone,
    string? OwnerJobTitle,
    int? PlanId,
    bool IsTrial = true,
    int? TrialDays = 14,
    BillingCycle? BillingCycle = null,
    Guid? PlanPriceId = null,
    BusinessCategory Category = BusinessCategory.Other,
    string? Description = null,
    string? HeadquartersAddress = null,
    string? WebsiteUrl = null,
    string? ExistingOwnerUserId = null,
    bool AssignSubscription = true
) : IRequest<Guid>;
