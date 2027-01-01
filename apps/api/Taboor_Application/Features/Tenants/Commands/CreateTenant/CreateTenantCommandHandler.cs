using System.Data;
using System.Globalization;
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
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CreateTenant;

/// <summary>
/// Handler for CreateTenantCommand.
/// Supports 3-step onboarding (company profile with Egypt-first defaults, existing owner or invited new owner,
/// and optional initial Trial/Active subscription) in a single atomic database transaction.
/// </summary>
public class CreateTenantCommandHandler(
    IApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IOptions<TenantDefaultsOptions> defaultsOptions,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IConfiguration configuration,
    IAuditLogService auditLogService,
    IFeatureRegistry featureRegistry,
    IFeatureCacheService featureCache,
    ILogger<CreateTenantCommandHandler> logger,
    IPlatformSettingsService? platformSettingsService = null,
    Microsoft.Extensions.Localization.IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    IEmailManagementService? emailManagementService = null)
    : IRequestHandler<CreateTenantCommand, Guid>
{
    public async Task<Guid> Handle(CreateTenantCommand request, CancellationToken ct)
    {
        var actorUserId = currentUserService.UserId;
        if (!string.IsNullOrWhiteSpace(actorUserId))
        {
            if (!await permissionService.HasPermissionAsync(actorUserId, Permissions.Tenants.ManageOwnership, ct))
            {
                throw AppException.Forbidden("Assigning an initial company owner requires Platform.Tenants.ManageOwnership permission.");
            }

            if (request.AssignSubscription && request.PlanId.HasValue &&
                !await permissionService.HasPermissionAsync(actorUserId, Permissions.Subscriptions.Create, ct))
            {
                throw AppException.Forbidden("Assigning an initial subscription requires Platform.Subscriptions.Create permission.");
            }
        }

        var defaults = defaultsOptions.Value;
        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;
        var defaultCountry = localization is { SectionVersion: > 0 } ? localization.DefaultCountry : defaults.CountryCode;
        var defaultLanguage = localization is { SectionVersion: > 0 }
            ? localization.DefaultLanguage
            : (localization?.ResolveEffectiveLanguage(tenantDefaultLanguage: defaults.DefaultLanguage) ?? defaults.DefaultLanguage);
        var defaultTimeZone = localization is { SectionVersion: > 0 } ? localization.DefaultTimeZone : defaults.TimeZone;
        var defaultCurrency = localization is { SectionVersion: > 0 } ? localization.DefaultCurrency : defaults.Currency;

        if (!string.IsNullOrWhiteSpace(request.Slug))
        {
            var explicitSlug = request.Slug.Trim().ToLowerInvariant();
            if (await context.Tenants.AnyAsync(t => t.Slug == explicitSlug, ct))
            {
                throw AppException.Conflict($"A tenant with slug '{explicitSlug}' already exists.");
            }
        }

        var resolvedSlug = await TenantSlugHelper.GenerateUniqueSlugAsync(context, request.Name, request.Slug, ct);

        Tenant tenant;
        ApplicationUser? ownerUser = null;
        UserInvitation? createdInvitation = null;
        string? rawInvitationToken = null;
        bool isPendingInvitation = false;
        Plan? assignedPlan = null;
        PlanPrice? assignedPrice = null;

        await using (var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            try
            {
                if (request.AssignSubscription && request.PlanId.HasValue)
                {
                    await context.Plans
                        .Where(p => p.Id == request.PlanId.Value)
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

                    assignedPlan = await context.Plans
                        .Include(p => p.Prices)
                        .FirstOrDefaultAsync(p => p.Id == request.PlanId.Value, ct);
                    if (assignedPlan is null)
                    {
                        throw AppException.NotFound($"Plan with ID ({request.PlanId.Value}) was not found.");
                    }

                    assignedPrice = PlanPricingResolver.ResolveActivePrice(
                        assignedPlan,
                        request.PlanPriceId,
                        request.BillingCycle);
                }

                // Resolve existing owner or invite a new owner
                if (!string.IsNullOrWhiteSpace(request.ExistingOwnerUserId))
                {
                    ownerUser = await userManager.FindByIdAsync(request.ExistingOwnerUserId.Trim());
                    if (ownerUser is null)
                    {
                        throw AppException.NotFound("Selected owner user was not found.");
                    }

                    if (ownerUser.IsDeleted || ownerUser.IsCurrentlyBlocked || !ownerUser.IsActivated)
                    {
                        throw AppException.Conflict("Selected user account is not eligible to become a company owner.");
                    }
                }
                else
                {
                    var normalizedOwnerEmail = request.OwnerEmail!.Trim().ToLowerInvariant();
                    ownerUser = await userManager.FindByEmailAsync(normalizedOwnerEmail);

                    if (ownerUser is not null)
                    {
                        if (ownerUser.IsDeleted || ownerUser.IsCurrentlyBlocked || !ownerUser.IsActivated)
                        {
                            throw AppException.Conflict("Existing account for this email is not eligible to become a company owner.");
                        }
                    }
                    else
                    {
                        if (!string.IsNullOrWhiteSpace(actorUserId) &&
                            !await permissionService.HasPermissionAsync(actorUserId, Permissions.Users.Create, ct))
                        {
                            throw AppException.Forbidden("Inviting a new owner user requires Platform.Users.Create permission.");
                        }

                        ownerUser = new ApplicationUser
                        {
                            UserName = normalizedOwnerEmail,
                            Email = normalizedOwnerEmail,
                            FullName = request.OwnerFullName!.Trim(),
                            PhoneNumber = request.OwnerPhone!.Trim(),
                            EmailConfirmed = false,
                            IsActivated = false,
                            IsBlocked = false,
                            IsDeleted = false,
                            PreferredLanguage = defaultLanguage,
                            CreatedAt = DateTime.UtcNow
                        };

                        var createResult = await userManager.CreateAsync(ownerUser);
                        if (!createResult.Succeeded)
                        {
                            var errors = createResult.Errors.Select(e => e.Description).ToArray();
                            throw AppException.Validation(new Dictionary<string, string[]>
                            {
                                ["OwnerEmail"] = errors
                            });
                        }

                        isPendingInvitation = true;
                    }
                }

                if (!await userManager.IsInRoleAsync(ownerUser, SD.Business))
                {
                    var roleResult = await userManager.AddToRoleAsync(ownerUser, SD.Business);
                    if (!roleResult.Succeeded)
                    {
                        var errors = roleResult.Errors.Select(e => e.Description).ToArray();
                        throw AppException.Validation(new Dictionary<string, string[]>
                        {
                            ["OwnerEmail"] = errors
                        });
                    }
                }

                var hasSubscription = assignedPlan is not null && assignedPrice is not null;
                var initialStatus = (!isPendingInvitation && hasSubscription)
                    ? TenantStatus.Active
                    : TenantStatus.Pending;

                tenant = Tenant.Create(
                    name: request.Name,
                    slug: resolvedSlug,
                    contactEmail: request.ContactEmail,
                    contactPhone: request.ContactPhone,
                    logoUrl: request.LogoUrl,
                    category: request.Category,
                    description: request.Description,
                    headquartersAddress: request.HeadquartersAddress,
                    websiteUrl: request.WebsiteUrl,
                    countryCode: defaultCountry,
                    defaultLanguage: defaultLanguage,
                    timeZone: defaultTimeZone,
                    currency: defaultCurrency,
                    creationSource: TenantCreationSource.PlatformAdmin,
                    initialStatus: initialStatus);

                var jobTitle = string.IsNullOrWhiteSpace(request.OwnerJobTitle)
                    ? null
                    : request.OwnerJobTitle.Trim();

                var ownerMember = TenantMember.Create(
                    tenant.Id,
                    ownerUser.Id,
                    TenantRole.Owner,
                    jobTitle,
                    isActive: !isPendingInvitation);

                context.Tenants.Add(tenant);
                context.TenantMembers.Add(ownerMember);

                if (isPendingInvitation)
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
                    rawInvitationToken = UserDomainHelpers.GenerateSecureToken();
                    var tokenHash = UserDomainHelpers.HashToken(rawInvitationToken);
                    createdInvitation = UserInvitation.Create(
                        ownerUser.Id,
                        ownerUser.Email!,
                        tokenHash,
                        DateTime.UtcNow.AddHours(expiryHours),
                        actorUserId,
                        tenantId: tenant.Id,
                        invitedTenantRole: TenantRole.Owner);
                    context.UserInvitations.Add(createdInvitation);
                }

                if (hasSubscription)
                {
                    TenantSubscription subscription;
                    if (request.IsTrial)
                    {
                        var trialDays = request.TrialDays ?? 14;
                        subscription = TenantSubscription.CreateTrial(
                            tenant.Id,
                            assignedPlan!.Id,
                            assignedPrice!.Id,
                            assignedPrice.Amount,
                            assignedPrice.Currency,
                            assignedPrice.BillingCycle,
                            assignedPlan.GetLimits(),
                            trialDays,
                            planNameSnapshot: assignedPlan.Name,
                            actorUserId: actorUserId);
                    }
                    else
                    {
                        var now = DateTime.UtcNow;
                        var endDate = TenantSubscription.AddBillingCycle(now, assignedPrice!.BillingCycle);
                        subscription = TenantSubscription.CreateActive(
                            tenant.Id,
                            assignedPlan!.Id,
                            assignedPrice.Id,
                            assignedPrice.Amount,
                            assignedPrice.Currency,
                            assignedPrice.BillingCycle,
                            assignedPlan.GetLimits(),
                            now,
                            endDate,
                            planNameSnapshot: assignedPlan.Name,
                            actorUserId: actorUserId);
                    }

                    context.TenantSubscriptions.Add(subscription);
                    await SubscriptionEntitlementSnapshotHelper.CaptureFromPlanAsync(
                        context, featureRegistry, subscription.Id, tenant.Id, assignedPlan!.Id, DateTime.UtcNow, ct);
                }

                try
                {
                    await context.SaveChangesAsync(ct);
                    await featureCache.BumpTenantVersionAsync(tenant.Id, ct);
                }
                catch (DbUpdateException)
                {
                    throw AppException.Conflict($"A tenant with slug '{resolvedSlug}' already exists.");
                }

                var newValues = new Dictionary<string, object?>
                {
                    ["name"] = tenant.Name,
                    ["slug"] = tenant.Slug,
                    ["category"] = tenant.Category.ToString(),
                    ["creationSource"] = tenant.CreationSource.ToString(),
                    ["contactEmail"] = tenant.ContactEmail,
                    ["contactPhone"] = tenant.ContactPhone,
                    ["status"] = tenant.Status.ToString()
                };
                if (hasSubscription)
                {
                    newValues["planName"] = assignedPlan!.Name;
                    newValues["billingCycle"] = assignedPrice!.BillingCycle.ToString();
                }

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Tenant.Created",
                    EntityType: "Tenant",
                    EntityId: tenant.Id.ToString(),
                    TargetUserId: ownerUser.Id,
                    NewValues: newValues,
                    EventKey: HistoryEventKeys.TenantCreated,
                    ActionKey: HistoryActionKeys.Create,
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

        // Send invitation or welcome email ONLY after successful database commit
        if (createdInvitation is not null && rawInvitationToken is not null && ownerUser is not null)
        {
            var expiryHours = (int)Math.Max(1, Math.Round((createdInvitation.ExpiresAt - createdInvitation.CreatedAt).TotalHours));
            var origin = (configuration["Dashboard:Origin"] ?? "https://localhost:3000").TrimEnd('/');
            var inviteUrl = $"{origin}/accept-invitation?token={Uri.EscapeDataString(rawInvitationToken)}";
            var language = localization is not null
                ? localization.ResolveEffectiveLanguage(userPreferredLanguage: ownerUser.PreferredLanguage, tenantDefaultLanguage: tenant.DefaultLanguage)
                : (ownerUser.PreferredLanguage ?? defaults.DefaultLanguage);
            var subject = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase)
                ? $"طابور - دعوة تفعيل حساب {tenant.Name}"
                : $"Taboor - Invitation for {tenant.Name}";

            try
            {
                if (emailManagementService is not null)
                {
                    await emailManagementService.SendTemplatedEmailAsync(
                        EmailTemplateKeys.UserInvitation,
                        ownerUser.Email!,
                        language,
                        new Dictionary<string, string?>
                        {
                            ["UserName"] = ownerUser.FullName,
                            ["InvitationUrl"] = inviteUrl,
                            ["ExpiryHours"] = expiryHours.ToString(CultureInfo.InvariantCulture)
                        },
                        deliveryPurpose: "TenantOwnerInvitation",
                        ct: ct);
                }
                else
                {
                    var html = emailTemplateService.GenerateUserInvitationEmail(ownerUser.FullName, inviteUrl, expiryHours, language);
                    await emailSender.SendEmailAsync(ownerUser.Email!, subject, html);
                }
                createdInvitation.MarkSent();
            }
            catch (Exception ex)
            {
                createdInvitation.MarkDeliveryFailed(ex.Message);
                logger.LogWarning(
                    ex,
                    "Tenant {TenantId} created successfully, but failed to send invitation email to {Email}.",
                    tenant.Id,
                    ownerUser.Email);
            }

            await context.SaveChangesAsync(ct);
        }
        else if (ownerUser?.Email is not null)
        {
            try
            {
                var language = localization is not null
                    ? localization.ResolveEffectiveLanguage(userPreferredLanguage: ownerUser.PreferredLanguage, tenantDefaultLanguage: tenant.DefaultLanguage)
                    : (ownerUser.PreferredLanguage ?? defaults.DefaultLanguage);
                var isArabic = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

                if (emailManagementService is not null)
                {
                    await emailManagementService.SendTemplatedEmailAsync(
                        EmailTemplateKeys.TenantOwnerWelcome,
                        ownerUser.Email,
                        language,
                        new Dictionary<string, string?>
                        {
                            ["TenantName"] = tenant.Name,
                            ["OwnerName"] = ownerUser.FullName,
                            ["SetupCode"] = isArabic ? "الحساب مفعل مسبقاً" : "Already activated",
                            ["SetupUrl"] = (configuration["Dashboard:Origin"] ?? "https://localhost:3000").TrimEnd('/')
                        },
                        deliveryPurpose: "TenantOwnerWelcome",
                        ct: ct);
                }
                else
                {
                    var subject = isArabic ? $"مرحباً بك في طابور - {tenant.Name}" : $"Welcome to Taboor - {tenant.Name}";
                    var plainText = isArabic
                        ? $"أهلاً بك يا {ownerUser.FullName}!\nتم تسجيل منشأة {tenant.Name} على طابور وربطها بحسابك الحالي. يمكنك تسجيل الدخول مباشرة."
                        : $"Welcome, {ownerUser.FullName}!\nYour business {tenant.Name} has been registered on Taboor and linked to your existing account. You can sign in immediately.";
                    var htmlBody = emailTemplateService.GenerateTenantOwnerWelcomeEmail(
                        tenant.Name,
                        ownerUser.FullName,
                        null,
                        language,
                        null);

                    await emailSender.SendEmailAsync(ownerUser.Email, subject, htmlBody, plainText);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Tenant {TenantId} created successfully, but failed to send welcome email to {Email}.",
                    tenant.Id,
                    ownerUser.Email);
            }
        }

        return tenant.Id;
    }
}
