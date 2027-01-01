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

namespace Taboor_Application.Features.Users.Commands.PermanentDeleteUser;

public record PermanentDeleteUserCommand(
    string UserId,
    string ConfirmEmail
) : IRequest<Unit>;

public class PermanentDeleteUserValidator : AbstractValidator<PermanentDeleteUserCommand>
{
    public PermanentDeleteUserValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.ConfirmEmail).NotEmpty().EmailAddress();
    }
}

public class PermanentDeleteUserCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISessionValidationService sessionValidationService,
    IAuditLogService auditLogService)
    : IRequestHandler<PermanentDeleteUserCommand, Unit>
{
    public async Task<Unit> Handle(PermanentDeleteUserCommand request, CancellationToken ct)
    {
        if (currentUserService.UserId == request.UserId)
        {
            throw AppException.Forbidden(PermanentDeleteEligibilityEvaluator.Localize(
                "You cannot permanently delete your own account.",
                "لا يمكنك حذف حسابك الشخصي نهائيًا."));
        }

        var user = await userManager.FindByIdAsync(request.UserId);
        if (user == null)
        {
            throw AppException.NotFound(PermanentDeleteEligibilityEvaluator.Localize(
                "User not found.",
                "المستخدم غير موجود."));
        }

        if (!user.IsDeleted)
        {
            throw AppException.Conflict(PermanentDeleteEligibilityEvaluator.Localize(
                "Only soft-deleted accounts can be permanently deleted.",
                "يمكن حذف الحسابات المحذوفة مؤقتًا فقط بشكل نهائي."));
        }

        var targetEmail = user.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!string.Equals(targetEmail, request.ConfirmEmail.Trim().ToLowerInvariant(), StringComparison.Ordinal))
        {
            throw AppException.Validation(PermanentDeleteEligibilityEvaluator.Localize(
                "Confirmation email does not match the target user's email address.",
                "البريد الإلكتروني للتأكيد لا يطابق البريد الإلكتروني للمستخدم."));
        }

        // Revalidate eligibility immediately prior to deletion
        var eligibility = await PermanentDeleteEligibilityEvaluator.EvaluateAsync(
            context,
            user,
            currentUserService.UserId,
            ct);

        if (!eligibility.CanPermanentlyDelete)
        {
            var firstBlocker = eligibility.BlockingReasons[0];
            var localizedMessage = PermanentDeleteEligibilityEvaluator.Localize(
                firstBlocker.MessageEn,
                firstBlocker.MessageAr);

            if (firstBlocker.Code == "SelfDeletion")
            {
                throw AppException.Forbidden(localizedMessage);
            }

            throw AppException.Conflict(localizedMessage);
        }

        var userId = user.Id;
        var removedMembershipTenants = eligibility.RemovableMemberships
            .Select(m => $"{m.TenantName} ({m.Role})")
            .ToArray();

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            // 1. Remove safely removable TenantMemberships (without deleting Tenants or Branches)
            var memberships = await context.TenantMembers
                .Where(tm => tm.UserId == userId)
                .ToListAsync(ct);
            if (memberships.Count > 0)
            {
                context.TenantMembers.RemoveRange(memberships);
            }

            // 2. Remove disposable account-owned records
            var invitations = await context.UserInvitations
                .Where(inv => inv.UserId == userId)
                .ToListAsync(ct);
            if (invitations.Count > 0)
            {
                context.UserInvitations.RemoveRange(invitations);
            }

            var emailChanges = await context.PendingEmailChanges
                .Where(pec => pec.UserId == userId)
                .ToListAsync(ct);
            if (emailChanges.Count > 0)
            {
                context.PendingEmailChanges.RemoveRange(emailChanges);
            }

            var refreshTokens = await context.RefreshTokens
                .Where(rt => rt.UserId == userId)
                .ToListAsync(ct);
            if (refreshTokens.Count > 0)
            {
                context.RefreshTokens.RemoveRange(refreshTokens);
            }

            var userRoles = await context.UserRoles
                .Where(ur => ur.UserId == userId)
                .ToListAsync(ct);
            if (userRoles.Count > 0)
            {
                context.UserRoles.RemoveRange(userRoles);
            }

            var userClaims = await context.UserClaims
                .Where(uc => uc.UserId == userId)
                .ToListAsync(ct);
            if (userClaims.Count > 0)
            {
                context.UserClaims.RemoveRange(userClaims);
            }

            var userLogins = await context.UserLogins
                .Where(ul => ul.UserId == userId)
                .ToListAsync(ct);
            if (userLogins.Count > 0)
            {
                context.UserLogins.RemoveRange(userLogins);
            }

            var userTokens = await context.UserTokens
                .Where(ut => ut.UserId == userId)
                .ToListAsync(ct);
            if (userTokens.Count > 0)
            {
                context.UserTokens.RemoveRange(userTokens);
            }

            if (!string.IsNullOrWhiteSpace(targetEmail))
            {
                var otpCodes = await context.OtpCodes
                    .Where(o => o.Email.ToLower() == targetEmail)
                    .ToListAsync(ct);
                if (otpCodes.Count > 0)
                {
                    context.OtpCodes.RemoveRange(otpCodes);
                }
            }

            await context.SaveChangesAsync(ct);

            // 3. Delete the ApplicationUser record itself
            var deleteResult = await userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                throw AppException.Conflict(PermanentDeleteEligibilityEvaluator.Localize(
                    "Unable to permanently delete this user account due to active dependencies.",
                    "تعذر حذف حساب هذا المستخدم نهائيًا بسبب وجود ارتباطات نشطة."));
            }

            // 4. Preserve AuditLogs (intentionally unlinked from AspNetUsers FK)
            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.PermanentlyDeleted",
                EntityType: "User",
                EntityId: userId,
                TargetUserId: userId,
                PreviousValues: new Dictionary<string, object?>
                {
                    ["email"] = targetEmail,
                    ["removedMemberships"] = removedMembershipTenants
                }),
                saveChanges: false,
                ct: ct);

            await context.SaveChangesAsync(ct);
            await permissionService.IncrementVersionAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict(PermanentDeleteEligibilityEvaluator.Localize(
                "This user cannot be permanently deleted because historical or business records still reference this account.",
                "لا يمكن حذف هذا المستخدم نهائيًا لوجود سجلات تاريخية أو تجارية مرتبطة بهذا الحساب."));
        }

        sessionValidationService.InvalidateUser(userId);
        permissionService.InvalidateLocalCache();

        return Unit.Value;
    }
}
