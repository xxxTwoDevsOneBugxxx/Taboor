using System.Data;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing;

/// <summary>
/// Durable, concurrency-safe sequence allocator using SQL Server sp_getapplock inside an active transaction
/// and the BillingDocumentSequences table keyed by (DocumentType, Environment, Year).
/// </summary>
public sealed class BillingDocumentNumberAllocator(
    IApplicationDbContext context,
    IPlatformSettingsService? platformSettingsService = null) : IBillingDocumentNumberAllocator
{
    public async Task<AllocatedDocumentNumber> AllocateNextAsync(
        BillingDocumentType documentType,
        BillingEnvironment environment,
        BillingSettingsSnapshot settings,
        DateTime? issuedAtUtc = null,
        CancellationToken ct = default)
    {
        if (environment == BillingEnvironment.Live)
        {
            throw AppException.Conflict(
                "Live financial document numbering is blocked until Step 06 Paymob production readiness is verified.");
        }

        var nowUtc = issuedAtUtc ?? DateTime.UtcNow;
        var year = await ResolveNumberingYearAsync(nowUtc, ct);
        var prefix = ResolvePrefix(documentType, settings);

        var dbContext = context as DbContext
            ?? throw new InvalidOperationException("BillingDocumentNumberAllocator requires an EF Core DbContext.");

        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        await using var ownedTx = ownsTransaction
            ? await context.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        // Serialize allocation per (DocumentType, Environment, Year) inside the DB transaction.
        var lockResource = $"BillingSeq:{documentType}:{environment}:{year}";
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @res INT; EXEC @res = sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @res < 0 THROW 50001, 'Could not acquire billing sequence lock.', 1;",
            ct);

        var seq = await context.BillingDocumentSequences
            .FirstOrDefaultAsync(x =>
                x.DocumentType == documentType
                && x.Environment == environment
                && x.Year == year, ct);

        if (seq is null)
        {
            seq = BillingDocumentSequence.Create(documentType, environment, year);
            context.BillingDocumentSequences.Add(seq);
        }

        var nextNumber = seq.IncrementAndGet(nowUtc);
        await context.SaveChangesAsync(ct);

        if (ownedTx is not null)
        {
            await ownedTx.CommitAsync(ct);
        }

        var formatted = BillingDocumentSequence.FormatDocumentNumber(
            environment,
            prefix,
            year,
            nextNumber,
            settings.IncludeYearInDocumentNumber,
            settings.DocumentSequencePadding);

        return new AllocatedDocumentNumber(formatted, year, nextNumber);
    }

    private async Task<int> ResolveNumberingYearAsync(DateTime utcNow, CancellationToken ct)
    {
        var tzId = "Africa/Cairo";
        if (platformSettingsService is not null)
        {
            var loc = await platformSettingsService.GetLocalizationSettingsAsync(ct);
            if (!string.IsNullOrWhiteSpace(loc.DefaultTimeZone))
            {
                tzId = loc.DefaultTimeZone;
            }
        }

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), tz).Year;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException(
                $"Authoritative financial numbering timezone '{tzId}' could not be resolved.", ex);
        }
    }

    private static string ResolvePrefix(BillingDocumentType type, BillingSettingsSnapshot settings) => type switch
    {
        BillingDocumentType.Invoice => settings.InvoiceNumberPrefix,
        BillingDocumentType.Receipt => settings.ReceiptNumberPrefix,
        BillingDocumentType.CreditNote => settings.CreditNoteNumberPrefix,
        BillingDocumentType.Refund => settings.RefundNumberPrefix,
        _ => throw new ArgumentOutOfRangeException(nameof(type), "Unsupported billing document type.")
    };
}
