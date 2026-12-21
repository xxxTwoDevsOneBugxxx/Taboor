using FluentValidation;
using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Users.Commands.BlockUser;

public record BlockUserCommand(
    string UserId,
    string Reason,
    DateTime? BlockedUntil
) : IRequest<Unit>;

public class BlockUserValidator : AbstractValidator<BlockUserCommand>
{
    public BlockUserValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.BlockedUntil)
            .GreaterThan(DateTime.UtcNow)
            .When(x => x.BlockedUntil.HasValue)
            .WithMessage("Block expiration must be in the future.");
    }
}

public class BlockUserCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    ISessionValidationService sessionValidationService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<BlockUserCommand, Unit>
{
    public async Task<Unit> Handle(BlockUserCommand request, CancellationToken ct)
    {
        if (currentUserService.UserId == request.UserId)
        {
            throw AppException.Forbidden("You cannot block your own account.");
        }

        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("Deleted users cannot be blocked.");
        }

        await UserDomainHelpers.EnsureNotLastPlatformAdminAsync(context, user.Id, ct);
        await TenantMembershipRules.EnsureUserIsNotSoleEffectiveOwnerAsync(context, user.Id, ct);

        var wasBlocked = user.IsCurrentlyBlocked;
        var prevUntil = user.BlockedUntil;
        var blockedUntilUtc = request.BlockedUntil?.ToUniversalTime();

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        user.ApplyBlock(blockedUntilUtc, request.Reason, currentUserService.UserId);

        var activeTokens = await context.RefreshTokens
            .Where(rt => rt.UserId == user.Id && !rt.IsRevoked)
            .ToListAsync(ct);
        foreach (var rt in activeTokens)
        {
            rt.Revoke(currentUserService.UserId, "Account blocked");
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: wasBlocked ? "User.BlockDurationUpdated" : "User.Blocked",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            PreviousValues: wasBlocked ? new Dictionary<string, object?> { ["blockedUntil"] = prevUntil } : null,
            NewValues: new Dictionary<string, object?>
            {
                ["reason"] = user.BlockReason,
                ["blockedUntil"] = user.BlockedUntil
            }), saveChanges: false, ct: ct);

        await context.SaveChangesAsync(ct);
        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);

        sessionValidationService.InvalidateUser(user.Id);
        permissionService.InvalidateLocalCache();

        return Unit.Value;
    }
}
