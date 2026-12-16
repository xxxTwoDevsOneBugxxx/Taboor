using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.AcceptInvitation;

public record AcceptInvitationCommand(
    string Token,
    string NewPassword
) : IRequest<Unit>;

public class AcceptInvitationValidator : AbstractValidator<AcceptInvitationCommand>
{
    public AcceptInvitationValidator()
    {
        RuleFor(x => x.Token).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MaximumLength(256);
    }
}

public class AcceptInvitationCommandHandler(
    IApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IAuditLogService auditLogService,
    IPlatformSettingsService? platformSettingsService = null,
    IDynamicPasswordPolicyService? dynamicPasswordPolicyService = null,
    ISecurityRuntimeService? securityRuntimeService = null)
    : IRequestHandler<AcceptInvitationCommand, Unit>
{
    public async Task<Unit> Handle(AcceptInvitationCommand request, CancellationToken ct)
    {
        var tokenHash = UserDomainHelpers.HashToken(request.Token);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var invitation = await context.UserInvitations
                .AsNoTracking()
                .FirstOrDefaultAsync(inv => inv.TokenHash == tokenHash, ct);

            if (invitation == null)
            {
                throw AppException.Validation("Invalid or expired invitation link.");
            }

            if (invitation.Status == InvitationStatus.Accepted)
            {
                throw AppException.Conflict("This invitation has already been used.");
            }

            if (invitation.Status == InvitationStatus.Cancelled || invitation.Status == InvitationStatus.Revoked)
            {
                throw AppException.Conflict("This invitation is no longer valid.");
            }

            if (invitation.ExpiresAt <= DateTime.UtcNow)
            {
                throw AppException.Conflict("This invitation has expired.");
            }

            var user = await userManager.FindByIdAsync(invitation.UserId);
            if (user == null || user.IsDeleted || user.IsCurrentlyBlocked)
            {
                throw AppException.Forbidden("This account is not eligible for activation.");
            }

            if (user.IsActivated)
            {
                throw AppException.Conflict("This account has already been activated.");
            }

            IdentityResult passwordResult;
            if (await userManager.HasPasswordAsync(user))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
                passwordResult = await userManager.ResetPasswordAsync(user, resetToken, request.NewPassword);
            }
            else
            {
                passwordResult = await userManager.AddPasswordAsync(user, request.NewPassword);
            }

            if (!passwordResult.Succeeded)
            {
                var errors = passwordResult.Errors
                    .GroupBy(e => e.Code)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
                throw AppException.Validation(errors);
            }

            var claimed = await context.UserInvitations
                .Where(inv => inv.Id == invitation.Id
                              && inv.Status == InvitationStatus.Pending
                              && inv.ExpiresAt > DateTime.UtcNow)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(inv => inv.Status, InvitationStatus.Accepted)
                    .SetProperty(inv => inv.AcceptedAt, DateTime.UtcNow), ct);

            if (claimed == 0)
            {
                throw AppException.Conflict("This invitation has already been used.");
            }

            user.MarkActivated();
            await userManager.UpdateAsync(user);

            var secSettings = platformSettingsService is not null
                ? await platformSettingsService.GetSecuritySettingsAsync(ct)
                : null;
            if (dynamicPasswordPolicyService is not null && secSettings is not null)
            {
                await dynamicPasswordPolicyService.RecordPasswordHistoryAsync(
                    user.Id,
                    user.PasswordHash,
                    secSettings.PasswordHistoryCount,
                    ct);
            }

            if (invitation.TenantId.HasValue)
            {
                await TenantMembershipRules.LockTenantAsync(context, invitation.TenantId.Value, ct);

                var tenant = await context.Tenants
                    .FirstOrDefaultAsync(t => t.Id == invitation.TenantId.Value, ct);

                if (tenant is not null && !tenant.IsDeleted)
                {
                    await TenantMembershipRules.EnsureStaffCapacityAsync(
                        context,
                        tenant,
                        isAlreadyReservedInvitation: true,
                        ct);

                    var pendingMember = await context.TenantMembers
                        .FirstOrDefaultAsync(m => m.TenantId == tenant.Id && m.UserId == user.Id, ct);

                    if (pendingMember is not null && !pendingMember.IsActive)
                    {
                        pendingMember.Activate();
                    }

                    // Activate pending company ONLY if it is in Pending onboarding state (never auto-reactivate Suspended/Deleted).
                    if (tenant.Status == TenantStatus.Pending && pendingMember?.Role == TenantRole.Owner)
                    {
                        tenant.Activate();
                    }
                }
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.InvitationAccepted",
                EntityType: "UserInvitation",
                EntityId: invitation.Id.ToString(),
                TargetUserId: user.Id,
                ActorUserIdOverride: user.Id,
                NewValues: new Dictionary<string, object?> { ["email"] = user.Email }),
                saveChanges: true,
                ct: ct);

            await transaction.CommitAsync(ct);

            if (securityRuntimeService is not null && secSettings is not null)
            {
                await securityRuntimeService.NotifyPasswordChangedAsync(
                    user,
                    $"invite:{invitation.Id:N}",
                    secSettings,
                    ct);
            }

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
            throw AppException.Conflict("This invitation has already been processed.");
        }
    }
}
