namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Durable, database-backed sequence counter for financial document numbering.
/// Keyed by (DocumentType, Environment, Year) to guarantee atomic, gap-safe, environment-isolated numbering
/// with annual reset and no reuse across restarts or prefix changes.
/// </summary>
public class BillingDocumentSequence
{
    public Guid Id { get; private set; }
    public BillingDocumentType DocumentType { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public int Year { get; private set; }
    public long LastNumber { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private BillingDocumentSequence() { }

    public static BillingDocumentSequence Create(
        BillingDocumentType documentType,
        BillingEnvironment environment,
        int year)
    {
        if (year is < 2020 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(year), "Sequence year must be between 2020 and 2100.");

        return new BillingDocumentSequence
        {
            Id = Guid.NewGuid(),
            DocumentType = documentType,
            Environment = environment,
            Year = year,
            LastNumber = 0,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }

    public long IncrementAndGet(DateTime? nowUtc = null)
    {
        LastNumber++;
        UpdatedAtUtc = nowUtc ?? DateTime.UtcNow;
        return LastNumber;
    }

    public static string FormatDocumentNumber(
        BillingEnvironment environment,
        string prefix,
        int year,
        long sequenceNumber,
        bool includeYear = true,
        int padding = 6)
    {
        if (string.IsNullOrWhiteSpace(prefix))
            throw new ArgumentException("Document prefix is required.", nameof(prefix));
        if (sequenceNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(sequenceNumber), "Sequence number must be positive.");
        if (padding is < 4 or > 10)
            throw new ArgumentOutOfRangeException(nameof(padding), "Padding must be between 4 and 10.");

        var normalizedPrefix = prefix.Trim().ToUpperInvariant();
        var envPrefix = environment == BillingEnvironment.Test ? "TEST-" : string.Empty;
        var padded = sequenceNumber.ToString().PadLeft(padding, '0');

        return includeYear
            ? $"{envPrefix}{normalizedPrefix}-{year:D4}-{padded}"
            : $"{envPrefix}{normalizedPrefix}-{padded}";
    }
}
