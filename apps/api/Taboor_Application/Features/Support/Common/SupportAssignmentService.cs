using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Common;

public static class SupportAssignmentService
{
    public static async Task<string> GenerateUniqueTicketNumberAsync(
        IApplicationDbContext context,
        DateTime utcNow,
        CancellationToken ct)
    {
        var year = utcNow.Year;
        var prefix = $"TBR-{year}-";
        var latest = await context.SupportTickets
            .AsNoTracking()
            .Where(t => t.TicketNumber.StartsWith(prefix))
            .OrderByDescending(t => t.TicketNumber)
            .Select(t => t.TicketNumber)
            .FirstOrDefaultAsync(ct);

        var nextSeq = 1;
        if (!string.IsNullOrWhiteSpace(latest) && latest.Length > prefix.Length &&
            int.TryParse(latest[prefix.Length..], out var parsed))
        {
            nextSeq = parsed + 1;
        }

        return $"{prefix}{nextSeq:D6}";
    }

    public static async Task<(string? AgentUserId, Guid? TeamId)> TrySelectAutoAssignmentAsync(
        IApplicationDbContext context,
        IPlatformPermissionService permissionService,
        Guid categoryId,
        Guid? preferredTeamId,
        SupportSettings settings,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (!settings.AutoAssignmentEnabled)
        {
            return (null, preferredTeamId);
        }

        // Determine candidate teams supporting this category
        var categoryTeamIds = await context.SupportTeamCategories
            .AsNoTracking()
            .Where(tc => tc.CategoryId == categoryId)
            .Select(tc => tc.TeamId)
            .ToListAsync(ct);

        var activeTeams = await context.SupportTeams
            .AsNoTracking()
            .Where(t => t.IsActive)
            .ToListAsync(ct);

        var targetTeamId = preferredTeamId;
        if (!targetTeamId.HasValue && categoryTeamIds.Count > 0)
        {
            targetTeamId = activeTeams.FirstOrDefault(t => categoryTeamIds.Contains(t.Id))?.Id;
        }

        var candidateProfiles = await context.SupportAgentProfiles
            .AsNoTracking()
            .Include(p => p.Specializations)
            .Where(p => p.IsEligible && p.PresenceStatus == SupportPresenceStatus.Available)
            .ToListAsync(ct);

        if (candidateProfiles.Count == 0)
        {
            return (null, targetTeamId);
        }

        var teamMembers = targetTeamId.HasValue
            ? (await context.SupportTeamMembers.AsNoTracking()
                .Where(m => m.TeamId == targetTeamId.Value)
                .Select(m => m.AgentUserId)
                .ToListAsync(ct))
                .ToHashSet(StringComparer.Ordinal)
            : null;

        var activeUserIds = (await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => !u.IsDeleted && !u.IsBlocked)
            .Select(u => u.Id)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var activeTicketCounts = await context.SupportTickets
            .AsNoTracking()
            .Where(t => t.AssignedAgentId != null &&
                        t.Status != TicketStatus.Resolved &&
                        t.Status != TicketStatus.Closed)
            .GroupBy(t => t.AssignedAgentId!)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AgentId, x => x.Count, ct);

        var eligibleCandidates = new List<(string UserId, int Load)>();
        foreach (var profile in candidateProfiles)
        {
            if (!activeUserIds.Contains(profile.UserId)) continue;
            if (teamMembers != null && !teamMembers.Contains(profile.UserId)) continue;
            if (profile.Specializations.Count > 0 && profile.Specializations.All(s => s.CategoryId != categoryId)) continue;

            var effectiveHours = !string.IsNullOrWhiteSpace(profile.WorkingHoursJson)
                ? profile.WorkingHoursJson!
                : settings.WorkingHoursJson;

            if (!SupportSlaCalculator.IsWithinWorkingHours(utcNow, settings.TimezoneId, effectiveHours, settings.HolidaysJson))
            {
                continue;
            }

            var load = activeTicketCounts.GetValueOrDefault(profile.UserId, 0);
            if (load >= profile.MaxActiveTickets) continue;

            var isAdmin = await permissionService.IsPlatformAdminAsync(profile.UserId, ct);
            if (!isAdmin)
            {
                var perms = await permissionService.GetEffectivePermissionsAsync(profile.UserId, ct);
                if (!perms.Contains(Permissions.Support.ReplyPublic) && !perms.Contains(Permissions.Support.ViewAssigned))
                {
                    continue;
                }
            }

            eligibleCandidates.Add((profile.UserId, load));
        }

        if (eligibleCandidates.Count == 0)
        {
            return (null, targetTeamId);
        }

        var selected = eligibleCandidates
            .OrderBy(c => c.Load)
            .ThenBy(c => c.UserId, StringComparer.Ordinal)
            .First();

        return (selected.UserId, targetTeamId);
    }
}
