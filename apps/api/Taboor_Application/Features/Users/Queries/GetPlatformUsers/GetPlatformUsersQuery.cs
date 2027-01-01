using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Queries.GetPlatformUsers;

public record GetPlatformUsersQuery(
    int PageNumber = 1,
    int PageSize = 10,
    string? Search = null,
    UserAccountStatus? Status = null,
    IReadOnlyList<string>? RoleIds = null,
    bool? EmailConfirmed = null,
    bool DeletedOnly = false,
    string? SortBy = "createdAt",
    bool SortDescending = true
) : IRequest<PagedResult<UserListItemDto>>;

public class GetPlatformUsersQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPlatformUsersQuery, PagedResult<UserListItemDto>>
{
    public async Task<PagedResult<UserListItemDto>> Handle(
        GetPlatformUsersQuery request,
        CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var now = DateTime.UtcNow;

        var query = context.ApplicationUsers.AsNoTracking();

        query = request.DeletedOnly
            ? query.Where(u => u.IsDeleted)
            : query.Where(u => !u.IsDeleted);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(term)
                || (u.Email != null && u.Email.ToLower().Contains(term))
                || (u.PhoneNumber != null && u.PhoneNumber.ToLower().Contains(term)));
        }

        if (request.EmailConfirmed.HasValue)
        {
            query = query.Where(u => u.EmailConfirmed == request.EmailConfirmed.Value);
        }

        if (request.RoleIds != null && request.RoleIds.Count > 0)
        {
            var roleIds = request.RoleIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
            if (roleIds.Count > 0)
            {
                query = query.Where(u =>
                    context.UserRoles.Any(ur => ur.UserId == u.Id && roleIds.Contains(ur.RoleId)));
            }
        }

        if (!request.DeletedOnly && request.Status.HasValue)
        {
            query = request.Status.Value switch
            {
                UserAccountStatus.Blocked => query.Where(u =>
                    u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now)),

                UserAccountStatus.Active => query.Where(u =>
                    u.IsActivated
                    && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now))),

                UserAccountStatus.Invited => query.Where(u =>
                    !u.IsActivated
                    && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now))
                    && !context.UserInvitations
                        .Where(inv => inv.UserId == u.Id)
                        .OrderByDescending(inv => inv.CreatedAt)
                        .Take(1)
                        .Any(inv =>
                            inv.Status == InvitationStatus.Cancelled
                            || inv.Status == InvitationStatus.Revoked
                            || (inv.Status == InvitationStatus.Pending && inv.ExpiresAt <= now))),

                UserAccountStatus.InvitationExpired => query.Where(u =>
                    !u.IsActivated
                    && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now))
                    && context.UserInvitations
                        .Where(inv => inv.UserId == u.Id)
                        .OrderByDescending(inv => inv.CreatedAt)
                        .Take(1)
                        .Any(inv => inv.Status == InvitationStatus.Pending && inv.ExpiresAt <= now)),

                UserAccountStatus.InvitationCancelled => query.Where(u =>
                    !u.IsActivated
                    && !(u.IsBlocked && (!u.BlockedUntil.HasValue || u.BlockedUntil.Value > now))
                    && context.UserInvitations
                        .Where(inv => inv.UserId == u.Id)
                        .OrderByDescending(inv => inv.CreatedAt)
                        .Take(1)
                        .Any(inv => inv.Status == InvitationStatus.Cancelled || inv.Status == InvitationStatus.Revoked)),

                _ => query
            };
        }

        query = (request.SortBy?.Trim().ToLowerInvariant(), request.SortDescending) switch
        {
            ("fullname", false) => query.OrderBy(u => u.FullName),
            ("fullname", true) => query.OrderByDescending(u => u.FullName),
            ("email", false) => query.OrderBy(u => u.Email),
            ("email", true) => query.OrderByDescending(u => u.Email),
            ("lastloginat", false) => query.OrderBy(u => u.LastLoginAt),
            ("lastloginat", true) => query.OrderByDescending(u => u.LastLoginAt),
            ("deletedat", false) => query.OrderBy(u => u.DeletedAt),
            ("deletedat", true) => query.OrderByDescending(u => u.DeletedAt),
            ("createdat", false) => query.OrderBy(u => u.CreatedAt),
            _ => query.OrderByDescending(u => u.CreatedAt)
        };

        var totalCount = await query.CountAsync(ct);

        var users = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.EmailConfirmed,
                u.IsActivated,
                u.IsBlocked,
                u.BlockedUntil,
                u.IsDeleted,
                u.DeletedAt,
                u.DeletedByUserId,
                u.LastLoginAt,
                u.CreatedAt
            })
            .ToListAsync(ct);

        if (users.Count == 0)
        {
            return new PagedResult<UserListItemDto>(Array.Empty<UserListItemDto>(), pageNumber, pageSize, totalCount);
        }

        var userIds = users.Select(u => u.Id).ToList();

        var userRoles = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where userIds.Contains(ur.UserId)
            select new
            {
                ur.UserId,
                Role = new UserRoleSummaryDto(r.Id, r.Name ?? string.Empty, r.IsActive, r.IsSystemRole)
            }
        ).ToListAsync(ct);

        var rolesByUser = userRoles
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<UserRoleSummaryDto>)g.Select(x => x.Role).OrderBy(r => r.Name).ToList());

        var membershipCounts = await context.TenantMembers
            .AsNoTracking()
            .Where(tm => userIds.Contains(tm.UserId))
            .GroupBy(tm => tm.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var latestInvitations = (await context.UserInvitations
            .AsNoTracking()
            .Where(inv => userIds.Contains(inv.UserId))
            .OrderByDescending(inv => inv.CreatedAt)
            .ToListAsync(ct))
            .GroupBy(inv => inv.UserId)
            .ToDictionary(g => g.Key, g => g.First());

        var deleterIds = users
            .Where(u => !string.IsNullOrWhiteSpace(u.DeletedByUserId))
            .Select(u => u.DeletedByUserId!)
            .Distinct()
            .ToList();

        var deleterNames = deleterIds.Count > 0
            ? await context.ApplicationUsers
                .AsNoTracking()
                .Where(u => deleterIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct)
            : new Dictionary<string, string>();

        var items = users.Select(u =>
        {
            latestInvitations.TryGetValue(u.Id, out var latestInv);
            var tempUser = new ApplicationUser
            {
                Id = u.Id,
                IsDeleted = u.IsDeleted,
                IsBlocked = u.IsBlocked,
                BlockedUntil = u.BlockedUntil,
                IsActivated = u.IsActivated
            };
            var status = UserDomainHelpers.DeriveStatus(tempUser, latestInv, now);

            rolesByUser.TryGetValue(u.Id, out var roles);
            membershipCounts.TryGetValue(u.Id, out var mCount);
            string? deletedByName = null;
            if (!string.IsNullOrWhiteSpace(u.DeletedByUserId))
            {
                deleterNames.TryGetValue(u.DeletedByUserId, out deletedByName);
            }

            return new UserListItemDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                status,
                u.EmailConfirmed,
                u.IsActivated,
                u.IsBlocked,
                u.BlockedUntil,
                u.IsDeleted,
                u.DeletedAt,
                u.DeletedByUserId,
                deletedByName,
                roles ?? Array.Empty<UserRoleSummaryDto>(),
                mCount,
                u.LastLoginAt,
                u.CreatedAt);
        }).ToList();

        return new PagedResult<UserListItemDto>(items, pageNumber, pageSize, totalCount);
    }
}
