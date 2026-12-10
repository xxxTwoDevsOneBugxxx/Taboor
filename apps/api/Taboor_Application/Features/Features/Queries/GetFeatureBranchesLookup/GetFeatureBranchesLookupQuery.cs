using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.DTOs;

namespace Taboor_Application.Features.Features.Queries.GetFeatureBranchesLookup;

/// <summary>
/// Privacy-safe minimal branch selector for Platform Admin branch override configuration.
/// Exposes only Branch Id, Name, and IsActive without internal schedules, addresses, or operational records.
/// </summary>
public sealed record GetFeatureBranchesLookupQuery(Guid TenantId) : IRequest<IReadOnlyList<FeatureBranchOptionDto>>;

public sealed class GetFeatureBranchesLookupQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetFeatureBranchesLookupQuery, IReadOnlyList<FeatureBranchOptionDto>>
{
    public async Task<IReadOnlyList<FeatureBranchOptionDto>> Handle(GetFeatureBranchesLookupQuery request, CancellationToken ct)
    {
        var tenantExists = await context.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TenantId && !t.IsDeleted, ct);

        if (!tenantExists)
        {
            throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
        }

        return await context.Branches
            .AsNoTracking()
            .Where(b => b.TenantId == request.TenantId)
            .OrderByDescending(b => b.IsActive)
            .ThenBy(b => b.Name)
            .Select(b => new FeatureBranchOptionDto(b.Id, b.Name, b.IsActive))
            .ToListAsync(ct);
    }
}
