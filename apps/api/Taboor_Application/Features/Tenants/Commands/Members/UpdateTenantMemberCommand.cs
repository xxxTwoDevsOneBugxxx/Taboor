using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.Members;

public record UpdateTenantMemberCommand(
    Guid TenantId,
    Guid MemberId,
    TenantRole Role,
    string? JobTitle
) : IRequest<TenantMemberDto>;

public class UpdateTenantMemberValidator : AbstractValidator<UpdateTenantMemberCommand>
{
    public UpdateTenantMemberValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.MemberId).NotEmpty();
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.JobTitle).MaximumLength(100).When(x => x.JobTitle != null);
    }
}

public class UpdateTenantMemberCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateTenantMemberCommand, TenantMemberDto>
{
    public async Task<TenantMemberDto> Handle(UpdateTenantMemberCommand request, CancellationToken ct)
    {
        var actorUserId = currentUserService.UserId;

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
                throw AppException.Conflict("Cannot update members of a deleted company.");
            }

            await TenantMembershipRules.EnsureOwnershipPermissionIfNeededAsync(
                permissionService, actorUserId, member.Role, request.Role, ct);

            if (member.Role == TenantRole.Owner && request.Role != TenantRole.Owner && member.IsActive)
            {
                await TenantMembershipRules.EnsureNotLastEffectiveOwnerAsync(
                    context, member.TenantId, excludingUserId: null, excludingMembershipId: member.Id, ct);
            }

            var prevRole = member.Role;
            var prevTitle = member.JobTitle;

            member.ChangeRole(request.Role);
            member.UpdateJobTitle(request.JobTitle);

            if (prevRole != member.Role || !string.Equals(prevTitle, member.JobTitle, StringComparison.Ordinal))
            {
                await context.SaveChangesAsync(ct);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Tenant.MemberUpdated",
                    EntityType: "TenantMember",
                    EntityId: member.Id.ToString(),
                    TargetUserId: member.UserId,
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["memberRole"] = prevRole.ToString(),
                        ["jobTitle"] = prevTitle
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["memberRole"] = member.Role.ToString(),
                        ["jobTitle"] = member.JobTitle
                    },
                    EventKey: HistoryEventKeys.TenantMemberUpdated,
                    ActionKey: HistoryActionKeys.Membership,
                    ModuleKey: HistoryModuleKeys.Tenants,
                    ResourceNameSnapshot: $"{member.User.FullName} — {member.Tenant.Name}",
                    Scope: HistoryScope.Platform,
                    TenantId: member.TenantId), saveChanges: true, ct: ct);
            }

            await transaction.CommitAsync(ct);

            var canViewSensitive = string.IsNullOrWhiteSpace(actorUserId) ||
                await permissionService.HasPermissionAsync(actorUserId, Permissions.Tenants.ViewSensitiveData, ct);

            return new TenantMemberDto(
                Id: member.Id,
                UserId: member.UserId,
                FullName: member.User.FullName,
                Email: canViewSensitive ? member.User.Email : null,
                PhoneNumber: canViewSensitive ? member.User.PhoneNumber : null,
                Role: member.Role,
                JobTitle: member.JobTitle,
                IsActive: member.IsActive,
                HasPendingInvitation: false,
                JoinedAt: member.JoinedAt);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
