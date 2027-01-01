using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Queries.GetTenantSummary;

public record GetTenantSummaryQuery : IRequest<TenantSummaryDto>;

public class GetTenantSummaryQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetTenantSummaryQuery, TenantSummaryDto>
{
    public async Task<TenantSummaryDto> Handle(GetTenantSummaryQuery request, CancellationToken ct)
    {
        var grouped = await context.Tenants
            .AsNoTracking()
            .GroupBy(t => new { t.IsDeleted, t.Status })
            .Select(g => new { g.Key.IsDeleted, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);

        var active = grouped.Where(x => !x.IsDeleted && x.Status == TenantStatus.Active).Sum(x => x.Count);
        var pending = grouped.Where(x => !x.IsDeleted && x.Status == TenantStatus.Pending).Sum(x => x.Count);
        var suspended = grouped.Where(x => !x.IsDeleted && x.Status == TenantStatus.Suspended).Sum(x => x.Count);
        var deleted = grouped.Where(x => x.IsDeleted).Sum(x => x.Count);
        var totalNonDeleted = active + pending + suspended;

        return new TenantSummaryDto(
            TotalCompanies: totalNonDeleted,
            ActiveCompanies: active,
            PendingCompanies: pending,
            SuspendedCompanies: suspended,
            DeletedCompanies: deleted);
    }
}
