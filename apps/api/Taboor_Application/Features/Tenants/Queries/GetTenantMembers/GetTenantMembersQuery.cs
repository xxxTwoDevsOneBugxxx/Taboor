using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Queries.GetTenantMembers;

public record GetTenantMembersQuery(Guid TenantId) : IRequest<IReadOnlyList<TenantMemberDto>>;

public class GetTenantMembersQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetTenantMembersQuery, IReadOnlyList<TenantMemberDto>>
{
    public async Task<IReadOnlyList<TenantMemberDto>> Handle(GetTenantMembersQuery request, CancellationToken ct)
    {
        var exists = await context.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TenantId, ct);

        if (!exists)
        {
            throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
        }

        var userId = currentUserService.UserId ?? string.Empty;
        var canViewSensitive = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewSensitiveData, ct);

        var now = DateTime.UtcNow;
        var pendingInviteUserIds = (await context.UserInvitations
            .AsNoTracking()
            .Where(inv => inv.TenantId == request.TenantId
                && inv.Status == InvitationStatus.Pending
                && inv.ExpiresAt > now)
            .Select(inv => inv.UserId)
            .Distinct()
            .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var rows = await context.TenantMembers
            .AsNoTracking()
            .Where(m => m.TenantId == request.TenantId)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.JoinedAt)
            .Select(m => new
            {
                m.Id,
                m.UserId,
                m.User.FullName,
                m.User.Email,
                m.User.PhoneNumber,
                m.Role,
                m.JobTitle,
                m.IsActive,
                m.JoinedAt
            })
            .ToListAsync(ct);

        return rows.Select(m => new TenantMemberDto(
            Id: m.Id,
            UserId: m.UserId,
            FullName: m.FullName,
            Email: canViewSensitive ? m.Email : null,
            PhoneNumber: canViewSensitive ? m.PhoneNumber : null,
            Role: m.Role,
            JobTitle: m.JobTitle,
            IsActive: m.IsActive,
            HasPendingInvitation: !m.IsActive && pendingInviteUserIds.Contains(m.UserId),
            JoinedAt: m.JoinedAt)).ToList();
    }
}
