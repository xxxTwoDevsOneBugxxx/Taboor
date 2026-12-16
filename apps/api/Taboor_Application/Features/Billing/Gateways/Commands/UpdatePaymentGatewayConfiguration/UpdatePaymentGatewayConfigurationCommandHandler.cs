using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration;

public sealed class UpdatePaymentGatewayConfigurationCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdatePaymentGatewayConfigurationCommand, PaymentGatewayDto>
{
    public async Task<PaymentGatewayDto> Handle(UpdatePaymentGatewayConfigurationCommand request, CancellationToken ct)
    {
        var gateway = await context.PaymentGateways
            .FirstOrDefaultAsync(g => g.Id == request.GatewayId, ct)
            ?? throw AppException.NotFound("Payment gateway was not found.");

        if (!string.Equals(gateway.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Payment gateway was modified by another administrator. Please reload and try again.");
        }

        var beforeMerchantId = gateway.MerchantId;
        var beforeIntegrationId = gateway.IntegrationId;

        var methodsCsv = request.SupportedPaymentMethods is null
            ? null
            : string.Join(',', request.SupportedPaymentMethods);

        gateway.UpdateConfiguration(
            request.DisplayNameEn,
            request.DisplayNameAr,
            request.MerchantId,
            request.IntegrationId,
            request.IframeId,
            request.PublicKey,
            methodsCsv);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingGatewayUpdated,
                EntityType: "PaymentGateway",
                EntityId: gateway.Id.ToString(),
                PreviousValues: new Dictionary<string, object?>
                {
                    ["MerchantId"] = beforeMerchantId,
                    ["IntegrationId"] = beforeIntegrationId
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["MerchantId"] = gateway.MerchantId,
                    ["IntegrationId"] = gateway.IntegrationId
                },
                EventKey: HistoryEventKeys.BillingGatewayUpdated,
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
