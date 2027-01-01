using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.Ownership;

public record TransferTenantOwnershipCommand(
    Guid TenantId,
    string TargetUserId,
    string? PreviousOwnerUserId = null,
    TenantRole? DemotePreviousOwnerToRole = TenantRole.Admin
) : IRequest;

public class TransferTenantOwnershipValidator : AbstractValidator<TransferTenantOwnershipCommand>
{
    public TransferTenantOwnershipValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.TargetUserId).NotEmpty();
        RuleFor(x => x.DemotePreviousOwnerToRole)
            .Must(r => r is null or TenantRole.Admin or TenantRole.Staff)
            .WithMessage("Previous owner can only be demoted to Admin or Staff.");
    }
}

public class TransferTenantOwnershipCommandHandler(
    IApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IAuditLogService auditLogService)
    : IRequestHandler<TransferTenantOwnershipCommand>
{
    public async Task Handle(TransferTenantOwnershipCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var tenant = await context.Tenants
                .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
                ?? throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");

            if (tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot transfer ownership of a deleted company.");
            }

            var targetUser = await userManager.FindByIdAsync(request.TargetUserId.Trim())
                ?? throw AppException.NotFound("Target owner user was not found.");

            if (targetUser.IsDeleted || targetUser.IsCurrentlyBlocked || !targetUser.IsActivated)
            {
                throw AppException.Conflict("Target user account must be active and eligible to become owner.");
            }

            if (!await userManager.IsInRoleAsync(targetUser, SD.Business))
            {
                await userManager.AddToRoleAsync(targetUser, SD.Business);
            }

            var members = await context.TenantMembers
                .Include(m => m.User)
                .Where(m => m.TenantId == tenant.Id)
                .ToListAsync(ct);

            var targetMember = members.FirstOrDefault(m => m.UserId == targetUser.Id);
            if (targetMember is null)
            {
                await TenantMembershipRules.EnsureStaffCapacityAsync(
                    context, tenant, isAlreadyReservedInvitation: false, ct);

                targetMember = TenantMember.CreateOwner(tenant.Id, targetUser.Id, null);
                context.TenantMembers.Add(targetMember);
            }
            else
            {
                if (!targetMember.IsActive)
                {
                    await TenantMembershipRules.EnsureStaffCapacityAsync(
                        context, tenant, isAlreadyReservedInvitation: false, ct);
                    targetMember.Activate();
                }

                if (targetMember.Role != TenantRole.Owner)
                {
                    targetMember.ChangeRole(TenantRole.Owner);
                }
            }

            // Demote the specified previous owner (or sole current active owner) AFTER promoting the new owner
            TenantMember? previousOwner = null;
            if (!string.IsNullOrWhiteSpace(request.PreviousOwnerUserId) &&
                !string.Equals(request.PreviousOwnerUserId.Trim(), targetUser.Id, StringComparison.Ordinal))
            {
                previousOwner = members.FirstOrDefault(m =>
                    m.UserId == request.PreviousOwnerUserId.Trim() && m.Role == TenantRole.Owner);
            }
            else
            {
                previousOwner = members.FirstOrDefault(m =>
                    m.UserId != targetUser.Id && m.Role == TenantRole.Owner && m.IsActive);
            }

            if (previousOwner is not null && request.DemotePreviousOwnerToRole.HasValue)
            {
                previousOwner.ChangeRole(request.DemotePreviousOwnerToRole.Value);
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Tenant.OwnershipTransferred",
                EntityType: "Tenant",
                EntityId: tenant.Id.ToString(),
                TargetUserId: targetUser.Id,
                PreviousValues: new Dictionary<string, object?>
                {
                    ["previousOwner"] = previousOwner?.User.FullName
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["newOwner"] = targetUser.FullName,
                    ["demotedTo"] = previousOwner is not null && request.DemotePreviousOwnerToRole.HasValue
                        ? request.DemotePreviousOwnerToRole.Value.ToString()
                        : null
                },
                EventKey: HistoryEventKeys.TenantOwnershipTransferred,
                ActionKey: HistoryActionKeys.Membership,
                ModuleKey: HistoryModuleKeys.Tenants,
                ResourceNameSnapshot: tenant.Name,
                Scope: HistoryScope.Platform,
                TenantId: tenant.Id), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
