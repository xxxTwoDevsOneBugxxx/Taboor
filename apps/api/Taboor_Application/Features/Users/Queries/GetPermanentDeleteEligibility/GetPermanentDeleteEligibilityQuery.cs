using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;

namespace Taboor_Application.Features.Users.Queries.GetPermanentDeleteEligibility;

public record GetPermanentDeleteEligibilityQuery(string UserId) : IRequest<PermanentDeleteEligibilityDto>;

public class GetPermanentDeleteEligibilityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService)
    : IRequestHandler<GetPermanentDeleteEligibilityQuery, PermanentDeleteEligibilityDto>
{
    public async Task<PermanentDeleteEligibilityDto> Handle(
        GetPermanentDeleteEligibilityQuery request,
        CancellationToken ct)
    {
        var user = await context.ApplicationUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.UserId, ct);

        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        return await PermanentDeleteEligibilityEvaluator.EvaluateAsync(
            context,
            user,
            currentUserService.UserId,
            ct);
    }
}
