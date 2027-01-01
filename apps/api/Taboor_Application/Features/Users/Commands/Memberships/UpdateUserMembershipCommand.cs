using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.Memberships;

public record UpdateUserMembershipCommand(
    string UserId,
    Guid MembershipId,
    TenantRole Role,
    string? JobTitle
) : IRequest<UserMembershipSummaryDto>;

public class UpdateUserMembershipValidator : AbstractValidator<UpdateUserMembershipCommand>
{
    public UpdateUserMembershipValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.MembershipId).NotEmpty();
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.JobTitle).MaximumLength(100).When(x => x.JobTitle != null);
    }
}

public class UpdateUserMembershipCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateUserMembershipCommand, UserMembershipSummaryDto>
{
    public async Task<UserMembershipSummaryDto> Handle(UpdateUserMembershipCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            await context.Tenants
                .Where(t => context.TenantMembers.Any(tm => tm.Id == request.MembershipId && tm.UserId == request.UserId && tm.TenantId == t.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);

            var member = await context.TenantMembers
                .Include(tm => tm.Tenant)
                .FirstOrDefaultAsync(tm => tm.Id == request.MembershipId && tm.UserId == request.UserId, ct);

            if (member == null)
            {
                throw AppException.NotFound("Tenant membership not found.");
            }

            if (member.Tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot modify memberships of a deleted company.");
            }

            await TenantMembershipRules.EnsureOwnershipPermissionIfNeededAsync(
                permissionService, currentUserService.UserId, member.Role, request.Role, ct);

            if (member.Role == TenantRole.Owner && request.Role != TenantRole.Owner && member.IsActive)
            {
                await TenantMembershipRules.EnsureNotLastEffectiveOwnerAsync(
                    context, member.TenantId, excludingUserId: null, excludingMembershipId: member.Id, ct);
            }

            var prevRole = member.Role;
            var prevTitle = member.JobTitle;

            member.ChangeRole(request.Role);
            member.UpdateJobTitle(request.JobTitle);
            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.MembershipUpdated",
                EntityType: "TenantMember",
                EntityId: member.Id.ToString(),
                TargetUserId: request.UserId,
                PreviousValues: new Dictionary<string, object?> { ["role"] = prevRole.ToString(), ["jobTitle"] = prevTitle },
                NewValues: new Dictionary<string, object?> { ["role"] = member.Role.ToString(), ["jobTitle"] = member.JobTitle },
                EventKey: HistoryEventKeys.UserMembershipUpdated,
                ActionKey: HistoryActionKeys.Membership,
                ModuleKey: HistoryModuleKeys.Users,
                ResourceNameSnapshot: member.Tenant.Name,
                Scope: HistoryScope.Platform,
                TenantId: member.TenantId),
                saveChanges: true,
                ct: ct);

            await transaction.CommitAsync(ct);

            return new UserMembershipSummaryDto(
                member.Id,
                member.TenantId,
                member.Tenant.Name,
                member.Tenant.Slug,
                member.Role,
                member.JobTitle,
                member.IsActive,
                member.JoinedAt);
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("Membership could not be updated due to a concurrent update.");
        }
    }
}
