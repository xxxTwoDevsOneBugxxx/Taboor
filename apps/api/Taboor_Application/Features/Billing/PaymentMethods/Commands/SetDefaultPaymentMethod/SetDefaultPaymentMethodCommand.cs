using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.PaymentMethods.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.PaymentMethods.Commands.SetDefaultPaymentMethod;

public sealed record SetDefaultPaymentMethodCommand(Guid TenantId, Guid PaymentMethodId) : IRequest<TenantPaymentMethodDto>;

public sealed class SetDefaultPaymentMethodCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<SetDefaultPaymentMethodCommand, TenantPaymentMethodDto>
{
    public async Task<TenantPaymentMethodDto> Handle(SetDefaultPaymentMethodCommand request, CancellationToken ct)
    {
        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var target = await context.TenantPaymentMethods
            .FirstOrDefaultAsync(m => m.Id == request.PaymentMethodId && m.TenantId == request.TenantId, ct)
            ?? throw AppException.NotFound("Payment method was not found.");

        if (!target.IsActive)
            throw AppException.Conflict("Inactive payment method cannot be set as default.");

        var others = await context.TenantPaymentMethods
            .Where(m => m.TenantId == request.TenantId && m.Environment == target.Environment && m.IsActive && m.IsDefault && m.Id != target.Id)
            .ToListAsync(ct);

        foreach (var other in others)
            other.SetDefault(false);

        if (others.Count > 0)
            await context.SaveChangesAsync(ct);

        target.SetDefault(true);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentMethodDefaultChanged,
                EntityType: "TenantPaymentMethod",
                EntityId: target.Id.ToString(),
                NewValues: new Dictionary<string, object?> { ["Last4"] = target.Last4, ["CardBrand"] = target.CardBrand },
                EventKey: HistoryEventKeys.BillingPaymentMethodDefaultChanged,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{target.CardBrand} •••• {target.Last4}",
                Scope: HistoryScope.Platform,
                TenantId: target.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new TenantPaymentMethodDto(
            target.Id, target.TenantId, target.Environment, target.ProviderKey,
            target.CardBrand, target.Last4, target.ExpMonth, target.ExpYear,
            target.IsExpired(DateTime.UtcNow), target.IsDefault, target.IsBackup,
            target.BackupAuthorized, target.IsActive, target.CreatedAtUtc, target.ConcurrencyStamp);
    }
}
