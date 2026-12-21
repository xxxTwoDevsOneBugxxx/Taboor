using System.Data.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway;

public sealed class TogglePaymentGatewayCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<TogglePaymentGatewayCommand, PaymentGatewayDto>
{
    public async Task<PaymentGatewayDto> Handle(TogglePaymentGatewayCommand request, CancellationToken ct)
    {
        var gateway = await context.PaymentGateways
            .FirstOrDefaultAsync(g => g.Id == request.GatewayId, ct)
            ?? throw AppException.NotFound("Payment gateway was not found.");

        if (!string.Equals(gateway.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Payment gateway was modified by another administrator. Please reload and try again.");
        }

        if (!request.IsEnabled && gateway.IsDefault)
        {
            throw AppException.Conflict("Cannot disable the default payment gateway. Assign another default gateway in this environment first.");
        }

        var beforeEnabled = gateway.IsEnabled;
        gateway.SetEnabled(request.IsEnabled, gateway.IsDefault && request.IsEnabled);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingGatewayToggled,
                EntityType: "PaymentGateway",
                EntityId: gateway.Id.ToString(),
                PreviousValues: new Dictionary<string, object?> { ["IsEnabled"] = beforeEnabled },
                NewValues: new Dictionary<string, object?> { ["IsEnabled"] = gateway.IsEnabled },
                EventKey: HistoryEventKeys.BillingGatewayToggled,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{gateway.Key} ({gateway.Environment})",
                Scope: HistoryScope.Platform),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Payment gateway was modified by another administrator. Please reload and try again.");
        }

        var cred = await context.PaymentGatewayCredentials
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.PaymentGatewayId == gateway.Id && c.Environment == gateway.Environment, ct);

        return GetPaymentGatewaysQueryHandler.MapDto(gateway, cred);
    }
}
