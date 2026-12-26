using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.PlatformDashboard.Common;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardActivity;

public sealed record GetPlatformDashboardActivityQuery(
    int Limit = 5,
    string? Environment = null) : IRequest<PlatformDashboardActivityDto>;

public sealed class GetPlatformDashboardActivityValidator : AbstractValidator<GetPlatformDashboardActivityQuery>
{
    public GetPlatformDashboardActivityValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, 5)
            .WithMessage("Limit must be between 1 and 5.");

        RuleFor(x => x.Environment)
            .Must(e => string.IsNullOrWhiteSpace(e) ||
                (Enum.TryParse<BillingEnvironment>(e.Trim(), true, out var env) && Enum.IsDefined(env)))
            .WithMessage("Environment must be either Live or Test.");
    }
}

public sealed class GetPlatformDashboardActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IBillingSettingsService billingSettingsService,
    IHistoryEventRegistry historyEventRegistry,
    IHistoryLocalizer? historyLocalizer = null)
    : IRequestHandler<GetPlatformDashboardActivityQuery, PlatformDashboardActivityDto>
{
    public async Task<PlatformDashboardActivityDto> Handle(GetPlatformDashboardActivityQuery request, CancellationToken ct)
    {
        if (!PlatformDashboardHelpers.TryComputeEffectiveUserId(currentUser, out var userId))
            throw AppException.Unauthorized("Authentication is required.");

        var permissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);
        if (!permissions.Contains(Permissions.Dashboard.View))
            throw AppException.Forbidden("You do not have permission to view the platform dashboard.");

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = PlatformDashboardHelpers.ParseEnvironment(request.Environment, settings.ActiveEnvironment);
        var targetEnvName = env.ToString();
        var limit = Math.Clamp(request.Limit, 1, 5);
        var utcNow = DateTime.UtcNow;

        // Double-gate: require Platform.History.View AND underlying event module View permission
        if (!permissions.Contains(Permissions.History.View))
        {
            return new PlatformDashboardActivityDto(
                utcNow,
                targetEnvName,
                new DashboardWidgetEnvelope<IReadOnlyList<DashboardActivityItemDto>>(
                    DashboardWidgetStates.Unavailable,
                    null,
                    DashboardReasonCodes.Forbidden,
                    utcNow));
        }

        try
        {
            // Bounded keyset-paginated scanning of non-view platform events (up to 10 batches x 50 = 500 rows)
            // so older eligible events are not hidden behind 50+ ineligible/other-environment events.
            // MetadataJson/NewValuesJson are inspected strictly in-memory for Billing environment isolation
            // and are NEVER serialized or returned in DTOs (nor is ActorEmailSnapshot).
            const int batchSize = 50;
            const int maxBatches = 10;
            var authorizedItems = new List<DashboardActivityItemDto>(limit);
            DateTime? cursorCreatedAt = null;
            Guid? cursorId = null;

            for (var batch = 0; batch < maxBatches && authorizedItems.Count < limit; batch++)
            {
                var query = context.AuditLogs
                    .AsNoTracking()
                    .Where(a => a.Scope == HistoryScope.Platform && a.ActionKey != HistoryActionKeys.View);

                if (cursorCreatedAt.HasValue && cursorId.HasValue)
                {
                    var lastCreatedAt = cursorCreatedAt.Value;
                    var lastId = cursorId.Value;
                    query = query.Where(a =>
                        a.CreatedAt < lastCreatedAt ||
                        (a.CreatedAt == lastCreatedAt && a.Id.CompareTo(lastId) < 0));
                }

                var candidates = await query
                    .OrderByDescending(a => a.CreatedAt)
                    .ThenByDescending(a => a.Id)
                    .Take(batchSize)
                    .Select(a => new
                    {
                        a.Id,
                        a.EventKey,
                        a.Action,
                        a.ActionKey,
                        a.ModuleKey,
                        a.ActorNameSnapshot,
                        a.ResourceNameSnapshot,
                        a.Outcome,
                        a.CreatedAt,
                        a.MetadataJson,
                        a.NewValuesJson
                    })
                    .ToListAsync(ct);

                if (candidates.Count == 0)
                {
                    break;
                }

                foreach (var row in candidates)
                {
                    var def = historyEventRegistry.Resolve(row.EventKey, row.Action);
                    if (def is null) continue;
                    if (def.IsViewEvent) continue;
                    if (!string.IsNullOrWhiteSpace(def.RequiredPermission) &&
                        !permissions.Contains(def.RequiredPermission))
                    {
                        continue;
                    }

                    // Strict fail-closed Live/Test isolation for Billing-module events.
                    // Global non-Billing platform events are always preserved with EnvironmentScope = "Global".
                    string environmentScope;
                    if (string.Equals(def.ModuleKey, HistoryModuleKeys.Billing, StringComparison.OrdinalIgnoreCase))
                    {
                        var eventEnv = ResolveBillingEnvironment(row.MetadataJson, row.NewValuesJson);
                        if (eventEnv is null || !string.Equals(eventEnv, targetEnvName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        environmentScope = targetEnvName;
                    }
                    else
                    {
                        environmentScope = "Global";
                    }

                    var title = historyLocalizer is not null
                        ? historyLocalizer.GetEventTitle(def.EventKey, row.Action)
                        : (!string.IsNullOrWhiteSpace(row.EventKey) ? row.EventKey : row.Action);

                    authorizedItems.Add(new DashboardActivityItemDto(
                        Id: row.Id,
                        EventKey: def.EventKey,
                        ActionKey: def.ActionKey,
                        ModuleKey: def.ModuleKey,
                        Title: title,
                        ActorName: row.ActorNameSnapshot,
                        ResourceName: row.ResourceNameSnapshot,
                        Outcome: row.Outcome,
                        CreatedAtUtc: row.CreatedAt,
                        EnvironmentScope: environmentScope));

                    if (authorizedItems.Count >= limit) break;
                }

                if (candidates.Count < batchSize)
                {
                    break;
                }

                var last = candidates[^1];
                cursorCreatedAt = last.CreatedAt;
                cursorId = last.Id;
            }

            return new PlatformDashboardActivityDto(
                utcNow,
                targetEnvName,
                new DashboardWidgetEnvelope<IReadOnlyList<DashboardActivityItemDto>>(
                    authorizedItems.Count == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    authorizedItems,
                    DataAsOfUtc: utcNow));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return new PlatformDashboardActivityDto(
                utcNow,
                targetEnvName,
                new DashboardWidgetEnvelope<IReadOnlyList<DashboardActivityItemDto>>(
                    DashboardWidgetStates.Error,
                    null,
                    DashboardReasonCodes.SourceError,
                    utcNow));
        }
    }

    /// <summary>
    /// Extracts Billing environment fail-closed across both MetadataJson and NewValuesJson.
    /// Inspects every recognized "Environment" property occurrence (including duplicate keys).
    /// Returns null if missing, malformed, invalid, or contradictory (e.g., both Live and Test).
    /// </summary>
    public static string? ResolveBillingEnvironment(string? metadataJson, string? newValuesJson)
    {
        var validEnvs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasInvalid = false;

        if (!CollectEnvironments(metadataJson, validEnvs, ref hasInvalid)
            || !CollectEnvironments(newValuesJson, validEnvs, ref hasInvalid))
        {
            return null;
        }

        if (hasInvalid || validEnvs.Count != 1)
        {
            return null;
        }

        return validEnvs.First();
    }

    private static bool CollectEnvironments(string? json, HashSet<string> validEnvs, ref bool hasInvalid)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                hasInvalid = true;
                return false;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!string.Equals(prop.Name, "Environment", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var val = prop.Value.GetString()?.Trim();
                    if (Enum.TryParse<BillingEnvironment>(val, ignoreCase: true, out var parsed)
                        && Enum.IsDefined(parsed))
                    {
                        validEnvs.Add(parsed.ToString());
                    }
                    else
                    {
                        hasInvalid = true;
                    }
                }
                else if (prop.Value.ValueKind == JsonValueKind.Number
                    && prop.Value.TryGetInt32(out var num)
                    && Enum.IsDefined(typeof(BillingEnvironment), num))
                {
                    validEnvs.Add(((BillingEnvironment)num).ToString());
                }
                else
                {
                    hasInvalid = true;
                }
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
