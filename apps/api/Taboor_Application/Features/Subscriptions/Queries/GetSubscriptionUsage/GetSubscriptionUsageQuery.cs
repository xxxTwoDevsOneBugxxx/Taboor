using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.DTOs;

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionUsage;

public record GetSubscriptionUsageQuery(Guid SubscriptionId) : IRequest<TenantUsageDto>;

public class GetSubscriptionUsageQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetSubscriptionUsageQuery, TenantUsageDto>
{
    public async Task<TenantUsageDto> Handle(
        GetSubscriptionUsageQuery request,
        CancellationToken ct)
    {
        var sub = await context.TenantSubscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct);

        if (sub is null)
        {
            throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
        }

        return await TenantUsageCalculator.CalculateAsync(context, sub.TenantId, sub, ct);
    }
}
