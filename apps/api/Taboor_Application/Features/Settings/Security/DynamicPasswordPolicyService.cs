using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Settings.Security;

public interface IDynamicPasswordPolicyService
{
    Task RecordPasswordHistoryAsync(
        string userId,
        string? newPasswordHash,
        int historyCount,
        CancellationToken ct = default);
}

/// <summary>
/// Runtime-aware ASP.NET Core Identity password validator that enforces
/// SecurityPlatformSettings (min/max length, complexity, common passwords, and password history)
/// on newly created or changed passwords without invalidating existing hashes.
/// </summary>
public sealed class DynamicPasswordValidator(
    IPlatformSettingsService settingsService,
    IApplicationDbContext context,
    IStringLocalizer<SettingsResources> localizer)
    : IPasswordValidator<ApplicationUser>, IDynamicPasswordPolicyService
{
    public async Task<IdentityResult> ValidateAsync(
        UserManager<ApplicationUser> manager,
        ApplicationUser user,
        string? password)
    {
        SecurityPlatformSettings policy;
        try
        {
            policy = await settingsService.GetSecuritySettingsAsync();
        }
        catch (AppException ex) when (ex.ErrorType == ErrorType.NotFound)
        {
            policy = SecurityPlatformSettings.FromMap(new Dictionary<string, string?>());
        }
        var errors = new List<IdentityError>();

        if (string.IsNullOrEmpty(password))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordRequired",
                Description = localizer["Security.Password.Required"]
            });
            return IdentityResult.Failed([.. errors]);
        }

        if (password.Length < policy.PasswordMinLength)
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordTooShort",
                Description = localizer["Security.Password.TooShort", policy.PasswordMinLength]
            });
        }

        if (password.Length > policy.PasswordMaxLength)
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordTooLong",
                Description = localizer["Security.Password.TooLong", policy.PasswordMaxLength]
            });
        }

        if (policy.PasswordRequireUppercase && !password.Any(char.IsUpper))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordRequiresUpper",
                Description = localizer["Security.Password.RequiresUpper"]
            });
        }

        if (policy.PasswordRequireLowercase && !password.Any(char.IsLower))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordRequiresLower",
                Description = localizer["Security.Password.RequiresLower"]
            });
        }

        if (policy.PasswordRequireDigit && !password.Any(char.IsDigit))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordRequiresDigit",
                Description = localizer["Security.Password.RequiresDigit"]
            });
        }

        if (policy.PasswordRequireNonAlphanumeric && password.All(char.IsLetterOrDigit))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordRequiresNonAlphanumeric",
                Description = localizer["Security.Password.RequiresNonAlphanumeric"]
            });
        }

        if (policy.PasswordRejectCommonPasswords && CommonPasswordsCatalog.IsCommonPassword(password))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordTooCommon",
                Description = localizer["Security.Password.TooCommon"]
            });
        }

        if (policy.PasswordHistoryCount > 0 && !string.IsNullOrWhiteSpace(user.Id))
        {
            var recentHashes = await context.UserPasswordHistories
                .AsNoTracking()
                .Where(h => h.UserId == user.Id)
                .OrderByDescending(h => h.CreatedAtUtc)
                .Take(policy.PasswordHistoryCount)
                .Select(h => h.PasswordHash)
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(user.PasswordHash) && recentHashes.Count < policy.PasswordHistoryCount)
            {
                if (!recentHashes.Contains(user.PasswordHash, StringComparer.Ordinal))
                {
                    recentHashes.Insert(0, user.PasswordHash);
                }
            }

            foreach (var oldHash in recentHashes.Take(policy.PasswordHistoryCount))
            {
                var verify = manager.PasswordHasher.VerifyHashedPassword(user, oldHash, password);
                if (verify == PasswordVerificationResult.Success ||
                    verify == PasswordVerificationResult.SuccessRehashNeeded)
                {
                    errors.Add(new IdentityError
                    {
                        Code = "PasswordReused",
                        Description = localizer["Security.Password.Reused", policy.PasswordHistoryCount]
                    });
                    break;
                }
            }
        }

        return errors.Count == 0
            ? IdentityResult.Success
            : IdentityResult.Failed([.. errors]);
    }

    public async Task RecordPasswordHistoryAsync(
        string userId,
        string? newPasswordHash,
        int historyCount,
        CancellationToken ct = default)
    {
        if (historyCount <= 0 || string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(newPasswordHash))
        {
            return;
        }

        context.UserPasswordHistories.Add(UserPasswordHistory.Create(userId, newPasswordHash));
        await context.SaveChangesAsync(ct);

        var keepIds = await context.UserPasswordHistories
            .AsNoTracking()
            .Where(h => h.UserId == userId)
            .OrderByDescending(h => h.CreatedAtUtc)
            .Take(Math.Min(historyCount, 20))
            .Select(h => h.Id)
            .ToListAsync(ct);

        var stale = await context.UserPasswordHistories
            .Where(h => h.UserId == userId && !keepIds.Contains(h.Id))
            .ToListAsync(ct);

        if (stale.Count > 0)
        {
            context.UserPasswordHistories.RemoveRange(stale);
            await context.SaveChangesAsync(ct);
        }
    }
}
