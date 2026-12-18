using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.Commands.OpenPaymentDispute;

public sealed record OpenPaymentDisputeCommand(
    Guid PaymentId,
    string ProviderDisputeId,
    decimal DisputedAmount,
    decimal ChargebackFeeAmount,
    string Reason,
    string? AdminNotes = null) : IRequest<PaymentDisputeDto>;

public sealed class OpenPaymentDisputeValidator : AbstractValidator<OpenPaymentDisputeCommand>
{
    public OpenPaymentDisputeValidator()
    {
        RuleFor(x => x.PaymentId).NotEmpty();
        RuleFor(x => x.ProviderDisputeId).NotEmpty().MaximumLength(160);
        RuleFor(x => x.DisputedAmount).GreaterThan(0);
        RuleFor(x => x.ChargebackFeeAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class OpenPaymentDisputeCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<OpenPaymentDisputeCommand, PaymentDisputeDto>
{
    public async Task<PaymentDisputeDto> Handle(OpenPaymentDisputeCommand request, CancellationToken ct)
    {
        var payment = await context.BillingPayments
            .Include(p => p.Tenant)
            .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw AppException.NotFound("Payment was not found.");

        var existing = await context.PaymentDisputes
            .AsNoTracking()
            .FirstOrDefaultAsync(
                d => d.ProviderKey == payment.GatewayKey
                    && d.Environment == payment.Environment
                    && d.ProviderDisputeId == request.ProviderDisputeId.Trim(),
                ct);

        if (existing is not null)
        {
            return new PaymentDisputeDto(
                existing.Id, existing.TenantId, payment.Tenant.Name, existing.PaymentId,
                existing.Environment, existing.ProviderKey, existing.ProviderDisputeId,
                existing.Currency, existing.DisputedAmount, existing.ChargebackFeeAmount,
                existing.Status, existing.Reason, existing.AdminNotes,
                existing.OpenedAtUtc, existing.ResolvedAtUtc, existing.ConcurrencyStamp,
                existing.ReversalAccountingMode, existing.OverlappingRefundId, existing.OverlappingDisputeId,
                existing.OverlappingAmount, existing.AccountingEvidenceSource, existing.AccountingEvidenceReference,
                existing.AccountingJustification, existing.AccountingClassifiedAtUtc);
        }

        // Pending dispute preserves subscription entitlement!
        var dispute = PaymentDispute.Open(
            payment,
            request.ProviderDisputeId,
            request.DisputedAmount,
            request.ChargebackFeeAmount,
            request.Reason,
            request.AdminNotes);

        context.PaymentDisputes.Add(dispute);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingDisputeOpened,
                EntityType: "PaymentDispute",
                EntityId: dispute.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["ProviderDisputeId"] = dispute.ProviderDisputeId,
                    ["DisputedAmount"] = dispute.DisputedAmount,
                    ["ChargebackFeeAmount"] = dispute.ChargebackFeeAmount,
                    ["Currency"] = dispute.Currency
                },
                EventKey: HistoryEventKeys.BillingDisputeOpened,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: dispute.ProviderDisputeId,
                Scope: HistoryScope.Platform,
                TenantId: dispute.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new PaymentDisputeDto(
            dispute.Id, dispute.TenantId, payment.Tenant.Name, dispute.PaymentId,
            dispute.Environment, dispute.ProviderKey, dispute.ProviderDisputeId,
            dispute.Currency, dispute.DisputedAmount, dispute.ChargebackFeeAmount,
            dispute.Status, dispute.Reason, dispute.AdminNotes,
            dispute.OpenedAtUtc, dispute.ResolvedAtUtc, dispute.ConcurrencyStamp);
    }
}
