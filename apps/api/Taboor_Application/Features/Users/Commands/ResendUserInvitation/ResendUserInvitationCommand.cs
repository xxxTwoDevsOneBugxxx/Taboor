using System.Data;
using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Queries.GetPlatformUserById;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.ResendUserInvitation;

public record ResendUserInvitationCommand(string UserId) : IRequest<CreateUserResultDto>;

public class ResendUserInvitationCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IAuditLogService auditLogService,
    IConfiguration configuration,
    ISender sender,
    IPlatformSettingsService? platformSettingsService = null,
    IEmailManagementService? emailManagementService = null)
    : IRequestHandler<ResendUserInvitationCommand, CreateUserResultDto>
{
    public async Task<CreateUserResultDto> Handle(ResendUserInvitationCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("Cannot send an invitation to a deleted user.");
        }

        if (user.IsCurrentlyBlocked)
        {
            throw AppException.Conflict("Cannot send an invitation to a blocked user.");
        }

        if (user.IsActivated)
        {
            throw AppException.Conflict("This user account is already active.");
        }

        if (string.IsNullOrWhiteSpace(user.Email))
        {
            throw AppException.Validation("User does not have a valid email address.");
        }

        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(ct)
            : null;
        var expiryHours = authSettings is { SectionVersion: > 0 }
            ? authSettings.InvitationExpiryHours
            : (configuration.GetValue<int?>("Users:InvitationExpiryHours") ?? authSettings?.InvitationExpiryHours ?? 48);
        var rawToken = UserDomainHelpers.GenerateSecureToken();
        var tokenHash = UserDomainHelpers.HashToken(rawToken);
        UserInvitation invitation;

        await using (var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            var latestUserState = await context.ApplicationUsers
                .AsNoTracking()
                .Where(u => u.Id == user.Id)
                .Select(u => new { u.IsDeleted, u.IsActivated, u.BlockedUntil })
                .FirstOrDefaultAsync(ct);

            if (latestUserState == null)
            {
                throw AppException.NotFound("User not found.");
            }

            if (latestUserState.IsDeleted || latestUserState.IsActivated ||
                (latestUserState.BlockedUntil.HasValue && latestUserState.BlockedUntil.Value > DateTime.UtcNow))
            {
                throw AppException.Conflict("User state changed; invitation cannot be resent.");
            }

            var revokedAt = DateTime.UtcNow;
            await context.UserInvitations
                .Where(inv => inv.UserId == user.Id && inv.Status == InvitationStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(inv => inv.Status, InvitationStatus.Revoked)
                    .SetProperty(inv => inv.CancelledAt, revokedAt)
                    .SetProperty(inv => inv.CancelledByUserId, currentUserService.UserId), ct);

            invitation = UserInvitation.Create(
                user.Id,
                user.Email,
                tokenHash,
                DateTime.UtcNow.AddHours(expiryHours),
                currentUserService.UserId);

            context.UserInvitations.Add(invitation);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var origin = (configuration["Dashboard:Origin"] ?? "https://localhost:3000").TrimEnd('/');
        var inviteUrl = $"{origin}/accept-invitation?token={Uri.EscapeDataString(rawToken)}";
        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;
        var language = localization is not null
            ? localization.ResolveEffectiveLanguage(userPreferredLanguage: user.PreferredLanguage)
            : (user.PreferredLanguage ?? "en");

        bool emailDelivered;
        string? deliveryError = null;
        try
        {
            if (emailManagementService is not null)
            {
                await emailManagementService.SendTemplatedEmailAsync(
                    EmailTemplateKeys.UserInvitation,
                    user.Email,
                    language,
                    new Dictionary<string, string?>
                    {
                        ["UserName"] = user.FullName,
                        ["InvitationUrl"] = inviteUrl,
                        ["ExpiryHours"] = expiryHours.ToString(CultureInfo.InvariantCulture)
                    },
                    deliveryPurpose: "UserInvitationResend",
                    ct: ct);
            }
            else
            {
                var html = emailTemplateService.GenerateUserInvitationEmail(user.FullName, inviteUrl, expiryHours, language);
                var subject = language.StartsWith("ar") ? "طابور - دعوة تفعيل الحساب" : "Taboor - Account Invitation";
                await emailSender.SendEmailAsync(user.Email, subject, html);
            }
            invitation.MarkSent();
            emailDelivered = true;
        }
        catch (Exception ex)
        {
            invitation.MarkDeliveryFailed(ex.Message);
            emailDelivered = false;
            deliveryError = ex.Message;
        }

        await context.SaveChangesAsync(ct);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.InvitationResent",
            EntityType: "UserInvitation",
            EntityId: invitation.Id.ToString(),
            TargetUserId: user.Id,
            NewValues: new Dictionary<string, object?>
            {
                ["email"] = user.Email,
                ["emailDelivered"] = emailDelivered
            }), saveChanges: true, ct: ct);

        var detail = await sender.Send(new GetPlatformUserByIdQuery(user.Id), ct);
        return new CreateUserResultDto(detail, emailDelivered, deliveryError);
    }
}
