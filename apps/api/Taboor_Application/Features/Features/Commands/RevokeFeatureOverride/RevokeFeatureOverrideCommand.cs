using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Commands.RevokeFeatureOverride;

public sealed record RevokeFeatureOverrideCommand(
    Guid Id,
    string Reason,
    string? ExpectedConcurrencyStamp = null
) : IRequest;

public sealed class RevokeFeatureOverrideValidator : AbstractValidator<RevokeFeatureOverrideCommand>
{
    public RevokeFeatureOverrideValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class RevokeFeatureOverrideCommandHandler(
    IApplicationDbContext context,
    IFeatureCacheService cacheService,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<RevokeFeatureOverrideCommand>
{
    public async Task Handle(RevokeFeatureOverrideCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var entity = await context.FeatureOverrides
                .Include(o => o.Tenant)
                .Include(o => o.Branch)
                .FirstOrDefaultAsync(o => o.Id == request.Id, ct)
                ?? throw AppException.NotFound($"Feature override with ID ({request.Id}) was not found.");

            await TenantMembershipRules.LockTenantAsync(context, entity.TenantId, ct);

            if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
                !string.Equals(entity.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict("This feature override was updated by another administrator. Please refresh and try again.");
            }

            if (!entity.IsActive)
            {
                throw AppException.Conflict("This feature override is already inactive.");
            }

            var prev = new Dictionary<string, object?>
            {
                ["isActive"] = entity.IsActive,
                ["overrideState"] = entity.State.ToString(),
                ["restrictionMode"] = entity.RestrictionMode.ToString()
            };
            entity.Revoke(request.Reason, currentUserService.UserId, DateTime.UtcNow);
            await context.SaveChangesAsync(ct);

            await cacheService.BumpTenantVersionAsync(entity.TenantId, ct);

            var eventKey = entity.Scope == FeatureOverrideScope.Branch
                ? HistoryEventKeys.BranchFeatureOverrideRevoked
                : HistoryEventKeys.TenantFeatureOverrideRevoked;

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Feature.OverrideRevoked",
                EntityType: "FeatureOverride",
                EntityId: entity.Id.ToString(),
                EventKey: eventKey,
                ActionKey: HistoryActionKeys.Delete,
                ModuleKey: HistoryModuleKeys.Features,
                ResourceNameSnapshot: entity.Branch is not null
                    ? $"{entity.Tenant.Name} / {entity.Branch.Name} ({entity.FeatureKey})"
                    : $"{entity.Tenant.Name} ({entity.FeatureKey})",
                Scope: HistoryScope.Platform,
                TenantId: entity.TenantId,
                BranchId: entity.BranchId,
                PreviousValues: prev,
                NewValues: new Dictionary<string, object?>
                {
                    ["isActive"] = false,
                    ["revokedAt"] = entity.RevokedAt
                },
                Reason: request.Reason), ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
