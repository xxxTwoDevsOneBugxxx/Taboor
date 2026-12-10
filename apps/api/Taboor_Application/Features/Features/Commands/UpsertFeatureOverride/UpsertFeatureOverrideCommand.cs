using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Commands.UpsertFeatureOverride;

public sealed record UpsertFeatureOverrideCommand(
    Guid? Id,
    string FeatureKey,
    FeatureOverrideScope Scope,
    Guid TenantId,
    Guid? BranchId,
    FeatureOverrideState State,
    FeatureRestrictionMode RestrictionMode,
    string Reason,
    DateTime? ExpiresAt = null,
    string? ExpectedConcurrencyStamp = null
) : IRequest<Guid>;

public sealed class UpsertFeatureOverrideValidator : AbstractValidator<UpsertFeatureOverrideCommand>
{
    public UpsertFeatureOverrideValidator()
    {
        RuleFor(x => x.FeatureKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Scope).IsInEnum();
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.State)
            .Must(s => s is FeatureOverrideState.Enabled or FeatureOverrideState.Disabled)
            .WithMessage("Override state must be Enabled or Disabled.");
        RuleFor(x => x.RestrictionMode).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.BranchId)
            .NotEmpty().WithMessage("Branch ID is required for branch-scoped overrides.")
            .When(x => x.Scope == FeatureOverrideScope.Branch);
        RuleFor(x => x.BranchId)
            .Null().WithMessage("Branch ID must be null for tenant-scoped overrides.")
            .When(x => x.Scope == FeatureOverrideScope.Tenant);
        RuleFor(x => x.ExpiresAt)
            .Must(d => !d.HasValue || d.Value > DateTime.UtcNow)
            .WithMessage("Expiration timestamp must be in the future.");
    }
}

public sealed class UpsertFeatureOverrideCommandHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureResolutionService resolutionService,
    IFeatureCacheService cacheService,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpsertFeatureOverrideCommand, Guid>
{
    public async Task<Guid> Handle(UpsertFeatureOverrideCommand request, CancellationToken ct)
    {
        var def = registry.FindByKey(request.FeatureKey)
            ?? throw AppException.NotFound($"Feature '{request.FeatureKey}' was not found.");

        if (request.Scope == FeatureOverrideScope.Tenant && !def.SupportsTenantOverride)
        {
            throw AppException.Conflict($"Feature '{def.Key}' does not support tenant overrides.");
        }

        if (request.Scope == FeatureOverrideScope.Branch && !def.SupportsBranchOverride)
        {
            throw AppException.Conflict($"Feature '{def.Key}' does not support branch overrides.");
        }

        if (request.State == FeatureOverrideState.Enabled && !def.IsOperationallyUsable)
        {
            throw AppException.Conflict($"Feature '{def.Key}' has lifecycle '{def.LifecycleStatus}' and cannot receive enabling overrides.");
        }

        if (request.State == FeatureOverrideState.Disabled &&
            request.RestrictionMode == FeatureRestrictionMode.Restricted &&
            !def.SupportsRestrictedMode)
        {
            throw AppException.Conflict($"Feature '{def.Key}' does not support Restricted mode. Use FullDisable instead.");
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var tenant = await context.Tenants
                .AsNoTracking()
                .Where(t => t.Id == request.TenantId)
                .Select(t => new { t.Id, t.Name, t.IsDeleted })
                .FirstOrDefaultAsync(ct)
                ?? throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");

            if (tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot configure feature overrides for a deleted company.");
            }

            string? branchName = null;
            if (request.Scope == FeatureOverrideScope.Branch)
            {
                var branch = await context.Branches
                    .AsNoTracking()
                    .Where(b => b.Id == request.BranchId!.Value && b.TenantId == request.TenantId)
                    .Select(b => new { b.Id, b.Name })
                    .FirstOrDefaultAsync(ct)
                    ?? throw AppException.NotFound("Branch not found for the specified tenant.");

                branchName = branch.Name;
            }

            // Validate prerequisite dependencies when granting an enabling override
            if (request.State == FeatureOverrideState.Enabled && def.Dependencies.Count > 0)
            {
                foreach (var depKey in def.Dependencies)
                {
                    var depResolution = await resolutionService.ResolveAsync(depKey, request.TenantId, request.BranchId, ct);
                    if (depResolution.EffectiveAccessMode is FeatureAccessMode.Unavailable or FeatureAccessMode.FullDisable)
                    {
                        throw AppException.Conflict(
                            $"Cannot enable '{def.Key}' because prerequisite '{depKey}' is currently unavailable ({depResolution.ReasonCode}).");
                    }
                }
            }

            var now = DateTime.UtcNow;
            var actorId = currentUserService.UserId;
            FeatureOverride? entity = null;
            var isUpdate = false;

            if (request.Id.HasValue)
            {
                entity = await context.FeatureOverrides
                    .FirstOrDefaultAsync(o => o.Id == request.Id.Value, ct)
                    ?? throw AppException.NotFound($"Feature override with ID ({request.Id.Value}) was not found.");

                if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
                    !string.Equals(entity.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
                {
                    throw AppException.Conflict("This feature override was updated by another administrator. Please refresh and try again.");
                }

                isUpdate = true;
            }
            else
            {
                // Check for existing active override for the same (FeatureKey, Scope, TenantId, BranchId)
                var activeExisting = await context.FeatureOverrides
                    .FirstOrDefaultAsync(o =>
                        o.FeatureKey == def.Key &&
                        o.Scope == request.Scope &&
                        o.TenantId == request.TenantId &&
                        o.BranchId == request.BranchId &&
                        o.IsActive, ct);

                if (activeExisting is not null)
                {
                    if (activeExisting.ExpiresAt.HasValue && activeExisting.ExpiresAt.Value <= now)
                    {
                        // Retire expired record before creating new one
                        activeExisting.MarkExpired(now);
                        await context.SaveChangesAsync(ct);
                    }
                    else
                    {
                        throw AppException.Conflict("An active override already exists for this feature and target. Edit or revoke the existing override.");
                    }
                }
            }

            Dictionary<string, object?>? prevValues = null;
            if (isUpdate && entity is not null)
            {
                prevValues = new Dictionary<string, object?>
                {
                    ["overrideState"] = entity.State.ToString(),
                    ["restrictionMode"] = entity.RestrictionMode.ToString(),
                    ["expiresAt"] = entity.ExpiresAt,
                    ["reason"] = entity.Reason
                };
                entity.Update(request.State, request.RestrictionMode, request.Reason, request.ExpiresAt, actorId, now);
            }
            else
            {
                entity = FeatureOverride.Create(
                    def.Key,
                    request.Scope,
                    request.TenantId,
                    request.BranchId,
                    request.State,
                    request.RestrictionMode,
                    request.Reason,
                    request.ExpiresAt,
                    actorId,
                    now);
                context.FeatureOverrides.Add(entity);
            }

            await context.SaveChangesAsync(ct);
            await cacheService.BumpTenantVersionAsync(request.TenantId, ct);

            var eventKey = request.Scope == FeatureOverrideScope.Branch
                ? (isUpdate ? HistoryEventKeys.BranchFeatureOverrideUpdated : HistoryEventKeys.BranchFeatureOverrideCreated)
                : (isUpdate ? HistoryEventKeys.TenantFeatureOverrideUpdated : HistoryEventKeys.TenantFeatureOverrideCreated);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: isUpdate ? "Feature.OverrideUpdated" : "Feature.OverrideCreated",
                EntityType: "FeatureOverride",
                EntityId: entity.Id.ToString(),
                EventKey: eventKey,
                ActionKey: isUpdate ? HistoryActionKeys.Update : HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Features,
                ResourceNameSnapshot: branchName is not null ? $"{tenant.Name} / {branchName} ({def.Key})" : $"{tenant.Name} ({def.Key})",
                Scope: HistoryScope.Platform,
                TenantId: request.TenantId,
                BranchId: request.BranchId,
                PreviousValues: prevValues,
                NewValues: new Dictionary<string, object?>
                {
                    ["featureKey"] = def.Key,
                    ["scope"] = request.Scope.ToString(),
                    ["overrideState"] = entity.State.ToString(),
                    ["restrictionMode"] = entity.RestrictionMode.ToString(),
                    ["expiresAt"] = entity.ExpiresAt
                },
                Reason: request.Reason), ct: ct);

            await transaction.CommitAsync(ct);
            return entity.Id;
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
