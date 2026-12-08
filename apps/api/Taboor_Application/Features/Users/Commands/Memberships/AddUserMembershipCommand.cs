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

public record AddUserMembershipCommand(
    string UserId,
    Guid TenantId,
    TenantRole Role,
    string? JobTitle
) : IRequest<UserMembershipSummaryDto>;

public class AddUserMembershipValidator : AbstractValidator<AddUserMembershipCommand>
{
    public AddUserMembershipValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.JobTitle).MaximumLength(100).When(x => x.JobTitle != null);
    }
}

public class AddUserMembershipCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<AddUserMembershipCommand, UserMembershipSummaryDto>
{
    public async Task<UserMembershipSummaryDto> Handle(AddUserMembershipCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var user = await context.ApplicationUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
            if (user == null) throw AppException.NotFound("User not found.");
            if (user.IsDeleted) throw AppException.Conflict("Cannot add memberships to a deleted user.");

            var tenant = await context.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TenantId, ct);
            if (tenant == null) throw AppException.NotFound("Business tenant not found.");

            var duplicate = await context.TenantMembers
                .AsNoTracking()
                .AnyAsync(tm => tm.UserId == request.UserId && tm.TenantId == request.TenantId, ct);
            if (duplicate)
            {
                throw AppException.Conflict("User is already a member of this business.");
            }

            // Enforce MaxStaff from active/trial subscription snapshot when finite
            var now = DateTime.UtcNow;
            var activeSub = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => s.TenantId == request.TenantId
                    && ((s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                        || (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now)))
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (activeSub?.MaxStaff.HasValue == true)
            {
                var activeMembersCount = await context.TenantMembers
                    .CountAsync(tm => tm.TenantId == request.TenantId && tm.IsActive, ct);

                if (activeMembersCount >= activeSub.MaxStaff.Value)
                {
                    throw AppException.Conflict(
                        activeSub.MaxStaff.Value == 0
                            ? "The tenant's current subscription does not permit active staff members."
                            : $"The tenant's current subscription allows up to {activeSub.MaxStaff.Value} active staff members.");
                }
            }

            var member = TenantMember.Create(request.TenantId, request.UserId, request.Role, request.JobTitle);
            context.TenantMembers.Add(member);
            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.MembershipAdded",
                EntityType: "TenantMember",
                EntityId: member.Id.ToString(),
                TargetUserId: request.UserId,
                NewValues: new Dictionary<string, object?>
                {
                    ["tenantId"] = tenant.Id,
                    ["tenantName"] = tenant.Name,
                    ["role"] = request.Role.ToString(),
                    ["jobTitle"] = member.JobTitle
                }), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);

            return new UserMembershipSummaryDto(
                member.Id,
                tenant.Id,
                tenant.Name,
                tenant.Slug,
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
            throw AppException.Conflict("Membership could not be added due to a concurrent update.");
        }
    }
}
