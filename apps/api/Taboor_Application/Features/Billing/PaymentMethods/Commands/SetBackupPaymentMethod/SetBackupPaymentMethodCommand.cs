using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.PaymentMethods.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.PaymentMethods.Commands.SetBackupPaymentMethod;

public sealed record SetBackupPaymentMethodCommand(
    Guid TenantId,
    Guid PaymentMethodId,
    bool IsBackup,
    bool BackupAuthorized) : IRequest<TenantPaymentMethodDto>;

public sealed class SetBackupPaymentMethodCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<SetBackupPaymentMethodCommand, TenantPaymentMethodDto>
{
    public async Task<TenantPaymentMethodDto> Handle(SetBackupPaymentMethodCommand request, CancellationToken ct)
    {
        var target = await context.TenantPaymentMethods
            .FirstOrDefaultAsync(m => m.Id == request.PaymentMethodId && m.TenantId == request.TenantId, ct)
            ?? throw AppException.NotFound("Payment method was not found.");

        if (!target.IsActive)
            throw AppException.Conflict("Inactive payment method cannot be configured as backup.");

        if (request.BackupAuthorized && !request.IsBackup)
            throw AppException.Validation(new Dictionary<string, string[]> { ["backupAuthorized"] = ["BackupAuthorized requires IsBackup = true."] });

        target.SetBackup(request.IsBackup, request.BackupAuthorized);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentMethodBackupChanged,
                EntityType: "TenantPaymentMethod",
                EntityId: target.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Last4"] = target.Last4,
                    ["IsBackup"] = target.IsBackup,
                    ["BackupAuthorized"] = target.BackupAuthorized
                },
                EventKey: HistoryEventKeys.BillingPaymentMethodBackupChanged,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{target.CardBrand} •••• {target.Last4}",
                Scope: HistoryScope.Platform,
                TenantId: target.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new TenantPaymentMethodDto(
            target.Id, target.TenantId, target.Environment, target.ProviderKey,
            target.CardBrand, target.Last4, target.ExpMonth, target.ExpYear,
            target.IsExpired(DateTime.UtcNow), target.IsDefault, target.IsBackup,
            target.BackupAuthorized, target.IsActive, target.CreatedAtUtc, target.ConcurrencyStamp);
    }
}
