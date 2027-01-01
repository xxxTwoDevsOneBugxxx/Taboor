using System.Data;
using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Options;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.Members;

public record AddOrInviteTenantMemberCommand(
    Guid TenantId,
    TenantRole Role,
    string? JobTitle,
    string? ExistingUserId = null,
    string? FullName = null,
    string? Email = null,
    string? PhoneNumber = null
) : IRequest<TenantMemberDto>;

public class AddOrInviteTenantMemberValidator : AbstractValidator<AddOrInviteTenantMemberCommand>
{
    public AddOrInviteTenantMemberValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.JobTitle).MaximumLength(100).When(x => !string.IsNullOrWhiteSpace(x.JobTitle));

        When(x => string.IsNullOrWhiteSpace(x.ExistingUserId), () =>
        {
            RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
            RuleFor(x => x.PhoneNumber).NotEmpty().MaximumLength(20);
        });
    }
}

public class AddOrInviteTenantMemberCommandHandler(
    IApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IOptions<TenantDefaultsOptions> defaultsOptions,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IConfiguration configuration,
    IAuditLogService auditLogService,
    ILogger<AddOrInviteTenantMemberCommandHandler> logger,
    IPlatformSettingsService? platformSettingsService = null,
    Microsoft.Extensions.Localization.IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    IEmailManagementService? emailManagementService = null)
    : IRequestHandler<AddOrInviteTenantMemberCommand, TenantMemberDto>
{
    public async Task<TenantMemberDto> Handle(AddOrInviteTenantMemberCommand request, CancellationToken ct)
    {
        var actorUserId = currentUserService.UserId;
        await TenantMembershipRules.EnsureOwnershipPermissionIfNeededAsync(
            permissionService, actorUserId, existingRole: null, targetRole: request.Role, ct);

        var defaults = defaultsOptions.Value;
        TenantMember member;
        Tenant tenant;
        ApplicationUser user;
        UserInvitation? createdInvitation = null;
        string? rawToken = null;
        bool isInvited = false;

        await using (var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            try
            {
                await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

                tenant = await context.Tenants.FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
                    ?? throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");

                if (tenant.IsDeleted)
                {
                    throw AppException.Conflict("Cannot add members to a deleted company.");
                }

                if (!string.IsNullOrWhiteSpace(request.ExistingUserId))
                {
                    user = await userManager.FindByIdAsync(request.ExistingUserId.Trim())
                        ?? throw AppException.NotFound("User not found.");

                    if (user.IsDeleted || user.IsCurrentlyBlocked || !user.IsActivated)
                    {
                        throw AppException.Conflict("Selected user account is not eligible to join this company.");
                    }
                }
                else
                {
                    var normalizedEmail = request.Email!.Trim().ToLowerInvariant();
                    var existingUser = await userManager.FindByEmailAsync(normalizedEmail);
                    if (existingUser is not null)
                    {
                        if (existingUser.IsDeleted || existingUser.IsCurrentlyBlocked || !existingUser.IsActivated)
                        {
                            throw AppException.Conflict("Existing account for this email is not eligible.");
                        }

                        user = existingUser;
                    }
                    else
                    {
                        if (!string.IsNullOrWhiteSpace(actorUserId) &&
                            !await permissionService.HasPermissionAsync(actorUserId, Permissions.Users.Create, ct))
                        {
                            throw AppException.Forbidden("Inviting a new user requires Platform.Users.Create permission.");
                        }

                        user = new ApplicationUser
                        {
                            UserName = normalizedEmail,
                            Email = normalizedEmail,
                            FullName = request.FullName!.Trim(),
                            PhoneNumber = request.PhoneNumber!.Trim(),
                            EmailConfirmed = false,
                            IsActivated = false,
                            IsBlocked = false,
                            IsDeleted = false,
                            PreferredLanguage = defaults.DefaultLanguage,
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

                        isInvited = true;
                    }
                }

                if (!await userManager.IsInRoleAsync(user, SD.Business))
                {
                    await userManager.AddToRoleAsync(user, SD.Business);
                }

                var duplicate = await context.TenantMembers
                    .AsNoTracking()
                    .AnyAsync(m => m.TenantId == tenant.Id && m.UserId == user.Id, ct);

                if (duplicate)
                {
                    throw AppException.Conflict("User is already a member of this company.");
                }

                await TenantMembershipRules.EnsureStaffCapacityAsync(context, tenant, isAlreadyReservedInvitation: false, ct);

                member = TenantMember.Create(tenant.Id, user.Id, request.Role, request.JobTitle, isActive: !isInvited);
                context.TenantMembers.Add(member);

                if (isInvited)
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

                    var expiryHours = authSettings is { SectionVersion: > 0 }
                        ? authSettings.InvitationExpiryHours
                        : (configuration.GetValue<int?>("Users:InvitationExpiryHours") ?? authSettings?.InvitationExpiryHours ?? 48);
                    rawToken = UserDomainHelpers.GenerateSecureToken();
                    var tokenHash = UserDomainHelpers.HashToken(rawToken);
                    createdInvitation = UserInvitation.Create(
                        user.Id,
                        user.Email!,
                        tokenHash,
                        DateTime.UtcNow.AddHours(expiryHours),
                        actorUserId,
                        tenantId: tenant.Id,
                        invitedTenantRole: request.Role);
                    context.UserInvitations.Add(createdInvitation);
                }

                await context.SaveChangesAsync(ct);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: isInvited ? "Tenant.MemberInvited" : "Tenant.MemberAdded",
                    EntityType: "TenantMember",
                    EntityId: member.Id.ToString(),
                    TargetUserId: user.Id,
                    NewValues: new Dictionary<string, object?>
                    {
                        ["tenantName"] = tenant.Name,
                        ["memberRole"] = member.Role.ToString(),
                        ["jobTitle"] = member.JobTitle,
                        ["isActive"] = member.IsActive
                    },
                    EventKey: isInvited ? HistoryEventKeys.TenantMemberInvited : HistoryEventKeys.TenantMemberAdded,
                    ActionKey: isInvited ? HistoryActionKeys.Invite : HistoryActionKeys.Membership,
                    ModuleKey: HistoryModuleKeys.Tenants,
                    ResourceNameSnapshot: $"{user.FullName} — {tenant.Name}",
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

        if (createdInvitation is not null && rawToken is not null)
        {
            var expiryHours = (int)Math.Max(1, Math.Round((createdInvitation.ExpiresAt - createdInvitation.CreatedAt).TotalHours));
            var origin = (configuration["Dashboard:Origin"] ?? "https://localhost:3000").TrimEnd('/');
            var inviteUrl = $"{origin}/accept-invitation?token={Uri.EscapeDataString(rawToken)}";
            var language = user.PreferredLanguage ?? defaults.DefaultLanguage;
            var subject = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase)
                ? $"طابور - دعوة انضمام إلى {tenant.Name}"
                : $"Taboor - Invitation to join {tenant.Name}";

            try
            {
                if (emailManagementService is not null)
                {
                    await emailManagementService.SendTemplatedEmailAsync(
                        EmailTemplateKeys.UserInvitation,
                        user.Email!,
                        language,
                        new Dictionary<string, string?>
                        {
                            ["UserName"] = user.FullName,
                            ["InvitationUrl"] = inviteUrl,
                            ["ExpiryHours"] = expiryHours.ToString(CultureInfo.InvariantCulture)
                        },
                        deliveryPurpose: "TenantMemberInvitation",
                        ct: ct);
                }
                else
                {
                    var html = emailTemplateService.GenerateUserInvitationEmail(user.FullName, inviteUrl, expiryHours, language);
                    await emailSender.SendEmailAsync(user.Email!, subject, html);
                }
                createdInvitation.MarkSent();
            }
            catch (Exception ex)
            {
                createdInvitation.MarkDeliveryFailed(ex.Message);
                logger.LogWarning(ex, "Failed sending tenant member invitation email for tenant {TenantId}", tenant.Id);
            }

            await context.SaveChangesAsync(ct);
        }

        var canViewSensitive = string.IsNullOrWhiteSpace(actorUserId) ||
            await permissionService.HasPermissionAsync(actorUserId, Permissions.Tenants.ViewSensitiveData, ct);

        return new TenantMemberDto(
            Id: member.Id,
            UserId: user.Id,
            FullName: user.FullName,
            Email: canViewSensitive ? user.Email : null,
            PhoneNumber: canViewSensitive ? user.PhoneNumber : null,
            Role: member.Role,
            JobTitle: member.JobTitle,
            IsActive: member.IsActive,
            HasPendingInvitation: isInvited,
            JoinedAt: member.JoinedAt);
    }
}
