using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Subscriptions.DTOs;

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionFilterMetadata;

public record GetSubscriptionFilterMetadataQuery : IRequest<SubscriptionFilterMetadataDto>;

public class GetSubscriptionFilterMetadataQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetSubscriptionFilterMetadataQuery, SubscriptionFilterMetadataDto>
{
    public async Task<SubscriptionFilterMetadataDto> Handle(
        GetSubscriptionFilterMetadataQuery request,
        CancellationToken ct)
    {
        var plans = await context.Plans
            .AsNoTracking()
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .Select(p => new SubscriptionPlanOptionDto(p.Id, p.Name, p.IsActive))
            .ToListAsync(ct);

        return new SubscriptionFilterMetadataDto(plans);
    }
}
