using MediatR;
using Taboor_Application.Features.Tenants.DTOs;

namespace Taboor_Application.Features.Tenants.Commands.UpdateMyTenant;

/// <summary>
/// Updates the current active tenant's commercial profile (Owner only; Slug remains immutable).
/// </summary>
public record UpdateMyTenantCommand(
    string Name,
    string ContactEmail,
    string ContactPhone,
    string? LogoUrl
) : IRequest<MyTenantDto>;
