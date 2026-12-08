using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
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
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateUserMembershipCommand, UserMembershipSummaryDto>
{
    public async Task<UserMembershipSummaryDto> Handle(UpdateUserMembershipCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var member = await context.TenantMembers
                .Include(tm => tm.Tenant)
                .FirstOrDefaultAsync(tm => tm.Id == request.MembershipId && tm.UserId == request.UserId, ct);

            if (member == null)
            {
                throw AppException.NotFound("Tenant membership not found.");
            }

            if (member.Role == TenantRole.Owner && request.Role != TenantRole.Owner && member.IsActive)
            {
                var hasOtherOwner = await context.TenantMembers
                    .AsNoTracking()
                    .AnyAsync(tm => tm.TenantId == member.TenantId
                        && tm.Id != member.Id
                        && tm.IsActive
                        && tm.Role == TenantRole.Owner, ct);

                if (!hasOtherOwner)
                {
                    throw AppException.Conflict("Cannot demote the last active owner of this business.");
                }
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
                NewValues: new Dictionary<string, object?> { ["role"] = member.Role.ToString(), ["jobTitle"] = member.JobTitle }),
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
