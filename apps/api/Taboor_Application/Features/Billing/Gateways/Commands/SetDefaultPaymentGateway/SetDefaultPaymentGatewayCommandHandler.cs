using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway;

public sealed class SetDefaultPaymentGatewayCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<SetDefaultPaymentGatewayCommand, PaymentGatewayDto>
{
    public async Task<PaymentGatewayDto> Handle(SetDefaultPaymentGatewayCommand request, CancellationToken ct)
    {
        PaymentGateway gateway;
        string? previousDefaultKey;

        var targetEnvironment = await context.PaymentGateways
            .AsNoTracking()
            .Where(g => g.Id == request.GatewayId)
            .Select(g => (BillingEnvironment?)g.Environment)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Payment gateway was not found.");

        try
        {
            await using var tx = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            // Acquire an exclusive update lock on all gateways in this environment FIRST (before any Serializable S-lock)
            // to prevent S-to-X conversion deadlocks under concurrent default switches.
            await context.PaymentGateways
                .Where(g => g.Environment == targetEnvironment)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConcurrencyStamp, x => x.ConcurrencyStamp), ct);

            gateway = await context.PaymentGateways
                .FirstOrDefaultAsync(g => g.Id == request.GatewayId, ct)
                ?? throw AppException.NotFound("Payment gateway was not found.");

            if (!string.Equals(gateway.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict("Payment gateway was modified by another administrator. Please reload and try again.");
            }

            if (!gateway.IsEnabled)
            {
                throw AppException.Conflict("A disabled payment gateway cannot be set as default.");
            }

            var previousDefaults = await context.PaymentGateways
                .Where(g => g.Environment == gateway.Environment && g.IsDefault && g.Id != gateway.Id)
                .ToListAsync(ct);

            previousDefaultKey = previousDefaults.FirstOrDefault()?.Key;

            if (previousDefaults.Count > 0)
            {
                foreach (var prev in previousDefaults)
                {
                    prev.SetEnabled(prev.IsEnabled, isDefault: false);
                }

                // Flush clearing previous default before marking new default so UX_PaymentGateways_Environment_Default is never violated.
                await context.SaveChangesAsync(ct);
            }

            gateway.SetEnabled(true, isDefault: true);

            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    Action: HistoryEventKeys.BillingGatewayDefaultChanged,
                    EntityType: "PaymentGateway",
                    EntityId: gateway.Id.ToString(),
                    PreviousValues: new Dictionary<string, object?> { ["DefaultGateway"] = previousDefaultKey },
                    NewValues: new Dictionary<string, object?> { ["DefaultGateway"] = gateway.Key, ["Environment"] = gateway.Environment.ToString() },
                    EventKey: HistoryEventKeys.BillingGatewayDefaultChanged,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Billing,
                    ResourceNameSnapshot: $"{gateway.Key} ({gateway.Environment})",
                    Scope: HistoryScope.Platform),
                saveChanges: false,
                ct: ct);

            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Default payment gateway was updated concurrently. Please reload and try again.");
        }
        catch (DbUpdateException ex) when (BillingSqlExceptionClassifier.IsUniqueConstraintViolation(ex, "UX_PaymentGateways_Environment_Default"))
        {
            throw AppException.Conflict("Default payment gateway was updated concurrently. Please reload and try again.");
        }

        var cred = await context.PaymentGatewayCredentials
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.PaymentGatewayId == gateway.Id && c.Environment == gateway.Environment, ct);

        return GetPaymentGatewaysQueryHandler.MapDto(gateway, cred);
    }
}
