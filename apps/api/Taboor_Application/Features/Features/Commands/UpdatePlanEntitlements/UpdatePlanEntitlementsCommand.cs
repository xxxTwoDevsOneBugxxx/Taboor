using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Queries.GetPlanEntitlements;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Commands.UpdatePlanEntitlements;

public sealed record UpdatePlanEntitlementsCommand(
    int PlanId,
    IReadOnlyList<string> FeatureKeys,
    string? ExpectedConcurrencyStamp = null
) : IRequest<PlanEntitlementsDto>;

public sealed class UpdatePlanEntitlementsValidator : AbstractValidator<UpdatePlanEntitlementsCommand>
{
    public UpdatePlanEntitlementsValidator()
    {
        RuleFor(x => x.PlanId).GreaterThan(0);
        RuleFor(x => x.FeatureKeys).NotNull();
    }
}

public sealed class UpdatePlanEntitlementsCommandHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<UpdatePlanEntitlementsCommand, PlanEntitlementsDto>
{
    public async Task<PlanEntitlementsDto> Handle(UpdatePlanEntitlementsCommand request, CancellationToken ct)
    {
        var normalizedKeys = request.FeatureKeys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => registry.FindByKey(k)?.Key ?? k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var validationErrors = registry.ValidatePlanEntitlements(normalizedKeys);
        if (validationErrors.Count > 0)
        {
            throw AppException.Conflict(string.Join(" ", validationErrors));
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await context.Plans
                .Where(p => p.Id == request.PlanId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

            var plan = await context.Plans
                .FirstOrDefaultAsync(p => p.Id == request.PlanId, ct)
                ?? throw AppException.NotFound($"Plan with ID ({request.PlanId}) was not found.");

            if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
                !string.Equals(plan.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict("This plan was updated by another administrator. Please refresh and try again.");
            }

            var existing = await context.PlanFeatureEntitlements
                .Where(e => e.PlanId == request.PlanId)
                .ToListAsync(ct);

            var previousKeys = existing
                .Select(e => e.FeatureKey)
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!previousKeys.SequenceEqual(normalizedKeys, StringComparer.OrdinalIgnoreCase))
            {
                var now = DateTime.UtcNow;
                var actorId = currentUserService.UserId;

                context.PlanFeatureEntitlements.RemoveRange(existing);
                await context.SaveChangesAsync(ct);

                foreach (var key in normalizedKeys)
                {
                    context.PlanFeatureEntitlements.Add(
                        PlanFeatureEntitlement.Create(request.PlanId, key, actorId, now));
                }

                await context.SaveChangesAsync(ct);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Feature.PlanEntitlementsUpdated",
                    EntityType: "Plan",
                    EntityId: plan.Id.ToString(),
                    EventKey: HistoryEventKeys.PlanEntitlementsUpdated,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Features,
                    ResourceNameSnapshot: plan.Name,
                    Scope: HistoryScope.Platform,
                    PreviousValues: new Dictionary<string, object?> { ["entitlements"] = previousKeys },
                    NewValues: new Dictionary<string, object?> { ["entitlements"] = normalizedKeys }), ct: ct);
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }

        return await sender.Send(new GetPlanEntitlementsQuery(request.PlanId), ct);
    }
}
