using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.PaymentMethods.Commands.RemovePaymentMethod;

public sealed record RemovePaymentMethodCommand(Guid TenantId, Guid PaymentMethodId) : IRequest;

public sealed class RemovePaymentMethodCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<RemovePaymentMethodCommand>
{
    public async Task Handle(RemovePaymentMethodCommand request, CancellationToken ct)
    {
        var target = await context.TenantPaymentMethods
            .FirstOrDefaultAsync(m => m.Id == request.PaymentMethodId && m.TenantId == request.TenantId, ct)
            ?? throw AppException.NotFound("Payment method was not found.");

        if (!target.IsActive)
            return;

        target.Remove();

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentMethodRemoved,
                EntityType: "TenantPaymentMethod",
                EntityId: target.Id.ToString(),
                NewValues: new Dictionary<string, object?> { ["Last4"] = target.Last4, ["CardBrand"] = target.CardBrand },
                EventKey: HistoryEventKeys.BillingPaymentMethodRemoved,
                ActionKey: HistoryActionKeys.Delete,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{target.CardBrand} •••• {target.Last4}",
                Scope: HistoryScope.Platform,
                TenantId: target.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
    }
}
