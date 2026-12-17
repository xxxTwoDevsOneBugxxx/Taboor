using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Reconciliation.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.Reconciliation.Commands.ResolveReconciliationDiscrepancy;

public sealed record ResolveReconciliationDiscrepancyCommand(
    Guid DiscrepancyId,
    bool Dismiss,
    string ResolutionNotes) : IRequest<ReconciliationDiscrepancyDto>;

public sealed class ResolveReconciliationDiscrepancyValidator : AbstractValidator<ResolveReconciliationDiscrepancyCommand>
{
    public ResolveReconciliationDiscrepancyValidator()
    {
        RuleFor(x => x.DiscrepancyId).NotEmpty();
        RuleFor(x => x.ResolutionNotes).NotEmpty().MinimumLength(5).MaximumLength(1000);
    }
}

public sealed class ResolveReconciliationDiscrepancyCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ResolveReconciliationDiscrepancyCommand, ReconciliationDiscrepancyDto>
{
    public async Task<ReconciliationDiscrepancyDto> Handle(
        ResolveReconciliationDiscrepancyCommand request,
        CancellationToken ct)
    {
        var item = await context.ReconciliationDiscrepancies
            .FirstOrDefaultAsync(d => d.Id == request.DiscrepancyId, ct)
            ?? throw AppException.NotFound("Reconciliation discrepancy was not found.");

        item.Resolve(request.Dismiss, request.ResolutionNotes, currentUserService.UserId);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingReconciliationDiscrepancyResolved,
                EntityType: "ReconciliationDiscrepancy",
                EntityId: item.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Status"] = item.Status.ToString(),
                    ["ResolutionNotes"] = item.ResolutionNotes
                },
                EventKey: HistoryEventKeys.BillingReconciliationDiscrepancyResolved,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: item.DiscrepancyType.ToString(),
                Scope: HistoryScope.Platform,
                TenantId: item.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new ReconciliationDiscrepancyDto(
            item.Id, item.TenantId, item.PaymentId, item.Environment, item.ProviderKey,
            item.ExternalTransactionId, item.DiscrepancyType, item.Status, item.ExpectedAmount,
            item.ObservedAmount, item.Currency, item.Summary, item.ResolutionNotes,
            item.CreatedAtUtc, item.ResolvedAtUtc);
    }
}
