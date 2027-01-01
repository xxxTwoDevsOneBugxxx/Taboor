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

public record SetTenantMemberStatusCommand(Guid TenantId, Guid MemberId, bool IsActive) : IRequest;

public class SetTenantMemberStatusValidator : AbstractValidator<SetTenantMemberStatusCommand>
{
    public SetTenantMemberStatusValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.MemberId).NotEmpty();
    }
}

public class SetTenantMemberStatusCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<SetTenantMemberStatusCommand>
{
    public async Task Handle(SetTenantMemberStatusCommand request, CancellationToken ct)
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
                throw AppException.Conflict("Cannot change member status for a deleted company.");
            }

            await TenantMembershipRules.EnsureOwnershipPermissionIfNeededAsync(
                permissionService, currentUserService.UserId, member.Role, member.Role, ct);

            if (member.IsActive == request.IsActive)
            {
                return;
            }

            if (request.IsActive)
            {
                if (!member.User.IsActivated || member.User.IsDeleted || member.User.IsCurrentlyBlocked)
                {
                    throw AppException.Conflict("Cannot activate membership for an unactivated, blocked, or deleted user account.");
                }

                await TenantMembershipRules.EnsureStaffCapacityAsync(
                    context, member.Tenant, isAlreadyReservedInvitation: false, ct);

                member.Activate();
            }
            else
            {
                if (member.Role == TenantRole.Owner)
                {
                    await TenantMembershipRules.EnsureNotLastEffectiveOwnerAsync(
                        context, member.TenantId, excludingUserId: null, excludingMembershipId: member.Id, ct);
                }

                member.Deactivate();
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: request.IsActive ? "Tenant.MemberActivated" : "Tenant.MemberDeactivated",
                EntityType: "TenantMember",
                EntityId: member.Id.ToString(),
                TargetUserId: member.UserId,
                PreviousValues: new Dictionary<string, object?> { ["isActive"] = !request.IsActive },
                NewValues: new Dictionary<string, object?> { ["isActive"] = request.IsActive },
                EventKey: request.IsActive ? HistoryEventKeys.TenantMemberActivated : HistoryEventKeys.TenantMemberDeactivated,
                ActionKey: request.IsActive ? HistoryActionKeys.Activate : HistoryActionKeys.Deactivate,
                ModuleKey: HistoryModuleKeys.Tenants,
                ResourceNameSnapshot: $"{member.User.FullName} — {member.Tenant.Name}",
                Scope: HistoryScope.Platform,
                TenantId: member.TenantId), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
