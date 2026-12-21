using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing;

public sealed class BillingSettingsService(
    IApplicationDbContext context,
    IMemoryCache memoryCache) : IBillingSettingsService
{
    private const int MaxConsistencyAttempts = 3;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private static readonly ConditionalWeakTable<IMemoryCache, CacheVersionBox> VersionBoxes = new();

    internal Func<Task>? OnBeforePostLoadRevalidationAsync { get; set; }
    internal Func<Task>? OnBeforeIncrementVersionAsync { get; set; }

    private sealed class CacheVersionBox
    {
        public long Version;
    }

    private CacheVersionBox GetVersionBox()
        => VersionBoxes.GetValue(memoryCache, static _ => new CacheVersionBox());

    public async Task<BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default)
    {
        var box = GetVersionBox();

        for (var attempt = 0; attempt < MaxConsistencyAttempts; attempt++)
        {
            var dbVersion = await GetAuthoritativeVersionAsync(ct);
            var localVersion = Interlocked.Read(ref box.Version);
            var cacheKey = $"billing-settings:v{dbVersion}:l{localVersion}";

            if (memoryCache.TryGetValue(cacheKey, out BillingSettingsSnapshot? cached) && cached is not null)
            {
                return cached;
            }

            var snapshot = await LoadAuthoritativeAsync(ct);

            if (OnBeforePostLoadRevalidationAsync is not null)
            {
                await OnBeforePostLoadRevalidationAsync();
            }

            var postDbVersion = await GetAuthoritativeVersionAsync(ct);
            var postLocalVersion = Interlocked.Read(ref box.Version);
            if (postDbVersion == dbVersion && postLocalVersion == localVersion)
            {
                memoryCache.Set(cacheKey, snapshot, CacheDuration);
                return snapshot;
            }
        }

        throw AppException.ServiceUnavailable(
            "Billing settings are temporarily updating due to concurrent modifications. Please retry.",
            "BILLING_SETTINGS_CONTENTION");
    }

    public Task<BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default)
        => LoadAuthoritativeAsync(ct);

    public async Task IncrementVersionAsync(CancellationToken ct = default)
    {
        if (OnBeforeIncrementVersionAsync is not null)
        {
            await OnBeforeIncrementVersionAsync();
        }

        var updated = await context.SystemCacheVersions
            .Where(x => x.CacheKey == SystemCacheVersion.BillingSettingsKey)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Version, x => x.Version + 1)
                .SetProperty(x => x.UpdatedAtUtc, _ => DateTime.UtcNow), ct);

        if (updated == 0)
        {
            throw new InvalidOperationException(
                "Authoritative billing settings version row is missing from SystemCacheVersions.");
        }
    }

    public void InvalidateLocalCache()
    {
        Interlocked.Increment(ref GetVersionBox().Version);
    }

    private async Task<long> GetAuthoritativeVersionAsync(CancellationToken ct)
    {
        var existing = await context.SystemCacheVersions
            .AsNoTracking()
            .Where(x => x.CacheKey == SystemCacheVersion.BillingSettingsKey)
            .Select(x => (long?)x.Version)
            .FirstOrDefaultAsync(ct);

        if (!existing.HasValue)
        {
            throw new InvalidOperationException(
                "Authoritative billing settings version row is missing from SystemCacheVersions.");
        }

        return existing.Value;
    }

    private async Task<BillingSettingsSnapshot> LoadAuthoritativeAsync(CancellationToken ct)
    {
        var entity = await context.BillingSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.SingletonKey == BillingSettings.DefaultSingletonKey, ct);

        if (entity is null)
        {
            entity = await EnsureInitializedAsync(ct);
        }

        var eventConfigs = await EnsureNotificationEventsInitializedAsync(entity.Id, ct);
        return ToSnapshot(entity, eventConfigs);
    }

    private async Task<BillingSettings> EnsureInitializedAsync(CancellationToken ct)
    {
        var created = BillingSettings.CreateDefault();
        context.BillingSettings.Add(created);

        try
        {
            await context.SaveChangesAsync(ct);
            return created;
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            if (context is DbContext dbContext)
            {
                dbContext.Entry(created).State = EntityState.Detached;
            }

            var existing = await context.BillingSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.SingletonKey == BillingSettings.DefaultSingletonKey, ct);

            if (existing is not null)
            {
                return existing;
            }

            throw;
        }
    }

    private async Task<IReadOnlyList<BillingNotificationEventConfig>> EnsureNotificationEventsInitializedAsync(
        Guid billingSettingsId,
        CancellationToken ct)
    {
        var existing = await context.BillingNotificationEventConfigs
            .AsNoTracking()
            .Where(x => x.BillingSettingsId == billingSettingsId)
            .OrderBy(x => x.EventKey)
            .ToListAsync(ct);

        var existingKeys = existing.Select(x => x.EventKey).ToHashSet(StringComparer.Ordinal);
        var missing = BillingNotificationEvents.All
            .Where(def => !existingKeys.Contains(def.EventKey))
            .Select(def => BillingNotificationEventConfig.CreatePending(billingSettingsId, def.EventKey, def.IsMandatory))
            .ToList();

        if (missing.Count == 0)
        {
            return existing;
        }

        context.BillingNotificationEventConfigs.AddRange(missing);
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            if (context is DbContext dbContext)
            {
                foreach (var item in missing)
                {
                    dbContext.Entry(item).State = EntityState.Detached;
                }
            }
        }

        return await context.BillingNotificationEventConfigs
            .AsNoTracking()
            .Where(x => x.BillingSettingsId == billingSettingsId)
            .OrderBy(x => x.EventKey)
            .ToListAsync(ct);
    }

    internal static BillingSettingsSnapshot ToSnapshot(
        BillingSettings entity,
        IReadOnlyList<BillingNotificationEventConfig> eventConfigs)
    {
        var supportedCurrencies = (entity.SupportedCurrenciesCsv ?? BillingSettings.DefaultCurrencyCode)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();

        var renewalDays = ParseIntCsv(entity.RenewalReminderDaysCsv);
        var trialDays = ParseIntCsv(entity.TrialEndingReminderDaysCsv);
        var notificationEvents = eventConfigs
            .Select(e => new BillingNotificationEventConfigSnapshot(
                e.EventKey,
                e.IsMandatory,
                e.WebInAppEnabled,
                e.EmailEnabled,
                e.MobilePushEnabled))
            .ToArray();

        return new BillingSettingsSnapshot(
            entity.Id,
            entity.ActiveEnvironment,
            entity.AllowManualBilling,
            entity.AllowComplimentarySubscriptions,
            entity.DefaultCurrency,
            supportedCurrencies,
            entity.TaxEnabled,
            entity.TaxRatePercent,
            entity.IsTaxInclusive,
            entity.TaxLabelEn,
            entity.TaxLabelAr,
            entity.TaxRegistrationNumber,
            entity.LegalBusinessNameEn,
            entity.LegalBusinessNameAr,
            entity.BillingAddressEn,
            entity.BillingAddressAr,
            entity.CommercialRegistrationNumber,
            entity.SupportBillingEmail,
            entity.SupportBillingPhone,
            entity.InvoiceNumberPrefix,
            entity.ReceiptNumberPrefix,
            entity.CreditNoteNumberPrefix,
            entity.RefundNumberPrefix,
            entity.IncludeYearInDocumentNumber,
            entity.DocumentSequencePadding,
            entity.DefaultPaymentDueDays,
            entity.AllowPartialPayments,
            entity.GracePeriodDays,
            entity.PaymentRetryIntervalHours,
            entity.MaxPaymentRetryAttempts,
            entity.EnableCashPayments,
            entity.EnableBankTransferPayments,
            entity.EnableInstaPayPayments,
            entity.EnableMobileWalletPayments,
            entity.EnableOtherManualPayments,
            entity.BankTransferInstructionsEn,
            entity.BankTransferInstructionsAr,
            entity.InstaPayInstructionsEn,
            entity.InstaPayInstructionsAr,
            entity.MobileWalletInstructionsEn,
            entity.MobileWalletInstructionsAr,
            renewalDays,
            trialDays,
            entity.GracePeriodReminderHours,
            entity.PriceChangeNoticeMinimumDays,
            notificationEvents,
            entity.Version,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.UpdatedByUserId,
            entity.ConcurrencyStamp);
    }

    private static int[] ParseIntCsv(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            return [];

        return csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var val) && val > 0 ? val : (int?)null)
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .Distinct()
            .OrderByDescending(x => x)
            .ToArray();
    }
}
