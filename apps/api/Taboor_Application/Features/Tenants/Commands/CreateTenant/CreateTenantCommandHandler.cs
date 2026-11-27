using System.Security.Cryptography;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CreateTenant;

/// <summary>
/// Handler for CreateTenantCommand.
/// Onboards a new tenant, resolves or creates the owner account, assigns initial Trial/Active subscription,
/// and dispatches a welcome/password-setup email.
/// </summary>
public class CreateTenantCommandHandler(
    IApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IConfiguration configuration,
    ILogger<CreateTenantCommandHandler> logger)
    : IRequestHandler<CreateTenantCommand, Guid>
{
    public async Task<Guid> Handle(CreateTenantCommand request, CancellationToken ct)
    {
        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();
        var normalizedOwnerEmail = request.OwnerEmail.Trim().ToLowerInvariant();

        // 1. Guard unique Slug
        if (await context.Tenants.AnyAsync(t => t.Slug == normalizedSlug, ct))
        {
            throw AppException.Conflict($"A tenant with slug '{normalizedSlug}' already exists.");
        }

        // 2. Ensure Plan exists and is active
        var plan = await context.Plans.FirstOrDefaultAsync(p => p.Id == request.PlanId, ct);
        if (plan is null)
        {
            throw AppException.NotFound($"Plan with ID ({request.PlanId}) was not found.");
        }

        if (!plan.IsActive)
        {
            throw AppException.Conflict($"Plan '{plan.Name}' is currently inactive and cannot be assigned.");
        }

        // 3. Resolve or create Owner Identity User
        var user = await userManager.FindByEmailAsync(normalizedOwnerEmail);
        string? setupCode = null;

        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = normalizedOwnerEmail,
                Email = normalizedOwnerEmail,
                FullName = request.OwnerFullName.Trim(),
                PhoneNumber = request.OwnerPhone.Trim(),
                EmailConfirmed = true,
                PreferredLanguage = "ar",
                CreatedAt = DateTime.UtcNow
            };

            var createResult = await userManager.CreateAsync(user);
            if (!createResult.Succeeded)
            {
                var errors = createResult.Errors.Select(e => e.Description).ToArray();
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["OwnerEmail"] = errors
                });
            }

            // Generate 24-hour password setup OTP code so owner can set password via Forgot Password flow
            setupCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            var otp = OtpCode.Create(normalizedOwnerEmail, setupCode, OtpPurpose.PasswordReset, expiryMinutes: 1440);
            context.OtpCodes.Add(otp);
        }

        if (!await userManager.IsInRoleAsync(user, SD.Business))
        {
            var roleResult = await userManager.AddToRoleAsync(user, SD.Business);
            if (!roleResult.Succeeded)
            {
                var errors = roleResult.Errors.Select(e => e.Description).ToArray();
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["OwnerEmail"] = errors
                });
            }
        }

        // 4. Create Tenant, Owner Membership, and Initial Subscription atomically
        var tenant = Tenant.Create(
            request.Name,
            normalizedSlug,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl);

        var jobTitle = string.IsNullOrWhiteSpace(request.OwnerJobTitle)
            ? "المالك"
            : request.OwnerJobTitle;
        var ownerMember = TenantMember.CreateOwner(tenant.Id, user.Id, jobTitle);

        TenantSubscription subscription;
        if (request.IsTrial)
        {
            var trialDays = request.TrialDays ?? 14;
            subscription = TenantSubscription.CreateTrial(tenant.Id, plan.Id, trialDays);
        }
        else
        {
            var now = DateTime.UtcNow;
            var cycle = request.BillingCycle ?? plan.BillingCycle;
            var endDate = cycle == BillingCycle.Yearly ? now.AddYears(1) : now.AddMonths(1);
            subscription = TenantSubscription.CreateActive(tenant.Id, plan.Id, now, endDate);
        }

        context.Tenants.Add(tenant);
        context.TenantMembers.Add(ownerMember);
        context.TenantSubscriptions.Add(subscription);

        await context.SaveChangesAsync(ct);

        // 5. Send Welcome / Password-Setup Email (non-fatal on SMTP issues in dev)
        try
        {
            var language = user.PreferredLanguage ?? "ar";
            var isArabic = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
            var dashboardOrigin = configuration["Dashboard:Origin"]?.TrimEnd('/');
            var setupUrl = string.IsNullOrWhiteSpace(setupCode) || string.IsNullOrWhiteSpace(dashboardOrigin)
                ? null
                : $"{dashboardOrigin}/set-password?email={Uri.EscapeDataString(normalizedOwnerEmail)}";

            var subject = !string.IsNullOrWhiteSpace(setupCode)
                ? (isArabic ? "[طابور] كود تفعيل حسابك" : "[Taboor] Account verification code")
                : (isArabic ? $"مرحباً بك في طابور - {tenant.Name}" : $"Welcome to Taboor - {tenant.Name}");

            var plainText = !string.IsNullOrWhiteSpace(setupCode)
                ? (isArabic
                    ? $"أهلاً بك يا {user.FullName}!\n\nتم تسجيل منشأة {tenant.Name} على طابور.\nكود تفعيل حسابك هو: {setupCode}\nهذا الكود صالح لمدة 24 ساعة ويُستخدم مرة واحدة فقط.\n{(setupUrl is not null ? $"تعيين كلمة المرور: {setupUrl}\n" : string.Empty)}\nيرجى عدم مشاركة هذا الكود مع أي شخص."
                    : $"Welcome, {user.FullName}!\n\nYour business {tenant.Name} has been registered on Taboor.\nYour verification code is: {setupCode}\nThis code is valid for 24 hours and can only be used once.\n{(setupUrl is not null ? $"Set your password: {setupUrl}\n" : string.Empty)}\nPlease don't share this code with anyone.")
                : (isArabic
                    ? $"أهلاً بك يا {user.FullName}!\nتم تسجيل منشأة {tenant.Name} على طابور وربطها بحسابك الحالي. يمكنك تسجيل الدخول مباشرة."
                    : $"Welcome, {user.FullName}!\nYour business {tenant.Name} has been registered on Taboor and linked to your existing account. You can sign in immediately.");

            var htmlBody = emailTemplateService.GenerateTenantOwnerWelcomeEmail(
                tenant.Name,
                user.FullName,
                setupCode,
                language,
                setupUrl);

            await emailSender.SendEmailAsync(normalizedOwnerEmail, subject, htmlBody, plainText);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Tenant {TenantId} created successfully, but failed to send onboarding email to {Email}.",
                tenant.Id,
                normalizedOwnerEmail);
        }

        return tenant.Id;
    }
}
