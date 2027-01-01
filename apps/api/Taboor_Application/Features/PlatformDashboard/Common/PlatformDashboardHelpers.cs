using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.PlatformDashboard.Common;

public static class PlatformDashboardHelpers
{
    public static readonly IReadOnlySet<ReportPeriodPreset> AllowedPeriods = new HashSet<ReportPeriodPreset>
    {
        ReportPeriodPreset.Last7Days,
        ReportPeriodPreset.Last30Days,
        ReportPeriodPreset.Last90Days
    };

    public static ReportPeriodPreset ParsePeriod(string? period)
    {
        if (string.IsNullOrWhiteSpace(period))
            return ReportPeriodPreset.Last30Days;

        if (Enum.TryParse<ReportPeriodPreset>(period.Trim(), ignoreCase: true, out var parsed)
            && AllowedPeriods.Contains(parsed))
        {
            return parsed;
        }

        throw AppException.Validation("Period must be one of: Last7Days, Last30Days, Last90Days.");
    }

    public static bool IsTestEnvironment(string? environment)
        => !string.IsNullOrWhiteSpace(environment)
            && Enum.TryParse<BillingEnvironment>(environment.Trim(), ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed)
            && parsed == BillingEnvironment.Test;

    public static BillingEnvironment ParseEnvironment(string? environment, BillingEnvironment defaultEnvironment)
    {
        if (string.IsNullOrWhiteSpace(environment))
            return defaultEnvironment;

        if (Enum.TryParse<BillingEnvironment>(environment.Trim(), ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        throw AppException.Validation("Environment must be either Live or Test.");
    }

    private static readonly HashSet<string> KnownIso4217Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        "AED", "ARS", "AUD", "BHD", "BRL", "CAD", "CHF", "CLP", "CNY", "COP",
        "CZK", "DKK", "DZD", "EGP", "EUR", "GBP", "HKD", "HUF", "IDR", "ILS",
        "INR", "IQD", "JOD", "JPY", "KES", "KRW", "KWD", "LBP", "LYD", "MAD",
        "MXN", "MYR", "NGN", "NOK", "NZD", "OMR", "PEN", "PHP", "PKR", "PLN",
        "QAR", "RON", "RUB", "SAR", "SDG", "SEK", "SGD", "SYP", "THB", "TND",
        "TRY", "TWD", "TZS", "UAH", "UGX", "USD", "UYU", "VND", "YER", "ZAR"
    };

    public static (string Currency, bool IsSupported) ResolveCurrency(
        string? requestedCurrency,
        BillingSettingsSnapshot settings)
    {
        var raw = string.IsNullOrWhiteSpace(requestedCurrency)
            ? settings.DefaultCurrency
            : requestedCurrency.Trim().ToUpperInvariant();

        if (raw.Length != 3 || !raw.All(char.IsLetter))
        {
            throw AppException.Validation("Currency must be a valid 3-letter ISO-4217 code.");
        }

        if (!KnownIso4217Codes.Contains(raw))
        {
            return (raw, false);
        }

        var supported = settings.SupportedCurrencies.Count == 0
            ? string.Equals(raw, settings.DefaultCurrency, StringComparison.OrdinalIgnoreCase)
            : settings.SupportedCurrencies.Any(c => string.Equals(c, raw, StringComparison.OrdinalIgnoreCase));

        return (raw, supported);
    }

    public static PlatformDashboardDateRangeDto ToDateRangeDto(ResolvedReportPeriod resolved)
    {
        var fromUtc = resolved.StartUtc ?? resolved.EndUtc.AddDays(-30);
        var startDate = resolved.StartDateCairo ?? resolved.EndDateCairo.AddDays(-29);
        return new PlatformDashboardDateRangeDto(
            Preset: resolved.Preset.ToString(),
            StartDate: startDate,
            EndDate: resolved.EndDateCairo,
            FromUtc: fromUtc,
            ToUtc: resolved.EndUtc,
            TimeZoneId: resolved.TimeZoneId);
    }

    public static Task<bool> IsLiveGatewayAvailableAsync(IApplicationDbContext context, CancellationToken ct)
        => context.PaymentGateways
            .AsNoTracking()
            .AnyAsync(g => g.Environment == BillingEnvironment.Live && g.IsEnabled, ct);

    /// <summary>
    /// Isolates gateway availability lookup failures so non-Billing widgets continue functioning.
    /// Always propagates request cancellation.
    /// </summary>
    public static async Task<(bool IsAvailable, bool CheckFailed)> TryCheckLiveGatewayAvailabilityAsync(
        IApplicationDbContext context,
        CancellationToken ct)
    {
        try
        {
            var available = await IsLiveGatewayAvailableAsync(context, ct);
            return (available, false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return (false, true);
        }
    }

    /// <summary>
    /// Fail-closed audit persistence for authorized Test Preview financial sections.
    /// Requires a non-empty caller-supplied <paramref name="interactionId"/>; never generates a fallback ID.
    /// When <see cref="IAuditLogService.WriteViewIfAbsentAsync"/> reports deduplication (returns false),
    /// verifies that the persisted record actually belongs to <see cref="HistoryEventKeys.DashboardTestPreviewAccessed"/>,
    /// the expected actor, and the expected interaction ID before authorizing financial reads.
    /// Never logs API keys, credentials, payment tokens, card data, or HMAC secrets.
    /// </summary>
    public static async Task<bool> TryRecordTestPreviewAuditAsync(
        IAuditLogService auditLogService,
        string userId,
        string section,
        string? interactionId,
        string previousEnvironment,
        CancellationToken ct,
        IApplicationDbContext? context = null)
    {
        if (string.IsNullOrWhiteSpace(interactionId))
        {
            return false;
        }

        var effectiveInteractionId = interactionId.Trim();

        var entry = new AuditLogEntry(
            Action: HistoryEventKeys.DashboardTestPreviewAccessed,
            EntityType: "PlatformDashboard",
            EntityId: section,
            Metadata: new Dictionary<string, object?>
            {
                ["previousEnvironment"] = previousEnvironment,
                ["selectedEnvironment"] = nameof(BillingEnvironment.Test),
                ["section"] = section,
                ["timestampUtc"] = DateTime.UtcNow
            },
            Outcome: "Success",
            ActorUserIdOverride: userId,
            EventKey: HistoryEventKeys.DashboardTestPreviewAccessed,
            ActionKey: HistoryActionKeys.View,
            ModuleKey: HistoryModuleKeys.Billing,
            ResourceNameSnapshot: $"Platform Dashboard ({section})",
            Scope: HistoryScope.Platform,
            TenantId: null,
            InteractionId: effectiveInteractionId);

        try
        {
            var inserted = await auditLogService.WriteViewIfAbsentAsync(entry, ct);
            if (inserted)
            {
                return true;
            }

            // Deduplicated path: fail closed unless we can verify the existing record matches
            // the expected event key, actor, interaction ID, view action, and platform billing scope.
            if (context is null)
            {
                return false;
            }

            var existing = await context.AuditLogs
                .AsNoTracking()
                .Where(a => a.ActorUserId == userId
                    && a.InteractionId == effectiveInteractionId
                    && a.ActionKey == HistoryActionKeys.View)
                .Select(a => new
                {
                    a.EventKey,
                    a.Action,
                    a.ActorUserId,
                    a.InteractionId,
                    a.ActionKey,
                    a.Scope,
                    a.ModuleKey
                })
                .FirstOrDefaultAsync(ct);

            if (existing is null)
            {
                return false;
            }

            return string.Equals(existing.EventKey, HistoryEventKeys.DashboardTestPreviewAccessed, StringComparison.OrdinalIgnoreCase)
                && string.Equals(existing.ActorUserId, userId, StringComparison.Ordinal)
                && string.Equals(existing.InteractionId, effectiveInteractionId, StringComparison.Ordinal)
                && string.Equals(existing.ActionKey, HistoryActionKeys.View, StringComparison.OrdinalIgnoreCase)
                && existing.Scope == HistoryScope.Platform
                && string.Equals(existing.ModuleKey, HistoryModuleKeys.Billing, StringComparison.OrdinalIgnoreCase);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryComputeEffectiveUserId(ICurrentUserService currentUser, out string userId)
    {
        userId = currentUser.UserId?.Trim() ?? string.Empty;
        return !string.IsNullOrEmpty(userId);
    }
}
