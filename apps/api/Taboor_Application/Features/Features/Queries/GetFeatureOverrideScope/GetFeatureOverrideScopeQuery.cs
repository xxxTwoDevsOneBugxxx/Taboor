using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetFeatureOverrideScope;

public sealed record GetFeatureOverrideScopeQuery(Guid Id) : IRequest<FeatureOverrideScope?>;

public sealed class GetFeatureOverrideScopeQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetFeatureOverrideScopeQuery, FeatureOverrideScope?>
{
    public async Task<FeatureOverrideScope?> Handle(GetFeatureOverrideScopeQuery request, CancellationToken ct)
    {
        return await context.FeatureOverrides
            .AsNoTracking()
            .Where(o => o.Id == request.Id)
            .Select(o => (FeatureOverrideScope?)o.Scope)
            .FirstOrDefaultAsync(ct);
    }
}
