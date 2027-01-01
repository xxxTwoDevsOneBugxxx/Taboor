using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Queries.GetUsersSummary;

public record GetUsersSummaryQuery : IRequest<UsersSummaryDto>;

public class GetUsersSummaryQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetUsersSummaryQuery, UsersSummaryDto>
{
    public async Task<UsersSummaryDto> Handle(
        GetUsersSummaryQuery request,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var eligibleUsers = context.ApplicationUsers
            .AsNoTracking()
            .Where(u => !u.IsDeleted);

        var totalUsers = await eligibleUsers.CountAsync(ct);

        var blockedUsers = await eligibleUsers.CountAsync(
            u => u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now),
            ct);

        var activeUsers = await eligibleUsers.CountAsync(
            u => u.IsActivated
                 && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now)),
            ct);

        var pendingInvitations = await eligibleUsers.CountAsync(
            u => !u.IsActivated
                 && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now))
                 && context.UserInvitations
                     .Where(inv => inv.UserId == u.Id)
                     .OrderByDescending(inv => inv.CreatedAt)
                     .Take(1)
                     .Any(inv => inv.Status == InvitationStatus.Pending && inv.ExpiresAt > now),
            ct);

        return new UsersSummaryDto(
            TotalUsers: totalUsers,
            ActiveUsers: activeUsers,
            PendingInvitations: pendingInvitations,
            BlockedUsers: blockedUsers);
    }
}
