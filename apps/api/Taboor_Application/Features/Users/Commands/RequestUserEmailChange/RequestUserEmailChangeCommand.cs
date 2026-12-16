using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.RequestUserEmailChange;

public record RequestUserEmailChangeCommand(
    string UserId,
    string NewEmail
) : IRequest<Unit>;

public class RequestUserEmailChangeValidator : AbstractValidator<RequestUserEmailChangeCommand>
{
    public RequestUserEmailChangeValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.NewEmail).NotEmpty().EmailAddress().MaximumLength(256);
    }
}

public class RequestUserEmailChangeCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IAuditLogService auditLogService,
    IConfiguration configuration,
    IPlatformSettingsService? platformSettingsService = null,
    IEmailManagementService? emailManagementService = null)
    : IRequestHandler<RequestUserEmailChangeCommand, Unit>
{
    public async Task<Unit> Handle(RequestUserEmailChangeCommand request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(request.UserId);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("Cannot change email for a deleted user.");
        }

        var normalizedNewEmail = request.NewEmail.Trim().ToLowerInvariant();
        var normalizedNewUpper = normalizedNewEmail.ToUpperInvariant();
        var currentEmail = user.Email?.Trim().ToLowerInvariant() ?? string.Empty;

        if (normalizedNewEmail == currentEmail)
        {
            throw AppException.Validation("The new email address must be different from the current email address.");
        }

        var duplicateUserExists = await context.ApplicationUsers
            .AsNoTracking()
            .AnyAsync(u => u.Id != user.Id
                && (u.NormalizedEmail == normalizedNewUpper || (u.Email != null && u.Email.ToLower() == normalizedNewEmail)), ct);
        if (duplicateUserExists)
        {
            throw AppException.Conflict("This email address is already in use.");
        }

        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(ct)
            : null;
        var now = DateTime.UtcNow;
        var origin = (configuration["Dashboard:Origin"] ?? "https://localhost:3000").TrimEnd('/');
        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;
        var language = localization is not null
            ? localization.ResolveEffectiveLanguage(userPreferredLanguage: user.PreferredLanguage)
            : (user.PreferredLanguage ?? "en");

        // Invited (unactivated) user: update email immediately, invalidate old invitations, and issue a new invitation
        if (!user.IsActivated)
        {
            var pendingInvitations = await context.UserInvitations
                .Where(inv => inv.UserId == user.Id && inv.Status == InvitationStatus.Pending)
                .ToListAsync(ct);

            foreach (var inv in pendingInvitations)
            {
                inv.Revoke(currentUserService.UserId);
            }

            user.Email = normalizedNewEmail;
            user.UserName = normalizedNewEmail;
            user.UpdatedAt = now;
            var updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw AppException.Validation(string.Join("; ", updateResult.Errors.Select(e => e.Description)));
            }

            var expiryHours = authSettings is { SectionVersion: > 0 }
                ? authSettings.InvitationExpiryHours
                : (configuration.GetValue<int?>("Users:InvitationExpiryHours") ?? authSettings?.InvitationExpiryHours ?? 48);
            var rawInviteToken = UserDomainHelpers.GenerateSecureToken();
            var newInvitation = UserInvitation.Create(
                user.Id,
                normalizedNewEmail,
                UserDomainHelpers.HashToken(rawInviteToken),
                now.AddHours(expiryHours),
                currentUserService.UserId);

            context.UserInvitations.Add(newInvitation);
            await context.SaveChangesAsync(ct);

            var inviteUrl = $"{origin}/accept-invitation?token={Uri.EscapeDataString(rawInviteToken)}";
            try
            {
                if (emailManagementService is not null)
                {
                    await emailManagementService.SendTemplatedEmailAsync(
                        EmailTemplateKeys.UserInvitation,
                        normalizedNewEmail,
                        language,
                        new Dictionary<string, string?>
                        {
                            ["UserName"] = user.FullName,
                            ["InvitationUrl"] = inviteUrl,
                            ["ExpiryHours"] = expiryHours.ToString(CultureInfo.InvariantCulture)
                        },
                        deliveryPurpose: "PendingUserEmailChangeInvitation",
                        ct: ct);
                }
                else
                {
                    var html = emailTemplateService.GenerateUserInvitationEmail(user.FullName, inviteUrl, expiryHours, language);
                    var subject = language.StartsWith("ar") ? "طابور - دعوة تفعيل الحساب" : "Taboor - Account Invitation";
                    await emailSender.SendEmailAsync(normalizedNewEmail, subject, html);
                }
                newInvitation.MarkSent();
            }
            catch (Exception ex)
            {
                newInvitation.MarkDeliveryFailed(ex.Message);
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.EmailChanged",
                EntityType: "User",
                EntityId: user.Id,
                TargetUserId: user.Id,
                PreviousValues: new Dictionary<string, object?> { ["email"] = currentEmail },
                NewValues: new Dictionary<string, object?> { ["email"] = normalizedNewEmail }),
                saveChanges: true,
                ct: ct);

            return Unit.Value;
        }

        // Active user: create PendingEmailChange, keep original email active until verified
        var pendingConflict = await context.PendingEmailChanges
            .AsNoTracking()
            .AnyAsync(p => p.UserId != user.Id
                && p.NewEmail == normalizedNewEmail
                && p.CompletedAt == null
                && p.CancelledAt == null
                && p.ExpiresAt > now, ct);

        if (pendingConflict)
        {
            throw AppException.Conflict("This email address is already reserved by another pending change.");
        }

        var existingUserPending = await context.PendingEmailChanges
            .Where(p => p.UserId == user.Id && p.CompletedAt == null && p.CancelledAt == null)
            .ToListAsync(ct);

        foreach (var oldPending in existingUserPending)
        {
            oldPending.Cancel();
        }

        var emailChangeExpiryHours = authSettings is { SectionVersion: > 0 }
            ? authSettings.EmailChangeExpiryHours
            : (configuration.GetValue<int?>("Users:EmailChangeExpiryHours") ?? authSettings?.EmailChangeExpiryHours ?? 24);
        var rawToken = UserDomainHelpers.GenerateSecureToken();
        var pendingChange = PendingEmailChange.Create(
            user.Id,
            currentEmail,
            normalizedNewEmail,
            UserDomainHelpers.HashToken(rawToken),
            now.AddHours(emailChangeExpiryHours),
            currentUserService.UserId);

        context.PendingEmailChanges.Add(pendingChange);
        await context.SaveChangesAsync(ct);

        var verifyUrl = $"{origin}/verify-email-change?token={Uri.EscapeDataString(rawToken)}";
        if (emailManagementService is not null)
        {
            await emailManagementService.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailChangeVerification,
                normalizedNewEmail,
                language,
                new Dictionary<string, string?>
                {
                    ["UserName"] = user.FullName,
                    ["NewEmail"] = normalizedNewEmail,
                    ["VerifyUrl"] = verifyUrl,
                    ["ExpiryHours"] = emailChangeExpiryHours.ToString(CultureInfo.InvariantCulture)
                },
                deliveryPurpose: "EmailChangeVerification",
                ct: ct);
        }
        else
        {
            var verifyHtml = emailTemplateService.GenerateEmailChangeVerificationEmail(
                user.FullName,
                verifyUrl,
                normalizedNewEmail,
                emailChangeExpiryHours,
                language);
            var verifySubject = language.StartsWith("ar")
                ? "طابور - تأكيد تغيير البريد الإلكتروني"
                : "Taboor - Confirm Email Change";
            await emailSender.SendEmailAsync(normalizedNewEmail, verifySubject, verifyHtml);
        }

        if (!string.IsNullOrWhiteSpace(currentEmail))
        {
            try
            {
                if (emailManagementService is not null)
                {
                    await emailManagementService.SendTemplatedEmailAsync(
                        EmailTemplateKeys.EmailChangeNotification,
                        currentEmail,
                        language,
                        new Dictionary<string, string?>
                        {
                            ["UserName"] = user.FullName,
                            ["NewEmail"] = normalizedNewEmail
                        },
                        deliveryPurpose: "EmailChangeNotification",
                        ct: ct);
                }
                else
                {
                    var notifyHtml = emailTemplateService.GenerateEmailChangeNotificationEmail(
                        user.FullName,
                        normalizedNewEmail,
                        language);
                    var notifySubject = language.StartsWith("ar")
                        ? "طابور - تنبيه طلب تغيير البريد الإلكتروني"
                        : "Taboor - Email Change Requested";
                    await emailSender.SendEmailAsync(currentEmail, notifySubject, notifyHtml);
                }
            }
            catch
            {
                // Best-effort security notice to original email
            }
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.EmailChangeRequested",
            EntityType: "PendingEmailChange",
            EntityId: pendingChange.Id.ToString(),
            TargetUserId: user.Id,
            PreviousValues: new Dictionary<string, object?> { ["email"] = currentEmail },
            NewValues: new Dictionary<string, object?> { ["pendingEmail"] = normalizedNewEmail }),
            saveChanges: true,
            ct: ct);

        return Unit.Value;
    }
}
