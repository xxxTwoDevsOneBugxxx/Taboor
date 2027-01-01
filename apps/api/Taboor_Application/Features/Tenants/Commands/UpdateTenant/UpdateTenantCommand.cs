using MediatR;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.UpdateTenant;

/// <summary>
/// Command to update a tenant organization's commercial profile.
/// </summary>
public record UpdateTenantCommand(
    Guid Id,
    string Name,
    string ContactEmail,
    string ContactPhone,
    string? LogoUrl = null,
    BusinessCategory? Category = null,
    string? Description = null,
    string? HeadquartersAddress = null,
    string? WebsiteUrl = null,
    string? ConcurrencyStamp = null
) : IRequest;
