using FluentValidation;
using MediatR;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Commands.RecordIntentionalView;

public sealed record RecordIntentionalViewCommand(
    string ModuleKey,
    string EntityType,
    string EntityId,
    string? ResourceName = null,
    string? InteractionId = null,
    string? TargetUserId = null,
    Guid? TenantId = null
) : IRequest<bool>;

public sealed class RecordIntentionalViewValidator : AbstractValidator<RecordIntentionalViewCommand>
{
    private static readonly HashSet<string> AllowedViewModules = new(StringComparer.OrdinalIgnoreCase)
    {
        HistoryModuleKeys.Roles,
        HistoryModuleKeys.Users,
        HistoryModuleKeys.Plans,
        HistoryModuleKeys.Tenants,
        HistoryModuleKeys.Subscriptions,
        HistoryModuleKeys.Features,
        HistoryModuleKeys.History,
        HistoryModuleKeys.Reports
    };

    public RecordIntentionalViewValidator()
    {
        RuleFor(x => x.ModuleKey)
            .NotEmpty()
            .Must(m => AllowedViewModules.Contains(m.Trim()))
            .WithMessage("ModuleKey must be a supported platform view module.");

        RuleFor(x => x.EntityType).NotEmpty().MaximumLength(100);
        RuleFor(x => x.EntityId).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ResourceName).MaximumLength(256);
        RuleFor(x => x.InteractionId).NotEmpty().MaximumLength(128);
    }
}

public sealed class RecordIntentionalViewCommandHandler(
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<RecordIntentionalViewCommand, bool>
{
    public async Task<bool> Handle(RecordIntentionalViewCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var moduleKey = request.ModuleKey.Trim().ToLowerInvariant();
        var requiredPermission = HistoryAuthorizationHelper.GetRequiredPermissionForModule(moduleKey);
        if (requiredPermission is not null)
        {
            var isAdmin = await permissionService.IsPlatformAdminAsync(userId, ct);
            if (!isAdmin && !await permissionService.HasPermissionAsync(userId, requiredPermission, ct))
            {
                throw AppException.Forbidden("You do not have permission to access this module.");
            }
        }

        var (eventKey, actionName) = moduleKey switch
        {
            HistoryModuleKeys.Roles => (HistoryEventKeys.RoleViewed, "Role.Viewed"),
            HistoryModuleKeys.Users => (HistoryEventKeys.UserViewed, "User.Viewed"),
            HistoryModuleKeys.Plans => (HistoryEventKeys.PlanViewed, "Plan.Viewed"),
            HistoryModuleKeys.Tenants => (HistoryEventKeys.TenantViewed, "Tenant.Viewed"),
            HistoryModuleKeys.Subscriptions => (HistoryEventKeys.SubscriptionViewed, "Subscription.Viewed"),
            HistoryModuleKeys.Features => (HistoryEventKeys.FeatureViewed, "Feature.Viewed"),
            HistoryModuleKeys.Reports => request.EntityId.Equals("landing", StringComparison.OrdinalIgnoreCase)
                ? (HistoryEventKeys.ReportsLandingViewed, "Reports.LandingViewed")
                : (HistoryEventKeys.ReportViewed, "Reports.Viewed"),
            _ => (HistoryEventKeys.HistoryViewed, "History.Viewed")
        };

        var entry = new AuditLogEntry(
            Action: actionName,
            EntityType: request.EntityType.Trim(),
            EntityId: request.EntityId.Trim(),
            TargetUserId: request.TargetUserId,
            EventKey: eventKey,
            ActionKey: HistoryActionKeys.View,
            ModuleKey: moduleKey,
            ResourceNameSnapshot: string.IsNullOrWhiteSpace(request.ResourceName) ? null : request.ResourceName.Trim(),
            Scope: HistoryScope.Platform,
            TenantId: request.TenantId,
            InteractionId: request.InteractionId?.Trim());

        return await auditLogService.WriteViewIfAbsentAsync(entry, ct);
    }
}
