using MediatR;
using Taboor_Application.Features.Tenants.DTOs;

namespace Taboor_Application.Features.Tenants.Queries.GetMyTenants;

/// <summary>
/// Retrieves all active tenant memberships accessible to the currently authenticated business user.
/// </summary>
public record GetMyTenantsQuery : IRequest<IReadOnlyList<MyTenantDto>>;
