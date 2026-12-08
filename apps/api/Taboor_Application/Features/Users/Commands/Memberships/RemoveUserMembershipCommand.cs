using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.Memberships;

public record RemoveUserMembershipCommand(string UserId, Guid MembershipId) : IRequest<Unit>;

public class RemoveUserMembershipCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<RemoveUserMembershipCommand, Unit>
{
    public async Task<Unit> Handle(RemoveUserMembershipCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            // Acquire an exclusive row lock on the parent Tenant FIRST (before any shared lock on Tenant/TenantMembers)
            // so concurrent membership removals on the same tenant serialize cleanly without S->X conversion deadlocks.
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

            if (member.Role == TenantRole.Owner && member.IsActive)
            {
                var hasOtherOwner = await context.TenantMembers
                    .AsNoTracking()
                    .AnyAsync(tm => tm.TenantId == member.TenantId
                        && tm.Id != member.Id
                        && tm.IsActive
                        && tm.Role == TenantRole.Owner, ct);

                if (!hasOtherOwner)
                {
                    throw AppException.Conflict("Cannot remove the last active owner of this business.");
                }
            }

            var tenantName = member.Tenant.Name;
            var tenantId = member.TenantId;
            var role = member.Role.ToString();

            context.TenantMembers.Remove(member);
            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.MembershipRemoved",
                EntityType: "TenantMember",
                EntityId: request.MembershipId.ToString(),
                TargetUserId: request.UserId,
                PreviousValues: new Dictionary<string, object?>
                {
                    ["tenantId"] = tenantId,
                    ["tenantName"] = tenantName,
                    ["role"] = role
                }), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
            return Unit.Value;
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("Membership could not be removed due to a concurrent update.");
        }
    }
}
