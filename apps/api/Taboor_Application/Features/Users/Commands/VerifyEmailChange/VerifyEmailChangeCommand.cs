using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.VerifyEmailChange;

public record VerifyEmailChangeCommand(string Token) : IRequest<Unit>;

public class VerifyEmailChangeValidator : AbstractValidator<VerifyEmailChangeCommand>
{
    public VerifyEmailChangeValidator()
    {
        RuleFor(x => x.Token).NotEmpty();
    }
}

public class VerifyEmailChangeCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    ISessionValidationService sessionValidationService,
    IAuditLogService auditLogService)
    : IRequestHandler<VerifyEmailChangeCommand, Unit>
{
    public async Task<Unit> Handle(VerifyEmailChangeCommand request, CancellationToken ct)
    {
        var tokenHash = UserDomainHelpers.HashToken(request.Token);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var pending = await context.PendingEmailChanges
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.TokenHash == tokenHash, ct);

            if (pending == null || pending.CancelledAt.HasValue || pending.CompletedAt.HasValue || pending.ExpiresAt <= DateTime.UtcNow)
            {
                throw AppException.Validation("Invalid or expired email verification link.");
            }

            var user = await userManager.FindByIdAsync(pending.UserId);
            if (user == null || user.IsDeleted || user.IsCurrentlyBlocked)
            {
                throw AppException.Forbidden("Account is not eligible for email change verification.");
            }

            var normalizedNewUpper = pending.NewEmail.ToUpperInvariant();
            var conflict = await context.ApplicationUsers
                .AsNoTracking()
                .AnyAsync(u => u.Id != user.Id
                    && (u.NormalizedEmail == normalizedNewUpper || (u.Email != null && u.Email.ToLower() == pending.NewEmail)), ct);

            if (conflict)
            {
                throw AppException.Conflict("This email address is already in use.");
            }

            var claimed = await context.PendingEmailChanges
                .Where(p => p.Id == pending.Id
                            && p.CompletedAt == null
                            && p.CancelledAt == null
                            && p.ExpiresAt > DateTime.UtcNow)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CompletedAt, DateTime.UtcNow), ct);

            if (claimed == 0)
            {
                throw AppException.Conflict("This email verification link has already been processed.");
            }

            var previousEmail = user.Email;
            user.Email = pending.NewEmail;
            user.UserName = pending.NewEmail;
            user.EmailConfirmed = true;
            user.MarkAllSessionsRevoked();

            var updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw AppException.Validation(string.Join("; ", updateResult.Errors.Select(e => e.Description)));
            }

            // Revoke all active refresh tokens on sensitive email change
            var activeTokens = await context.RefreshTokens
                .Where(rt => rt.UserId == user.Id && !rt.IsRevoked)
                .ToListAsync(ct);
            foreach (var rt in activeTokens)
            {
                rt.Revoke(user.Id, "Email address changed");
            }

            await context.SaveChangesAsync(ct);
            sessionValidationService.InvalidateUser(user.Id);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.EmailChangeCompleted",
                EntityType: "PendingEmailChange",
                EntityId: pending.Id.ToString(),
                TargetUserId: user.Id,
                ActorUserIdOverride: user.Id,
                PreviousValues: new Dictionary<string, object?> { ["email"] = previousEmail },
                NewValues: new Dictionary<string, object?> { ["email"] = pending.NewEmail }),
                saveChanges: true,
                ct: ct);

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
            throw AppException.Conflict("This email verification link has already been processed.");
        }
    }
}
