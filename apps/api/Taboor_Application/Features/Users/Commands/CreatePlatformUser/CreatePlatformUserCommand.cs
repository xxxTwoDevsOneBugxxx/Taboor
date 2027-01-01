using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Queries.GetPlatformUserById;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.CreatePlatformUser;

public record CreatePlatformUserCommand(
    string FullName,
    string Email,
    string? PhoneNumber,
    string? NationalId,
    string? PreferredLanguage,
    IReadOnlyList<string>? RoleIds
) : IRequest<CreateUserResultDto>;

public class CreatePlatformUserValidator : AbstractValidator<CreatePlatformUserCommand>
{
    public CreatePlatformUserValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.PhoneNumber).MaximumLength(20).When(x => x.PhoneNumber != null);
        RuleFor(x => x.NationalId).MaximumLength(30).When(x => x.NationalId != null);
        RuleFor(x => x.PreferredLanguage).MaximumLength(10).When(x => x.PreferredLanguage != null);
    }
}

public class CreatePlatformUserCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IAuditLogService auditLogService,
    IConfiguration configuration,
    ISender sender,
    IPlatformSettingsService? platformSettingsService = null,
    Microsoft.Extensions.Localization.IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    IEmailManagementService? emailManagementService = null)
    : IRequestHandler<CreatePlatformUserCommand, CreateUserResultDto>
{
    public async Task<CreateUserResultDto> Handle(CreatePlatformUserCommand request, CancellationToken ct)
    {
        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(ct)
            : null;
        if (authSettings is { InvitationRegistrationEnabled: false })
        {
            var msg = settingsLocalizer?["Authentication.Runtime.InvitationRegistrationDisabled"].Value
                ?? "Invitation-based registration is currently disabled.";
            throw AppException.Forbidden(msg, "INVITATION_REGISTRATION_DISABLED");
        }
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var normalizedUpperEmail = normalizedEmail.ToUpperInvariant();
        var phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        var nationalId = string.IsNullOrWhiteSpace(request.NationalId) ? null : request.NationalId.Trim();
        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;
        var language = localization is not null
            ? localization.ResolveEffectiveLanguage(userPreferredLanguage: request.PreferredLanguage)
            : (string.IsNullOrWhiteSpace(request.PreferredLanguage) ? "en" : request.PreferredLanguage.Trim().ToLowerInvariant());

        // Check email uniqueness across ALL users including soft-deleted (reserved emails)
        var emailExists = await context.ApplicationUsers
            .AsNoTracking()
            .AnyAsync(u => u.NormalizedEmail == normalizedUpperEmail || (u.Email != null && u.Email.ToLower() == normalizedEmail), ct);
        if (emailExists)
        {
            throw AppException.Conflict("A user with this email address already exists.");
        }

        if (phone != null && await context.ApplicationUsers.AsNoTracking().AnyAsync(u => u.PhoneNumber == phone, ct))
        {
            throw AppException.Conflict("A user with this phone number already exists.");
        }

        if (nationalId != null && await context.ApplicationUsers.AsNoTracking().AnyAsync(u => u.NationalId == nationalId, ct))
        {
            throw AppException.Conflict("A user with this national ID already exists.");
        }

        var requestedRoleIds = request.RoleIds?
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];

        if (requestedRoleIds.Count > 0 && !string.IsNullOrWhiteSpace(currentUserService.UserId))
        {
            var canManageRoles = await permissionService.HasPermissionAsync(
                currentUserService.UserId,
                Permissions.Users.ManageRoles,
                ct);
            if (!canManageRoles)
            {
                throw AppException.Forbidden("You do not have permission to assign roles during user creation.");
            }
        }

        var validatedRoles = await UserDomainHelpers.ValidateRequestedRolesAsync(
            context,
            permissionService,
            currentUserService,
            requestedRoleIds,
            new HashSet<string>(StringComparer.Ordinal),
            ct);

        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            FullName = request.FullName.Trim(),
            PhoneNumber = phone,
            NationalId = nationalId,
            PreferredLanguage = language,
            EmailConfirmed = false,
            IsActivated = false,
            IsBlocked = false,
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow
        };

        var createResult = await userManager.CreateAsync(user);
        if (!createResult.Succeeded)
        {
            var errors = createResult.Errors
                .GroupBy(e => e.Code)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
            throw AppException.Validation(errors);
        }

        foreach (var role in validatedRoles)
        {
            if (!string.IsNullOrWhiteSpace(role.Name))
            {
                await userManager.AddToRoleAsync(user, role.Name);
            }
        }

        var expiryHours = authSettings is { SectionVersion: > 0 }
            ? authSettings.InvitationExpiryHours
            : (configuration.GetValue<int?>("Users:InvitationExpiryHours") ?? authSettings?.InvitationExpiryHours ?? 48);
        var rawToken = UserDomainHelpers.GenerateSecureToken();
        var tokenHash = UserDomainHelpers.HashToken(rawToken);
        var invitation = UserInvitation.Create(
            user.Id,
            normalizedEmail,
            tokenHash,
            DateTime.UtcNow.AddHours(expiryHours),
            currentUserService.UserId);

        context.UserInvitations.Add(invitation);
        await context.SaveChangesAsync(ct);

        var origin = (configuration["Dashboard:Origin"] ?? "https://localhost:3000").TrimEnd('/');
        var inviteUrl = $"{origin}/accept-invitation?token={Uri.EscapeDataString(rawToken)}";

        bool emailDelivered;
        string? deliveryError = null;
        try
        {
            if (emailManagementService is not null)
            {
                await emailManagementService.SendTemplatedEmailAsync(
                    EmailTemplateKeys.UserInvitation,
                    normalizedEmail,
                    language,
                    new Dictionary<string, string?>
                    {
                        ["UserName"] = user.FullName,
                        ["InvitationUrl"] = inviteUrl,
                        ["ExpiryHours"] = expiryHours.ToString(CultureInfo.InvariantCulture)
                    },
                    deliveryPurpose: "UserInvitation",
                    ct: ct);
            }
            else
            {
                var html = emailTemplateService.GenerateUserInvitationEmail(user.FullName, inviteUrl, expiryHours, language);
                var subject = language.StartsWith("ar") ? "طابور - دعوة تفعيل الحساب" : "Taboor - Account Invitation";
                await emailSender.SendEmailAsync(normalizedEmail, subject, html);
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
            Action: "User.Created",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            NewValues: new Dictionary<string, object?>
            {
                ["fullName"] = user.FullName,
                ["email"] = user.Email,
                ["roles"] = validatedRoles.Select(r => r.Name).ToList(),
                ["invitationId"] = invitation.Id,
                ["emailDelivered"] = emailDelivered
            }), saveChanges: true, ct: ct);

        var detail = await sender.Send(new GetPlatformUserByIdQuery(user.Id), ct);
        return new CreateUserResultDto(detail, emailDelivered, deliveryError);
    }
}
