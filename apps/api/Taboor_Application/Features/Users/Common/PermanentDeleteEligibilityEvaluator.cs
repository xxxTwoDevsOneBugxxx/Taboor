using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Common;

public static class PermanentDeleteEligibilityEvaluator
{
    public static bool IsArabicCulture() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ar", StringComparison.OrdinalIgnoreCase);

    public static string Localize(string en, string ar) => IsArabicCulture() ? ar : en;

    public static async Task<PermanentDeleteEligibilityDto> EvaluateAsync(
        IApplicationDbContext context,
        ApplicationUser user,
        string? actorUserId,
        CancellationToken ct)
    {
        var blockers = new List<BlockingDependencyDto>();

        if (string.Equals(actorUserId, user.Id, StringComparison.Ordinal))
        {
            blockers.Add(new BlockingDependencyDto(
                Code: "SelfDeletion",
                MessageEn: "You cannot permanently delete your own account.",
                MessageAr: "لا يمكنك حذف حسابك الشخصي نهائيًا."));
        }

        if (!user.IsDeleted)
        {
            blockers.Add(new BlockingDependencyDto(
                Code: "NotSoftDeleted",
                MessageEn: "Only soft-deleted accounts can be permanently deleted.",
                MessageAr: "يمكن حذف الحسابات المحذوفة مؤقتًا فقط بشكل نهائي."));
        }

        // Protect the last Platform Admin / PermanentDelete holder
        var userRoleIds = await context.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == user.Id)
            .Select(ur => ur.RoleId)
            .ToListAsync(ct);

        if (userRoleIds.Count > 0)
        {
            var roleIdsWithPerm = await context.RoleClaims
                .AsNoTracking()
                .Where(rc => rc.ClaimType == Permissions.ClaimType && rc.ClaimValue == Permissions.Users.PermanentDelete)
                .Select(rc => rc.RoleId)
                .ToListAsync(ct);

            var criticalRoleIds = await context.Roles
                .AsNoTracking()
                .Where(r => r.IsActive &&
                    (r.Name == "PlatformAdmin" || roleIdsWithPerm.Contains(r.Id)))
                .Select(r => r.Id)
                .ToListAsync(ct);

            if (userRoleIds.Any(id => criticalRoleIds.Contains(id)))
            {
                var now = DateTime.UtcNow;
                var hasAnotherActiveAdmin = await context.UserRoles
                    .AsNoTracking()
                    .Where(ur => ur.UserId != user.Id && criticalRoleIds.Contains(ur.RoleId))
                    .Join(
                        context.ApplicationUsers.AsNoTracking(),
                        ur => ur.UserId,
                        u => u.Id,
                        (ur, u) => u)
                    .AnyAsync(u =>
                        !u.IsDeleted &&
                        u.IsActivated &&
                        (!u.IsBlocked || (u.BlockedUntil != null && u.BlockedUntil <= now)),
                        ct);

                if (!hasAnotherActiveAdmin)
                {
                    blockers.Add(new BlockingDependencyDto(
                        Code: "LastPlatformAdmin",
                        MessageEn: "Cannot permanently delete the last active Platform Administrator.",
                        MessageAr: "لا يمكن حذف آخر مسؤول منصة نشط نهائيًا."));
                }
            }
        }

        // Evaluate Tenant Memberships: protect Last Tenant Owner, allow safe removal of other memberships
        var memberships = await context.TenantMembers
            .AsNoTracking()
            .Include(tm => tm.Tenant)
            .Where(tm => tm.UserId == user.Id)
            .ToListAsync(ct);

        var removableMemberships = new List<RemovableMembershipDisclosureDto>();

        foreach (var membership in memberships)
        {
            if (membership.Role == TenantRole.Owner && membership.IsActive)
            {
                var hasOtherActiveOwner = await context.TenantMembers
                    .AsNoTracking()
                    .Where(tm =>
                        tm.TenantId == membership.TenantId &&
                        tm.UserId != user.Id &&
                        tm.Role == TenantRole.Owner &&
                        tm.IsActive)
                    .Join(
                        context.ApplicationUsers.AsNoTracking(),
                        tm => tm.UserId,
                        u => u.Id,
                        (tm, u) => u)
                    .AnyAsync(u => !u.IsDeleted, ct);

                if (!hasOtherActiveOwner)
                {
                    blockers.Add(new BlockingDependencyDto(
                        Code: "LastTenantOwner",
                        MessageEn: $"User is the last active owner of \"{membership.Tenant.Name}\". Assign another owner before deleting.",
                        MessageAr: $"المستخدم هو المالك النشط الوحيد للنشاط التجاري \"{membership.Tenant.Name}\". يرجى تعيين مالك آخر قبل الحذف.",
                        ResourceName: membership.Tenant.Name));
                    continue;
                }
            }

            removableMemberships.Add(new RemovableMembershipDisclosureDto(
                membership.Id,
                membership.TenantId,
                membership.Tenant.Name,
                membership.Role,
                membership.IsActive));
        }

        var sessionsCount = await context.RefreshTokens
            .AsNoTracking()
            .CountAsync(rt => rt.UserId == user.Id, ct);

        var invitationsCount = await context.UserInvitations
            .AsNoTracking()
            .CountAsync(inv => inv.UserId == user.Id, ct);

        var pendingEmailChangesCount = await context.PendingEmailChanges
            .AsNoTracking()
            .CountAsync(pec => pec.UserId == user.Id, ct);

        return new PermanentDeleteEligibilityDto(
            CanPermanentlyDelete: blockers.Count == 0,
            BlockingReasons: blockers,
            RemovableMemberships: removableMemberships,
            RolesCount: userRoleIds.Count,
            SessionsCount: sessionsCount,
            InvitationsCount: invitationsCount,
            PendingEmailChangesCount: pendingEmailChangesCount);
    }
}
