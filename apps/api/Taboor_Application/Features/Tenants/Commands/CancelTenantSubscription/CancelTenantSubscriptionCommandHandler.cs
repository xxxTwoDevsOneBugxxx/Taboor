using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CancelTenantSubscription;

/// <summary>
/// Handler for CancelTenantSubscriptionCommand.
/// Enforces business rules for cancellation, transitions subscription to Canceled status,
/// and persists cancellation metadata.
/// </summary>
public class CancelTenantSubscriptionCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<CancelTenantSubscriptionCommand>
{
    public async Task Handle(CancelTenantSubscriptionCommand request, CancellationToken ct)
    {
        // 1. Ensure Tenant exists
        var tenant = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == request.TenantId)
            .Select(t => new { t.Id, t.Name })
            .FirstOrDefaultAsync(ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
        }

        // 2. Retrieve latest subscription
        var currentSub = await context.TenantSubscriptions
            .Where(s => s.TenantId == request.TenantId)
            .OrderByDescending(s => s.StartDate)
            .FirstOrDefaultAsync(ct);

        if (currentSub is null)
        {
            throw AppException.Conflict("Tenant does not have an active subscription to cancel.");
        }

        if (currentSub.Status == SubscriptionStatus.Canceled)
        {
            throw AppException.Conflict("Tenant's subscription is already canceled.");
        }

        if (currentSub.Status == SubscriptionStatus.Expired)
        {
            throw AppException.Conflict("Subscription has already expired and cannot be canceled.");
        }

        var prevStatus = currentSub.Status.ToString();

        // 3. Execute domain behavior and persist audit log atomically
        currentSub.Cancel(request.Reason);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Subscription.Cancelled",
            EntityType: "TenantSubscription",
            EntityId: currentSub.Id.ToString(),
            PreviousValues: new Dictionary<string, object?> { ["status"] = prevStatus },
            NewValues: new Dictionary<string, object?> { ["status"] = currentSub.Status.ToString(), ["reason"] = request.Reason },
            EventKey: HistoryEventKeys.SubscriptionCancelled,
            ActionKey: HistoryActionKeys.Cancel,
            ModuleKey: HistoryModuleKeys.Subscriptions,
            ResourceNameSnapshot: tenant.Name,
            Scope: HistoryScope.Platform,
            TenantId: tenant.Id,
            Reason: request.Reason), saveChanges: false, ct: ct);

        await context.SaveChangesAsync(ct);
    }
}
