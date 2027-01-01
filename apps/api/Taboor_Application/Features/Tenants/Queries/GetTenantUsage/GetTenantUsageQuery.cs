using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.DTOs;

namespace Taboor_Application.Features.Tenants.Queries.GetTenantUsage;

public record GetTenantUsageQuery(Guid TenantId) : IRequest<TenantUsageDto>;

public class GetTenantUsageQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetTenantUsageQuery, TenantUsageDto>
{
    public async Task<TenantUsageDto> Handle(GetTenantUsageQuery request, CancellationToken ct)
    {
        var exists = await context.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TenantId, ct);

        if (!exists)
        {
            throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
        }

        var latestSub = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == request.TenantId)
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return await TenantUsageCalculator.CalculateAsync(context, request.TenantId, latestSub, ct);
    }
}
