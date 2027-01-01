using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag;

public sealed record UpdateGlobalFeatureFlagCommand(
    string FeatureKey,
    bool IsEnabled,
    FeatureRestrictionMode RestrictionMode,
    string? Reason,
    DateTime? ExpiresAt = null,
    string? ExpectedConcurrencyStamp = null
) : IRequest;

public sealed class UpdateGlobalFeatureFlagValidator : AbstractValidator<UpdateGlobalFeatureFlagCommand>
{
    public UpdateGlobalFeatureFlagValidator()
    {
        RuleFor(x => x.FeatureKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.RestrictionMode).IsInEnum();
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("A reason is required when restricting or disabling a feature.")
            .MaximumLength(500)
            .When(x => !x.IsEnabled || x.RestrictionMode != FeatureRestrictionMode.None);

        RuleFor(x => x.Reason)
            .MaximumLength(500)
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));

        RuleFor(x => x.ExpiresAt)
            .Must(d => !d.HasValue || d.Value > DateTime.UtcNow)
            .WithMessage("Expiration timestamp must be in the future.");
    }
}

public sealed class UpdateGlobalFeatureFlagCommandHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureCacheService cacheService,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateGlobalFeatureFlagCommand>
{
    public async Task Handle(UpdateGlobalFeatureFlagCommand request, CancellationToken ct)
    {
        var def = registry.FindByKey(request.FeatureKey)
            ?? throw AppException.NotFound($"Feature '{request.FeatureKey}' was not found.");

        if (!def.IsOperationallyUsable)
        {
            throw AppException.Conflict($"Feature '{def.Key}' has lifecycle '{def.LifecycleStatus}' and cannot be globally enabled or restricted.");
        }

        var normalizedEnabled = request.RestrictionMode == FeatureRestrictionMode.FullDisable ? false : request.IsEnabled;
        var normalizedMode = !normalizedEnabled && request.RestrictionMode == FeatureRestrictionMode.None
            ? FeatureRestrictionMode.FullDisable
            : request.RestrictionMode;

        if (normalizedMode == FeatureRestrictionMode.Restricted && !def.SupportsRestrictedMode)
        {
            throw AppException.Conflict($"Feature '{def.Key}' does not support Restricted mode. Use FullDisable instead.");
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var existing = await context.GlobalFeatureFlags
                .FirstOrDefaultAsync(f => f.FeatureKey == def.Key, ct);

            if (existing is not null && !string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
                !string.Equals(existing.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict("This global feature flag was updated by another administrator. Please refresh and try again.");
            }

            var prevValues = existing is null
                ? new Dictionary<string, object?>
                {
                    ["isEnabled"] = def.DefaultGlobalEnabled,
                    ["restrictionMode"] = (def.DefaultGlobalEnabled ? FeatureRestrictionMode.None : FeatureRestrictionMode.FullDisable).ToString(),
                    ["expiresAt"] = null
                }
                : new Dictionary<string, object?> { ["isEnabled"] = existing.IsEnabled, ["restrictionMode"] = existing.RestrictionMode.ToString(), ["expiresAt"] = existing.ExpiresAt };

            var now = DateTime.UtcNow;
            var actorId = currentUserService.UserId;

            if (existing is null)
            {
                existing = GlobalFeatureFlag.Create(
                    def.Key, normalizedEnabled, normalizedMode, request.Reason, request.ExpiresAt, actorId, now);
                context.GlobalFeatureFlags.Add(existing);
            }
            else
            {
                existing.Update(normalizedEnabled, normalizedMode, request.Reason, request.ExpiresAt, actorId, now);
            }

            await context.SaveChangesAsync(ct);
            await cacheService.BumpGlobalVersionAsync(ct);

            var isRestoring = normalizedEnabled && normalizedMode == FeatureRestrictionMode.None;
            var eventKey = isRestoring
                ? HistoryEventKeys.FeatureGlobalRestored
                : HistoryEventKeys.FeatureGlobalRestricted;

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: isRestoring ? "Feature.GlobalRestored" : "Feature.GlobalRestricted",
                EntityType: "GlobalFeatureFlag",
                EntityId: def.Key,
                EventKey: eventKey,
                ActionKey: isRestoring ? HistoryActionKeys.Activate : HistoryActionKeys.Deactivate,
                ModuleKey: HistoryModuleKeys.Features,
                ResourceNameSnapshot: def.Key,
                Scope: HistoryScope.Platform,
                PreviousValues: prevValues,
                NewValues: new Dictionary<string, object?>
                {
                    ["isEnabled"] = normalizedEnabled,
                    ["restrictionMode"] = normalizedMode.ToString(),
                    ["expiresAt"] = request.ExpiresAt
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
