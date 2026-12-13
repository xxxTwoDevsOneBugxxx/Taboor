using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Commands;

// ── Categories ───────────────────────────────────────────────────────────────

public sealed record SaveSupportCategoryCommand(
    Guid? Id,
    string Code,
    string NameEn,
    string NameAr,
    string? DescriptionEn,
    string? DescriptionAr,
    int DisplayOrder,
    bool AllowMobileApp,
    bool AllowBusinessDashboard,
    bool AllowPlatformAdmin,
    bool IsActive
) : IRequest<SupportCategoryDto>;

public sealed class SaveSupportCategoryCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<SaveSupportCategoryCommand, SupportCategoryDto>
{
    public async Task<SupportCategoryDto> Handle(SaveSupportCategoryCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageCategories);

        var code = request.Code.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(request.NameEn) || string.IsNullOrWhiteSpace(request.NameAr))
        {
            throw AppException.Validation("Category code, English name, and Arabic name are required.");
        }

        SupportCategory category;
        if (request.Id.HasValue)
        {
            category = await context.SupportCategories.FirstOrDefaultAsync(c => c.Id == request.Id.Value, ct)
                ?? throw AppException.NotFound("Support category not found.");
            category.Update(request.NameEn, request.NameAr, request.DescriptionEn, request.DescriptionAr,
                request.DisplayOrder, request.AllowMobileApp, request.AllowBusinessDashboard, request.AllowPlatformAdmin);
            if (request.IsActive) category.Activate(); else category.Deactivate();
        }
        else
        {
            if (await context.SupportCategories.AsNoTracking().AnyAsync(c => c.Code == code, ct))
            {
                throw AppException.Conflict("A support category with this code already exists.");
            }
            category = SupportCategory.Create(code, request.NameEn, request.NameAr, request.DescriptionEn, request.DescriptionAr,
                request.DisplayOrder, request.AllowMobileApp, request.AllowBusinessDashboard, request.AllowPlatformAdmin, request.IsActive);
            context.SupportCategories.Add(category);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: request.Id.HasValue ? "Support.CategoryUpdated" : "Support.CategoryCreated",
            EntityType: "SupportCategory",
            EntityId: category.Id.ToString(),
            EventKey: HistoryEventKeys.SupportConfigUpdated,
            ActionKey: request.Id.HasValue ? HistoryActionKeys.Update : HistoryActionKeys.Create,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: category.NameEn), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);

        return new SupportCategoryDto(
            category.Id, category.Code, category.NameEn, category.NameAr, category.DescriptionEn, category.DescriptionAr,
            category.DisplayOrder, category.IsActive, category.AllowMobileApp, category.AllowBusinessDashboard, category.AllowPlatformAdmin);
    }
}

public sealed record DeleteSupportCategoryCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteSupportCategoryCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<DeleteSupportCategoryCommand, Unit>
{
    public async Task<Unit> Handle(DeleteSupportCategoryCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageCategories);

        var category = await context.SupportCategories.FirstOrDefaultAsync(c => c.Id == request.Id, ct)
            ?? throw AppException.NotFound("Support category not found.");

        if (await context.SupportTickets.AsNoTracking().AnyAsync(t => t.CategoryId == category.Id, ct))
        {
            throw AppException.Conflict("Cannot delete a category that has historical tickets. Deactivate it instead.");
        }

        context.SupportCategories.Remove(category);
        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ── Teams ────────────────────────────────────────────────────────────────────

public sealed record SaveSupportTeamCommand(
    Guid? Id,
    string Code,
    string NameEn,
    string NameAr,
    string? DescriptionEn,
    string? DescriptionAr,
    bool IsActive,
    string? WorkingHoursJson,
    Guid? EscalationTargetTeamId,
    IReadOnlyList<string> MemberUserIds,
    IReadOnlyList<Guid> CategoryIds
) : IRequest<Guid>;

public sealed class SaveSupportTeamCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<SaveSupportTeamCommand, Guid>
{
    public async Task<Guid> Handle(SaveSupportTeamCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageTeams);

        var code = request.Code.Trim().ToLowerInvariant();
        SupportTeam team;
        if (request.Id.HasValue)
        {
            team = await context.SupportTeams.FirstOrDefaultAsync(t => t.Id == request.Id.Value, ct)
                ?? throw AppException.NotFound("Support team not found.");
            team.Update(request.NameEn, request.NameAr, request.DescriptionEn, request.DescriptionAr,
                request.WorkingHoursJson, request.EscalationTargetTeamId);
            if (request.IsActive) team.Activate(); else team.Deactivate();

            var oldMembers = await context.SupportTeamMembers.Where(m => m.TeamId == team.Id).ToListAsync(ct);
            context.SupportTeamMembers.RemoveRange(oldMembers);
            var oldCats = await context.SupportTeamCategories.Where(c => c.TeamId == team.Id).ToListAsync(ct);
            context.SupportTeamCategories.RemoveRange(oldCats);
        }
        else
        {
            if (await context.SupportTeams.AsNoTracking().AnyAsync(t => t.Code == code, ct))
            {
                throw AppException.Conflict("A support team with this code already exists.");
            }
            team = SupportTeam.Create(code, request.NameEn, request.NameAr, request.DescriptionEn, request.DescriptionAr,
                request.WorkingHoursJson, request.EscalationTargetTeamId, request.IsActive);
            context.SupportTeams.Add(team);
        }

        foreach (var uid in request.MemberUserIds.Distinct())
        {
            context.SupportTeamMembers.Add(SupportTeamMember.Create(team.Id, uid));
        }
        foreach (var cid in request.CategoryIds.Distinct())
        {
            context.SupportTeamCategories.Add(SupportTeamCategory.Create(team.Id, cid));
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: request.Id.HasValue ? "Support.TeamUpdated" : "Support.TeamCreated",
            EntityType: "SupportTeam",
            EntityId: team.Id.ToString(),
            EventKey: HistoryEventKeys.SupportConfigUpdated,
            ActionKey: request.Id.HasValue ? HistoryActionKeys.Update : HistoryActionKeys.Create,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: team.NameEn), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        return team.Id;
    }
}

// ── Agents & Presence ────────────────────────────────────────────────────────

public sealed record UpdateSupportAgentCommand(
    string UserId,
    bool IsEligible,
    int MaxActiveTickets,
    string? WorkingHoursJson,
    IReadOnlyList<Guid> TeamIds,
    IReadOnlyList<Guid> CategoryIds
) : IRequest<Unit>;

public sealed class UpdateSupportAgentCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<UpdateSupportAgentCommand, Unit>
{
    public async Task<Unit> Handle(UpdateSupportAgentCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageAgents);

        var userExists = await context.ApplicationUsers.AsNoTracking()
            .AnyAsync(u => u.Id == request.UserId && !u.IsDeleted, ct);
        if (!userExists) throw AppException.NotFound("User not found.");

        var profile = await context.SupportAgentProfiles.FirstOrDefaultAsync(p => p.UserId == request.UserId, ct);
        if (profile == null)
        {
            profile = SupportAgentProfile.Create(request.UserId, request.IsEligible, request.MaxActiveTickets, request.WorkingHoursJson);
            context.SupportAgentProfiles.Add(profile);
        }
        else
        {
            profile.UpdateConfiguration(request.IsEligible, request.MaxActiveTickets, request.WorkingHoursJson);
        }

        var oldCats = await context.SupportAgentCategories.Where(c => c.AgentUserId == request.UserId).ToListAsync(ct);
        context.SupportAgentCategories.RemoveRange(oldCats);
        foreach (var cid in request.CategoryIds.Distinct())
        {
            context.SupportAgentCategories.Add(SupportAgentCategory.Create(request.UserId, cid));
        }

        var oldTeams = await context.SupportTeamMembers.Where(m => m.AgentUserId == request.UserId).ToListAsync(ct);
        context.SupportTeamMembers.RemoveRange(oldTeams);
        foreach (var tid in request.TeamIds.Distinct())
        {
            context.SupportTeamMembers.Add(SupportTeamMember.Create(tid, request.UserId));
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.AgentUpdated",
            EntityType: "SupportAgent",
            EntityId: request.UserId,
            TargetUserId: request.UserId,
            EventKey: HistoryEventKeys.SupportConfigUpdated,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: request.UserId), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record SetSupportPresenceCommand(SupportPresenceStatus Status) : IRequest<SupportPresenceStatus>;

public sealed class SetSupportPresenceCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<SetSupportPresenceCommand, SupportPresenceStatus>
{
    public async Task<SupportPresenceStatus> Handle(SetSupportPresenceCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
        {
            throw AppException.Forbidden("Only support staff can set support presence.");
        }

        var userId = currentUserService.UserId!;
        var utcNow = DateTime.UtcNow;
        var profile = await context.SupportAgentProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile == null)
        {
            profile = SupportAgentProfile.Create(userId);
            context.SupportAgentProfiles.Add(profile);
        }

        profile.SetPresenceManual(request.Status, utcNow);
        await context.SaveChangesAsync(ct);
        await realtimePublisher.PublishPresenceChangedAsync(userId, profile.PresenceStatus, ct);
        return profile.PresenceStatus;
    }
}

public sealed record SaveSupportPreferenceCommand(SupportPreferredView PreferredView, bool DetailsPanelCollapsed) : IRequest<SupportAgentPreferenceDto>;

public sealed class SaveSupportPreferenceCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<SaveSupportPreferenceCommand, SupportAgentPreferenceDto>
{
    public async Task<SupportAgentPreferenceDto> Handle(SaveSupportPreferenceCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
        {
            throw AppException.Forbidden("You do not have permission to update platform support preferences.");
        }

        var userId = currentUserService.UserId!;
        var pref = await context.SupportAgentPreferences.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (pref == null)
        {
            pref = SupportAgentPreference.Create(userId, request.PreferredView, request.DetailsPanelCollapsed);
            context.SupportAgentPreferences.Add(pref);
        }
        else
        {
            pref.Update(request.PreferredView, request.DetailsPanelCollapsed);
        }
        await context.SaveChangesAsync(ct);
        return new SupportAgentPreferenceDto(pref.PreferredView, pref.DetailsPanelCollapsed);
    }
}

// ── Canned Responses & Saved Views ───────────────────────────────────────────

public sealed record SaveCannedResponseCommand(
    Guid? Id,
    bool IsShared,
    Guid? CategoryId,
    string TitleEn,
    string TitleAr,
    string BodyEn,
    string BodyAr,
    bool IsActive
) : IRequest<SupportCannedResponseDto>;

public sealed class SaveCannedResponseCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<SaveCannedResponseCommand, SupportCannedResponseDto>
{
    public async Task<SupportCannedResponseDto> Handle(SaveCannedResponseCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
        {
            throw AppException.Forbidden("Support access required.");
        }

        if (request.IsShared)
        {
            SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageCannedResponses);
        }

        var userId = currentUserService.UserId!;
        SupportCannedResponse item;
        if (request.Id.HasValue)
        {
            item = await context.SupportCannedResponses.FirstOrDefaultAsync(c => c.Id == request.Id.Value, ct)
                ?? throw AppException.NotFound("Canned response not found.");
            if (item.OwnerUserId != null && item.OwnerUserId != userId && !isAdmin)
            {
                throw AppException.Forbidden("Cannot edit another agent's personal canned response.");
            }
            if (item.OwnerUserId == null)
            {
                SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageCannedResponses);
            }
            item.Update(request.CategoryId, request.TitleEn, request.TitleAr, request.BodyEn, request.BodyAr, request.IsActive);
        }
        else
        {
            item = SupportCannedResponse.Create(
                request.IsShared ? null : userId,
                request.CategoryId,
                request.TitleEn,
                request.TitleAr,
                request.BodyEn,
                request.BodyAr,
                request.IsActive);
            context.SupportCannedResponses.Add(item);
        }

        await context.SaveChangesAsync(ct);
        return new SupportCannedResponseDto(
            item.Id, item.OwnerUserId, item.OwnerUserId == null, item.CategoryId,
            item.TitleEn, item.TitleAr, item.BodyEn, item.BodyAr, item.IsActive);
    }
}

public sealed record DeleteCannedResponseCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteCannedResponseCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<DeleteCannedResponseCommand, Unit>
{
    public async Task<Unit> Handle(DeleteCannedResponseCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var item = await context.SupportCannedResponses.FirstOrDefaultAsync(c => c.Id == request.Id, ct)
            ?? throw AppException.NotFound("Canned response not found.");

        if (item.OwnerUserId == null)
        {
            SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageCannedResponses);
        }
        else if (item.OwnerUserId != currentUserService.UserId && !isAdmin)
        {
            throw AppException.Forbidden("Cannot delete another agent's personal canned response.");
        }

        context.SupportCannedResponses.Remove(item);
        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record SaveSupportViewCommand(Guid? Id, string Name, string FiltersJson, SupportPreferredView PreferredView, bool IsDefault) : IRequest<SupportSavedViewDto>;

public sealed class SaveSupportViewCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<SaveSupportViewCommand, SupportSavedViewDto>
{
    public async Task<SupportSavedViewDto> Handle(SaveSupportViewCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        SupportSavedView view;
        if (request.Id.HasValue)
        {
            view = await context.SupportSavedViews.FirstOrDefaultAsync(v => v.Id == request.Id.Value && v.OwnerUserId == userId, ct)
                ?? throw AppException.NotFound("Saved view not found.");
            view.Update(request.Name, request.FiltersJson, request.PreferredView, request.IsDefault);
        }
        else
        {
            view = SupportSavedView.Create(userId, request.Name, request.FiltersJson, request.PreferredView, request.IsDefault);
            context.SupportSavedViews.Add(view);
        }

        await context.SaveChangesAsync(ct);
        return new SupportSavedViewDto(view.Id, view.Name, view.FiltersJson, view.PreferredView, view.IsDefault);
    }
}

public sealed record DeleteSupportViewCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteSupportViewCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<DeleteSupportViewCommand, Unit>
{
    public async Task<Unit> Handle(DeleteSupportViewCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var view = await context.SupportSavedViews.FirstOrDefaultAsync(v => v.Id == request.Id && v.OwnerUserId == userId, ct);
        if (view != null)
        {
            context.SupportSavedViews.Remove(view);
            await context.SaveChangesAsync(ct);
        }
        return Unit.Value;
    }
}

// ── Support Settings ─────────────────────────────────────────────────────────

public sealed record UpdateSupportSettingsCommand(
    int AutoCloseResolvedHours,
    int ArchiveAfterClosedDays,
    int AttachmentRetentionDays,
    bool AutoAssignmentEnabled,
    string TimezoneId,
    string WorkingHoursJson,
    string HolidaysJson,
    string SlaTargetsJson,
    int SlaWarningThresholdPercent,
    bool AutoEscalationEnabled,
    int MaxImageMb,
    int MaxDocumentMb,
    int MaxVideoMb,
    int MaxAudioMb,
    int MaxAttachmentsPerMessage,
    int MaxNewTicketsPerDay,
    int MaxSimultaneousActiveTickets,
    int MaxMessagesPerMinute,
    int MaxMessageLength,
    int MaxSubjectLength,
    bool CsatEnabled,
    int CsatWindowDays,
    int MaxTempAccessHours,
    bool InAppNotificationsEnabled,
    bool EmailNotificationsEnabled,
    bool SuppressEmailWhenViewing,
    string? ExpectedConcurrencyStamp = null
) : IRequest<SupportSettingsDto>;

public sealed class UpdateSupportSettingsCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<UpdateSupportSettingsCommand, SupportSettingsDto>
{
    public async Task<SupportSettingsDto> Handle(UpdateSupportSettingsCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageSettings);

        var actorId = currentUserService.UserId!;
        var settings = await context.SupportSettings.FirstOrDefaultAsync(ct);
        if (settings == null)
        {
            settings = SupportSettings.CreateDefault();
            context.SupportSettings.Add(settings);
        }
        else if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
                 !string.Equals(settings.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Support settings were modified by another administrator. Please reload and try again.");
        }

        settings.UpdateGeneral(request.AutoCloseResolvedHours, request.ArchiveAfterClosedDays, request.AttachmentRetentionDays, actorId);
        settings.UpdateAssignment(request.AutoAssignmentEnabled, actorId);
        settings.UpdateSlaAndSchedule(request.TimezoneId, request.WorkingHoursJson, request.HolidaysJson, request.SlaTargetsJson, request.SlaWarningThresholdPercent, request.AutoEscalationEnabled, actorId);
        settings.UpdateAttachments(request.MaxImageMb, request.MaxDocumentMb, request.MaxVideoMb, request.MaxAudioMb, request.MaxAttachmentsPerMessage, actorId);
        settings.UpdateAbusePrevention(request.MaxNewTicketsPerDay, request.MaxSimultaneousActiveTickets, request.MaxMessagesPerMinute, request.MaxMessageLength, request.MaxSubjectLength, actorId);
        settings.UpdateNotificationsAndFeedback(request.InAppNotificationsEnabled, request.EmailNotificationsEnabled, request.SuppressEmailWhenViewing, request.CsatEnabled, request.CsatWindowDays, request.MaxTempAccessHours, actorId);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.SettingsUpdated",
            EntityType: "SupportSettings",
            EntityId: settings.Id.ToString(),
            EventKey: HistoryEventKeys.SupportConfigUpdated,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: "Support Settings"), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);

        return new SupportSettingsDto(
            settings.AutoCloseResolvedHours, settings.ArchiveAfterClosedDays, settings.AttachmentRetentionDays,
            settings.AutoAssignmentEnabled, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson,
            settings.SlaTargetsJson, settings.SlaWarningThresholdPercent, settings.AutoEscalationEnabled,
            settings.MaxImageMb, settings.MaxDocumentMb, settings.MaxVideoMb, settings.MaxAudioMb,
            settings.MaxAttachmentsPerMessage, settings.MaxNewTicketsPerDay, settings.MaxSimultaneousActiveTickets,
            settings.MaxMessagesPerMinute, settings.MaxMessageLength, settings.MaxSubjectLength,
            settings.CsatEnabled, settings.CsatWindowDays, settings.MaxTempAccessHours,
            settings.InAppNotificationsEnabled, settings.EmailNotificationsEnabled, settings.SuppressEmailWhenViewing,
            settings.ConcurrencyStamp);
    }
}

// ── Temporary Support Access ─────────────────────────────────────────────────

public sealed record RequestTempAccessCommand(Guid TicketId, Guid TenantId, string RequestedScopes, string Reason, int DurationMinutes) : IRequest<SupportTempAccessDto>;

public sealed class RequestTempAccessCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    INotificationService notificationService) : IRequestHandler<RequestTempAccessCommand, SupportTempAccessDto>
{
    public async Task<SupportTempAccessDto> Handle(RequestTempAccessCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, agentName) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.RequestTempAccess);

        var agentId = currentUserService.UserId!;
        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (ticket.Status == TicketStatus.Closed)
        {
            throw AppException.Validation("Temporary access cannot be requested on a closed ticket.");
        }

        var tenant = await context.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TenantId && !t.IsDeleted, ct)
            ?? throw AppException.NotFound("Tenant not found.");

        if (request.DurationMinutes is not (30 or 60 or 120 or 1440))
        {
            throw AppException.Validation("Duration must be 30 minutes, 1 hour (60), 2 hours (120), or 24 hours (1440).");
        }

        var accessReq = SupportTemporaryAccessRequest.Create(
            ticket.Id, agentId, tenant.Id, request.RequestedScopes, request.Reason, request.DurationMinutes);
        context.SupportTemporaryAccessRequests.Add(accessReq);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TempAccessRequested",
            EntityType: "SupportTemporaryAccess",
            EntityId: accessReq.Id.ToString(),
            EventKey: HistoryEventKeys.SupportTempAccessRequested,
            ActionKey: HistoryActionKeys.Security,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            TenantId: tenant.Id,
            ResourceNameSnapshot: ticket.TicketNumber,
            Reason: request.Reason,
            NewValues: new Dictionary<string, object?> { ["scopes"] = request.RequestedScopes, ["durationMinutes"] = request.DurationMinutes }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);

        // Notify tenant owners
        var ownerIds = await context.TenantMembers.AsNoTracking()
            .Where(m => m.TenantId == tenant.Id && m.IsActive && m.Role == TenantRole.Owner && m.UserId != agentId)
            .Select(m => m.UserId)
            .ToListAsync(ct);

        foreach (var ownerId in ownerIds)
        {
            await notificationService.NotifyAsync(new NotificationDispatchRequest(
                RecipientUserId: ownerId,
                EventType: "support.temp_access_requested",
                TitleEn: $"Temporary support access requested for {tenant.Name}",
                TitleAr: $"طلب وصول دعم مؤقت لشركة {tenant.Name}",
                BodyEn: $"{agentName} requested {request.DurationMinutes}m read-only access ({request.RequestedScopes}).",
                BodyAr: $"طلب {agentName} صلاحية قراءة مؤقتة لمدة {request.DurationMinutes} دقيقة.",
                ModuleKey: "support",
                DeepLink: $"/dashboard/support",
                EntityType: "SupportTemporaryAccess",
                EntityId: accessReq.Id.ToString(),
                SendEmail: true), ct);
        }

        return new SupportTempAccessDto(
            accessReq.Id, accessReq.TicketId, accessReq.RequestingAgentId, agentName,
            accessReq.TenantId, tenant.Name, accessReq.RequestedScopes, accessReq.Reason,
            accessReq.DurationMinutes, accessReq.Status, accessReq.RequestedAtUtc,
            accessReq.ReviewedAtUtc, accessReq.ExpiresAtUtc, accessReq.RevokedAtUtc, accessReq.ReviewNote);
    }
}

public sealed record DecideTempAccessCommand(Guid RequestId, bool Approve, string? Note = null) : IRequest<Unit>;

public sealed class DecideTempAccessCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    INotificationService notificationService) : IRequestHandler<DecideTempAccessCommand, Unit>
{
    public async Task<Unit> Handle(DecideTempAccessCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var accessReq = await context.SupportTemporaryAccessRequests.FirstOrDefaultAsync(r => r.Id == request.RequestId, ct)
            ?? throw AppException.NotFound("Temporary access request not found.");

        if (accessReq.RequestingAgentId == userId)
        {
            throw AppException.Forbidden("Support staff cannot approve or reject their own temporary access request.");
        }

        var isOwner = await context.TenantMembers.AsNoTracking()
            .AnyAsync(m => m.TenantId == accessReq.TenantId && m.UserId == userId && m.IsActive && m.Role == TenantRole.Owner, ct);
        if (!isOwner)
        {
            throw AppException.Forbidden("Only an active tenant owner can approve or reject temporary support access.");
        }

        if (accessReq.Status != TemporaryAccessStatus.Pending)
        {
            throw AppException.Validation("This temporary access request has already been decided.");
        }

        var utcNow = DateTime.UtcNow;
        if (request.Approve) accessReq.Approve(userId, utcNow, request.Note);
        else accessReq.Reject(userId, utcNow, request.Note);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: request.Approve ? "Support.TempAccessApproved" : "Support.TempAccessRejected",
            EntityType: "SupportTemporaryAccess",
            EntityId: accessReq.Id.ToString(),
            EventKey: HistoryEventKeys.SupportTempAccessDecided,
            ActionKey: HistoryActionKeys.Security,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            TenantId: accessReq.TenantId,
            Reason: request.Note), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);

        await notificationService.NotifyAsync(new NotificationDispatchRequest(
            RecipientUserId: accessReq.RequestingAgentId,
            EventType: "support.temp_access_decided",
            TitleEn: request.Approve ? "Temporary support access approved" : "Temporary support access rejected",
            TitleAr: request.Approve ? "تمت الموافقة على الوصول المؤقت" : "تم رفض طلب الوصول المؤقت",
            BodyEn: request.Note ?? string.Empty,
            BodyAr: request.Note ?? string.Empty,
            ModuleKey: "support",
            DeepLink: $"/support-tickets?ticketId={accessReq.TicketId}",
            EntityType: "SupportTemporaryAccess",
            EntityId: accessReq.Id.ToString()), ct);

        return Unit.Value;
    }
}

public sealed record RevokeTempAccessCommand(Guid RequestId, string? Reason = null) : IRequest<Unit>;

public sealed class RevokeTempAccessCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<RevokeTempAccessCommand, Unit>
{
    public async Task<Unit> Handle(RevokeTempAccessCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var accessReq = await context.SupportTemporaryAccessRequests.FirstOrDefaultAsync(r => r.Id == request.RequestId, ct)
            ?? throw AppException.NotFound("Temporary access request not found.");

        var isOwner = await context.TenantMembers.AsNoTracking()
            .AnyAsync(m => m.TenantId == accessReq.TenantId && m.UserId == userId && m.IsActive && m.Role == TenantRole.Owner, ct);
        if (!isOwner && !isAdmin && !perms.Contains(Permissions.Support.ManageSettings) && accessReq.RequestingAgentId != userId)
        {
            throw AppException.Forbidden("You are not authorized to revoke this temporary access.");
        }

        if (accessReq.Status != TemporaryAccessStatus.Approved)
        {
            throw AppException.Validation("Only active approved temporary access can be revoked.");
        }

        accessReq.Revoke(userId, DateTime.UtcNow, request.Reason);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TempAccessRevoked",
            EntityType: "SupportTemporaryAccess",
            EntityId: accessReq.Id.ToString(),
            EventKey: HistoryEventKeys.SupportTempAccessRevoked,
            ActionKey: HistoryActionKeys.Security,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            TenantId: accessReq.TenantId,
            Reason: request.Reason), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
