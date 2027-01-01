using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.Notifications;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Settings;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Settings.Announcements;

public sealed record AnnouncementSummaryDto(
    Guid Id,
    string TitleEn,
    string TitleAr,
    AnnouncementAudienceType TargetAudience,
    bool SendInApp,
    bool SendEmail,
    AnnouncementStatus Status,
    DateTime? ScheduledAtUtc,
    DateTime? PublishedAtUtc,
    DateTime? ExpiresAtUtc,
    int EstimatedRecipientCount,
    int TargetRecipientCount,
    int InAppDeliveredCount,
    int EmailQueuedCount,
    int EmailSuppressedCount,
    DateTime UpdatedAtUtc,
    string ConcurrencyStamp);

public sealed record AnnouncementDetailDto(
    Guid Id,
    string TitleEn,
    string TitleAr,
    string ContentEn,
    string ContentAr,
    AnnouncementAudienceType TargetAudience,
    IReadOnlyList<Guid> TargetCompanyIds,
    IReadOnlyList<int> TargetPlanIds,
    bool SendInApp,
    bool SendEmail,
    AnnouncementStatus Status,
    DateTime? ScheduledAtUtc,
    DateTime? PublishedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? CanceledAtUtc,
    int EstimatedRecipientCount,
    int TargetRecipientCount,
    int InAppDeliveredCount,
    int EmailQueuedCount,
    int EmailSuppressedCount,
    string? CreatedByDisplayName,
    string? PublishedByDisplayName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string ConcurrencyStamp,
    string SchedulingGuaranteeNotice);

public sealed record AnnouncementAudienceEstimateDto(
    int EstimatedCount,
    bool IsEstimate,
    string Note);

public sealed record UpsertAnnouncementRequest(
    string TitleEn,
    string TitleAr,
    string ContentEn,
    string ContentAr,
    AnnouncementAudienceType TargetAudience,
    IReadOnlyList<Guid>? TargetCompanyIds,
    IReadOnlyList<int>? TargetPlanIds,
    bool SendInApp,
    bool SendEmail,
    DateTime? ExpiresAtUtc,
    string? ExpectedConcurrencyStamp);

public sealed record EstimateAnnouncementAudienceRequest(
    AnnouncementAudienceType TargetAudience,
    IReadOnlyList<Guid>? TargetCompanyIds,
    IReadOnlyList<int>? TargetPlanIds);

public sealed record ScheduleAnnouncementRequest(
    DateTime ScheduledAtUtc,
    string? ExpectedConcurrencyStamp);

public sealed record AnnouncementActionRequest(
    string? ExpectedConcurrencyStamp);

public interface IAnnouncementService
{
    Task<PagedResult<AnnouncementSummaryDto>> GetListAsync(
        AnnouncementStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<AnnouncementDetailDto> GetByIdAsync(Guid id, bool canViewDeliveries, CancellationToken ct = default);

    Task<AnnouncementAudienceEstimateDto> EstimateAudienceAsync(
        EstimateAnnouncementAudienceRequest request,
        CancellationToken ct = default);

    Task<AnnouncementDetailDto> CreateDraftAsync(
        UpsertAnnouncementRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<AnnouncementDetailDto> UpdateDraftAsync(
        Guid id,
        UpsertAnnouncementRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<AnnouncementDetailDto> PublishNowAsync(
        Guid id,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<AnnouncementDetailDto> ScheduleAsync(
        Guid id,
        ScheduleAnnouncementRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<AnnouncementDetailDto> CancelAsync(
        Guid id,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<int> ProcessScheduledAnnouncementsAsync(CancellationToken ct = default);
}

public sealed class AnnouncementService(
    IApplicationDbContext context,
    INotificationService notificationService,
    IAuditLogService auditLogService,
    IStringLocalizer<SettingsResources> localizer) : IAnnouncementService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<PagedResult<AnnouncementSummaryDto>> GetListAsync(
        AnnouncementStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, pageNumber);
        var size = Math.Clamp(pageSize, 1, 50);

        var query = context.PlatformAnnouncements.AsNoTracking();
        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.UpdatedAtUtc)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(a => new AnnouncementSummaryDto(
                a.Id,
                a.TitleEn,
                a.TitleAr,
                a.TargetAudience,
                a.SendInApp,
                a.SendEmail,
                a.Status,
                a.ScheduledAtUtc,
                a.PublishedAtUtc,
                a.ExpiresAtUtc,
                a.EstimatedRecipientCount,
                a.TargetRecipientCount,
                a.InAppDeliveredCount,
                a.EmailQueuedCount,
                a.EmailSuppressedCount,
                a.UpdatedAtUtc,
                a.ConcurrencyStamp))
            .ToListAsync(ct);

        return new PagedResult<AnnouncementSummaryDto>(items, page, size, total);
    }

    public async Task<AnnouncementDetailDto> GetByIdAsync(Guid id, bool canViewDeliveries, CancellationToken ct = default)
    {
        var a = await context.PlatformAnnouncements
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw AppException.NotFound(localizer["Announcements.NotFound"]);

        return ToDetailDto(a, canViewDeliveries);
    }

    public async Task<AnnouncementAudienceEstimateDto> EstimateAudienceAsync(
        EstimateAnnouncementAudienceRequest request,
        CancellationToken ct = default)
    {
        ValidateAudienceSelection(request.TargetAudience, request.TargetCompanyIds, request.TargetPlanIds);
        var recipientIds = await ResolveAudienceUserIdsAsync(
            request.TargetAudience,
            request.TargetCompanyIds ?? [],
            request.TargetPlanIds ?? [],
            ct);

        return new AnnouncementAudienceEstimateDto(
            EstimatedCount: recipientIds.Count,
            IsEstimate: true,
            Note: localizer["Announcements.EstimateNote"].Value);
    }

    public async Task<AnnouncementDetailDto> CreateDraftAsync(
        UpsertAnnouncementRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        ValidateUpsertRequest(request);
        var companyIds = request.TargetCompanyIds?.Distinct().ToList() ?? [];
        var planIds = request.TargetPlanIds?.Distinct().ToList() ?? [];
        var recipients = await ResolveAudienceUserIdsAsync(request.TargetAudience, companyIds, planIds, ct);

        var entity = PlatformAnnouncement.CreateDraft(
            request.TitleEn,
            request.TitleAr,
            request.ContentEn,
            request.ContentAr,
            request.TargetAudience,
            companyIds.Count > 0 ? JsonSerializer.Serialize(companyIds, JsonOptions) : null,
            planIds.Count > 0 ? JsonSerializer.Serialize(planIds, JsonOptions) : null,
            request.SendInApp,
            request.SendEmail,
            request.ExpiresAtUtc,
            recipients.Count,
            actorUserId,
            actorDisplayName);

        context.PlatformAnnouncements.Add(entity);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Announcements.DraftCreated",
            EntityType: "PlatformAnnouncement",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["audience"] = entity.TargetAudience.ToString() },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: entity.TitleEn),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDetailDto(entity, canViewDeliveries: true);
    }

    public async Task<AnnouncementDetailDto> UpdateDraftAsync(
        Guid id,
        UpsertAnnouncementRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        ValidateUpsertRequest(request);
        var entity = await context.PlatformAnnouncements.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw AppException.NotFound(localizer["Announcements.NotFound"]);

        if (entity.Status is not (AnnouncementStatus.Draft or AnnouncementStatus.Scheduled))
        {
            throw AppException.Validation("Status", localizer["Announcements.Validation.OnlyDraftOrScheduledEditable"]);
        }

        if (string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        var companyIds = request.TargetCompanyIds?.Distinct().ToList() ?? [];
        var planIds = request.TargetPlanIds?.Distinct().ToList() ?? [];
        var recipients = await ResolveAudienceUserIdsAsync(request.TargetAudience, companyIds, planIds, ct);

        entity.UpdateDraft(
            request.TitleEn,
            request.TitleAr,
            request.ContentEn,
            request.ContentAr,
            request.TargetAudience,
            companyIds.Count > 0 ? JsonSerializer.Serialize(companyIds, JsonOptions) : null,
            planIds.Count > 0 ? JsonSerializer.Serialize(planIds, JsonOptions) : null,
            request.SendInApp,
            request.SendEmail,
            request.ExpiresAtUtc,
            recipients.Count,
            actorUserId,
            actorDisplayName);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Announcements.DraftUpdated",
            EntityType: "PlatformAnnouncement",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["audience"] = entity.TargetAudience.ToString() },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: entity.TitleEn),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDetailDto(entity, canViewDeliveries: true);
    }

    public async Task<AnnouncementDetailDto> PublishNowAsync(
        Guid id,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var entity = await context.PlatformAnnouncements.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw AppException.NotFound(localizer["Announcements.NotFound"]);

        if (entity.Status == AnnouncementStatus.Published)
        {
            // Idempotent return
            return ToDetailDto(entity, canViewDeliveries: true);
        }

        if (entity.Status is AnnouncementStatus.Canceled or AnnouncementStatus.Expired)
        {
            throw AppException.Validation("Status", localizer["Announcements.Validation.CannotPublishCanceledOrExpired"]);
        }

        if (entity.ExpiresAtUtc.HasValue && entity.ExpiresAtUtc.Value <= DateTime.UtcNow)
        {
            entity.MarkExpired();
            await context.SaveChangesAsync(ct);
            throw AppException.Validation("ExpiresAtUtc", localizer["Announcements.Validation.AlreadyExpired"]);
        }

        if (string.IsNullOrWhiteSpace(expectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        await ExecutePublishAsync(entity, actorUserId, actorDisplayName, ct);
        return ToDetailDto(entity, canViewDeliveries: true);
    }

    public async Task<AnnouncementDetailDto> ScheduleAsync(
        Guid id,
        ScheduleAnnouncementRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var entity = await context.PlatformAnnouncements.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw AppException.NotFound(localizer["Announcements.NotFound"]);

        if (entity.Status is not (AnnouncementStatus.Draft or AnnouncementStatus.Scheduled))
        {
            throw AppException.Validation("Status", localizer["Announcements.Validation.OnlyDraftOrScheduledEditable"]);
        }

        if (string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        var utcNow = DateTime.UtcNow;
        if (request.ScheduledAtUtc <= utcNow.AddMinutes(-1))
        {
            throw AppException.Validation("ScheduledAtUtc", localizer["Announcements.Validation.ScheduleMustBeFuture"]);
        }

        if (entity.ExpiresAtUtc.HasValue && entity.ExpiresAtUtc.Value <= request.ScheduledAtUtc)
        {
            throw AppException.Validation("ExpiresAtUtc", localizer["Announcements.Validation.ExpiryMustBeAfterSchedule"]);
        }

        var companyIds = ParseGuidList(entity.TargetCompanyIdsJson);
        var planIds = ParseIntList(entity.TargetPlanIdsJson);
        var recipients = await ResolveAudienceUserIdsAsync(entity.TargetAudience, companyIds, planIds, ct);

        entity.Schedule(request.ScheduledAtUtc, recipients.Count, actorUserId, actorDisplayName);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Announcements.Scheduled",
            EntityType: "PlatformAnnouncement",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["scheduledAtUtc"] = request.ScheduledAtUtc },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: entity.TitleEn),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDetailDto(entity, canViewDeliveries: true);
    }

    public async Task<AnnouncementDetailDto> CancelAsync(
        Guid id,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var entity = await context.PlatformAnnouncements.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw AppException.NotFound(localizer["Announcements.NotFound"]);

        if (entity.Status == AnnouncementStatus.Canceled)
        {
            return ToDetailDto(entity, canViewDeliveries: true);
        }

        if (string.IsNullOrWhiteSpace(expectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        entity.Cancel(actorUserId, actorDisplayName);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Announcements.Canceled",
            EntityType: "PlatformAnnouncement",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: entity.TitleEn),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDetailDto(entity, canViewDeliveries: true);
    }

    public async Task<int> ProcessScheduledAnnouncementsAsync(CancellationToken ct = default)
    {
        var utcNow = DateTime.UtcNow;

        // 1. Mark expired scheduled/published announcements
        var toExpire = await context.PlatformAnnouncements
            .Where(a => (a.Status == AnnouncementStatus.Scheduled || a.Status == AnnouncementStatus.Published) &&
                        a.ExpiresAtUtc.HasValue &&
                        a.ExpiresAtUtc.Value <= utcNow)
            .Take(25)
            .ToListAsync(ct);

        foreach (var item in toExpire)
        {
            item.MarkExpired();
        }
        if (toExpire.Count > 0)
        {
            await context.SaveChangesAsync(ct);
        }

        // 2. Publish due scheduled announcements in bounded batches
        var due = await context.PlatformAnnouncements
            .Where(a => a.Status == AnnouncementStatus.Scheduled &&
                        a.ScheduledAtUtc.HasValue &&
                        a.ScheduledAtUtc.Value <= utcNow &&
                        (!a.ExpiresAtUtc.HasValue || a.ExpiresAtUtc.Value > utcNow))
            .OrderBy(a => a.ScheduledAtUtc)
            .Take(5)
            .ToListAsync(ct);

        var publishedCount = 0;
        foreach (var announcement in due)
        {
            await ExecutePublishAsync(announcement, announcement.UpdatedByUserId, announcement.UpdatedByDisplayName, ct);
            publishedCount++;
        }

        return publishedCount;
    }

    private async Task ExecutePublishAsync(
        PlatformAnnouncement entity,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct)
    {
        var companyIds = ParseGuidList(entity.TargetCompanyIdsJson);
        var planIds = ParseIntList(entity.TargetPlanIdsJson);
        var recipientIds = await ResolveAudienceUserIdsAsync(entity.TargetAudience, companyIds, planIds, ct);

        entity.MarkPublishing(recipientIds.Count, actorUserId, actorDisplayName);
        await context.SaveChangesAsync(ct);

        var existingDeliveredUserIds = await context.PlatformAnnouncementDeliveries
            .AsNoTracking()
            .Where(d => d.AnnouncementId == entity.Id)
            .Select(d => d.RecipientUserId)
            .ToHashSetAsync(ct);

        var inAppDelivered = 0;
        var emailQueued = 0;
        var emailSuppressed = 0;

        foreach (var recipientId in recipientIds)
        {
            if (existingDeliveredUserIds.Contains(recipientId))
            {
                continue;
            }

            if (entity.SendInApp)
            {
                var notif = await notificationService.NotifyAsync(new NotificationDispatchRequest(
                    RecipientUserId: recipientId,
                    EventType: NotificationEventTypes.PlatformAnnouncement,
                    TitleEn: entity.TitleEn,
                    TitleAr: entity.TitleAr,
                    BodyEn: entity.ContentEn,
                    BodyAr: entity.ContentAr,
                    ModuleKey: "Announcements",
                    DeepLink: null,
                    EntityType: "PlatformAnnouncement",
                    EntityId: entity.Id.ToString(),
                    DeduplicationKey: $"announcement:{entity.Id}:{recipientId}",
                    SendEmail: entity.SendEmail), ct);

                if (notif is not null)
                {
                    inAppDelivered++;
                    context.PlatformAnnouncementDeliveries.Add(PlatformAnnouncementDelivery.Create(
                        entity.Id, recipientId, NotificationChannel.InApp, "Delivered"));

                    if (entity.SendEmail)
                    {
                        var emailLogStatus = await context.NotificationDeliveryLogs
                            .AsNoTracking()
                            .Where(l => l.NotificationId == notif.Id && l.Channel == NotificationChannel.Email)
                            .Select(l => (NotificationDeliveryStatus?)l.Status)
                            .FirstOrDefaultAsync(ct);

                        if (emailLogStatus == NotificationDeliveryStatus.Delivered || emailLogStatus == NotificationDeliveryStatus.Pending)
                        {
                            emailQueued++;
                            context.PlatformAnnouncementDeliveries.Add(PlatformAnnouncementDelivery.Create(
                                entity.Id, recipientId, NotificationChannel.Email, emailLogStatus.Value.ToString()));
                        }
                        else
                        {
                            emailSuppressed++;
                        }
                    }
                }
            }
        }

        entity.MarkPublished(recipientIds.Count, inAppDelivered, emailQueued, emailSuppressed, DateTime.UtcNow);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Announcements.Published",
            EntityType: "PlatformAnnouncement",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["targetRecipientCount"] = recipientIds.Count,
                ["inAppDeliveredCount"] = inAppDelivered,
                ["emailQueuedCount"] = emailQueued
            },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: entity.TitleEn),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);
    }

    private async Task<List<string>> ResolveAudienceUserIdsAsync(
        AnnouncementAudienceType audience,
        IReadOnlyList<Guid> companyIds,
        IReadOnlyList<int> planIds,
        CancellationToken ct)
    {
        var activeUsers = context.ApplicationUsers
            .AsNoTracking()
            .Where(u => !u.IsDeleted && !u.IsBlocked && u.IsActivated);

        var platformEmployeeIdsQuery = (
            from ur in context.UserRoles.AsNoTracking()
            join rc in context.RoleClaims.AsNoTracking() on ur.RoleId equals rc.RoleId
            where rc.ClaimType == Permissions.ClaimType
            select ur.UserId)
            .Union(context.SupportAgentProfiles.AsNoTracking().Where(a => a.IsEligible).Select(a => a.UserId));

        return audience switch
        {
            AnnouncementAudienceType.AllUsers => await activeUsers
                .Select(u => u.Id)
                .Distinct()
                .ToListAsync(ct),

            AnnouncementAudienceType.Customers => await activeUsers
                .Where(u =>
                    !context.TenantMembers.Any(m => m.UserId == u.Id && m.IsActive) &&
                    !platformEmployeeIdsQuery.Contains(u.Id))
                .Select(u => u.Id)
                .Distinct()
                .ToListAsync(ct),

            AnnouncementAudienceType.Companies => await (
                from m in context.TenantMembers.AsNoTracking()
                join t in context.Tenants.AsNoTracking() on m.TenantId equals t.Id
                join u in activeUsers on m.UserId equals u.Id
                where !t.IsDeleted && m.IsActive
                select u.Id)
                .Distinct()
                .ToListAsync(ct),

            AnnouncementAudienceType.SpecificCompanies => await (
                from m in context.TenantMembers.AsNoTracking()
                join t in context.Tenants.AsNoTracking() on m.TenantId equals t.Id
                join u in activeUsers on m.UserId equals u.Id
                where !t.IsDeleted && m.IsActive && companyIds.Contains(t.Id)
                select u.Id)
                .Distinct()
                .ToListAsync(ct),

            AnnouncementAudienceType.PlanSubscribers => await (
                from sub in context.TenantSubscriptions.AsNoTracking()
                join t in context.Tenants.AsNoTracking() on sub.TenantId equals t.Id
                join m in context.TenantMembers.AsNoTracking() on t.Id equals m.TenantId
                join u in activeUsers on m.UserId equals u.Id
                where !t.IsDeleted &&
                      m.IsActive &&
                      planIds.Contains(sub.PlanId) &&
                      (sub.Status == SubscriptionStatus.Active || sub.Status == SubscriptionStatus.Trialing)
                select u.Id)
                .Distinct()
                .ToListAsync(ct),

            AnnouncementAudienceType.PlatformEmployees => await activeUsers
                .Where(u => platformEmployeeIdsQuery.Contains(u.Id))
                .Select(u => u.Id)
                .Distinct()
                .ToListAsync(ct),

            _ => []
        };
    }

    private void ValidateUpsertRequest(UpsertAnnouncementRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(request.TitleEn) || request.TitleEn.Trim().Length > 200)
            errors["titleEn"] = [localizer["Announcements.Validation.TitleRequired"].Value];
        if (string.IsNullOrWhiteSpace(request.TitleAr) || request.TitleAr.Trim().Length > 200)
            errors["titleAr"] = [localizer["Announcements.Validation.TitleRequired"].Value];
        if (string.IsNullOrWhiteSpace(request.ContentEn) || request.ContentEn.Trim().Length > 4000)
            errors["contentEn"] = [localizer["Announcements.Validation.ContentRequired"].Value];
        if (string.IsNullOrWhiteSpace(request.ContentAr) || request.ContentAr.Trim().Length > 4000)
            errors["contentAr"] = [localizer["Announcements.Validation.ContentRequired"].Value];
        if (!request.SendInApp && !request.SendEmail)
            errors["channels"] = [localizer["Announcements.Validation.ChannelRequired"].Value];

        if (errors.Count > 0)
        {
            throw new AppException(errors, "ANNOUNCEMENT_VALIDATION_FAILED");
        }

        ValidateAudienceSelection(request.TargetAudience, request.TargetCompanyIds, request.TargetPlanIds);
    }

    private void ValidateAudienceSelection(
        AnnouncementAudienceType audience,
        IReadOnlyList<Guid>? companyIds,
        IReadOnlyList<int>? planIds)
    {
        if (audience == AnnouncementAudienceType.SpecificCompanies && (companyIds is null || companyIds.Count == 0))
        {
            throw AppException.Validation("targetCompanyIds", localizer["Announcements.Validation.CompaniesRequired"]);
        }

        if (audience == AnnouncementAudienceType.PlanSubscribers && (planIds is null || planIds.Count == 0))
        {
            throw AppException.Validation("targetPlanIds", localizer["Announcements.Validation.PlansRequired"]);
        }
    }

    private AnnouncementDetailDto ToDetailDto(PlatformAnnouncement a, bool canViewDeliveries) =>
        new(
            a.Id,
            a.TitleEn,
            a.TitleAr,
            a.ContentEn,
            a.ContentAr,
            a.TargetAudience,
            ParseGuidList(a.TargetCompanyIdsJson),
            ParseIntList(a.TargetPlanIdsJson),
            a.SendInApp,
            a.SendEmail,
            a.Status,
            a.ScheduledAtUtc,
            a.PublishedAtUtc,
            a.ExpiresAtUtc,
            a.CanceledAtUtc,
            a.EstimatedRecipientCount,
            canViewDeliveries ? a.TargetRecipientCount : 0,
            canViewDeliveries ? a.InAppDeliveredCount : 0,
            canViewDeliveries ? a.EmailQueuedCount : 0,
            canViewDeliveries ? a.EmailSuppressedCount : 0,
            a.CreatedByDisplayName,
            a.PublishedByDisplayName,
            a.CreatedAtUtc,
            a.UpdatedAtUtc,
            a.ConcurrencyStamp,
            localizer["Announcements.SchedulingGuarantee"].Value);

    private static List<Guid> ParseGuidList(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<Guid>>(json, JsonOptions) ?? [];

    private static List<int> ParseIntList(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<int>>(json, JsonOptions) ?? [];
}
