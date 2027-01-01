using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.Members;

public record RemoveTenantMemberCommand(Guid TenantId, Guid MemberId) : IRequest;

public class RemoveTenantMemberValidator : AbstractValidator<RemoveTenantMemberCommand>
{
    public RemoveTenantMemberValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.MemberId).NotEmpty();
    }
}

public class RemoveTenantMemberCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<RemoveTenantMemberCommand>
{
    public async Task Handle(RemoveTenantMemberCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var member = await context.TenantMembers
                .Include(m => m.Tenant)
                .Include(m => m.User)
                .FirstOrDefaultAsync(m => m.TenantId == request.TenantId && m.Id == request.MemberId, ct);

            if (member is null)
            {
                throw AppException.NotFound("Company member not found.");
            }

            if (member.Tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot remove members from a deleted company.");
            }

            await TenantMembershipRules.EnsureOwnershipPermissionIfNeededAsync(
                permissionService, currentUserService.UserId, member.Role, targetRole: null, ct);

            if (member.Role == TenantRole.Owner && member.IsActive)
            {
                await TenantMembershipRules.EnsureNotLastEffectiveOwnerAsync(
                    context, member.TenantId, excludingUserId: null, excludingMembershipId: member.Id, ct);
            }

            var pendingInvites = await context.UserInvitations
                .Where(inv => inv.TenantId == member.TenantId
                    && inv.UserId == member.UserId
                    && inv.Status == InvitationStatus.Pending)
                .ToListAsync(ct);

            foreach (var inv in pendingInvites)
            {
                inv.Cancel(currentUserService.UserId);
            }

            var tenantName = member.Tenant.Name;
            var userFullName = member.User.FullName;
            var userId = member.UserId;
            var role = member.Role.ToString();

            context.TenantMembers.Remove(member);
            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Tenant.MemberRemoved",
                EntityType: "TenantMember",
                EntityId: request.MemberId.ToString(),
                TargetUserId: userId,
                PreviousValues: new Dictionary<string, object?>
                {
                    ["tenantName"] = tenantName,
                    ["memberRole"] = role
                },
                EventKey: HistoryEventKeys.TenantMemberRemoved,
                ActionKey: HistoryActionKeys.Membership,
                ModuleKey: HistoryModuleKeys.Tenants,
                ResourceNameSnapshot: $"{userFullName} — {tenantName}",
                Scope: HistoryScope.Platform,
                TenantId: request.TenantId), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
