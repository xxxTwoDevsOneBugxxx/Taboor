namespace Taboor_Domain.Entities.Billing;

public class ReconciliationRun
{
    private readonly List<ReconciliationDiscrepancy> _discrepancies = [];

    public Guid Id { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string ProviderKey { get; private set; } = null!;
    public DateTime PeriodStartUtc { get; private set; }
    public DateTime PeriodEndUtc { get; private set; }
    public int TotalChecked { get; private set; }
    public int DiscrepanciesFound { get; private set; }
    public string? TriggeredByUserId { get; private set; }
    public DateTime StartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    public IReadOnlyCollection<ReconciliationDiscrepancy> Discrepancies => _discrepancies.AsReadOnly();

    private ReconciliationRun() { }

    public static ReconciliationRun Start(
        BillingEnvironment environment,
        string providerKey,
        DateTime periodStartUtc,
        DateTime periodEndUtc,
        string? triggeredByUserId = null)
    {
        return new ReconciliationRun
        {
            Id = Guid.NewGuid(),
            Environment = environment,
            ProviderKey = string.IsNullOrWhiteSpace(providerKey) ? "all" : providerKey.Trim().ToLowerInvariant(),
            PeriodStartUtc = periodStartUtc,
            PeriodEndUtc = periodEndUtc,
            StartedAtUtc = DateTime.UtcNow,
            TriggeredByUserId = string.IsNullOrWhiteSpace(triggeredByUserId) ? null : triggeredByUserId.Trim()
        };
    }

    public ReconciliationDiscrepancy AddDiscrepancy(
        Guid? tenantId,
        Guid? paymentId,
        string? externalTransactionId,
        ReconciliationDiscrepancyType discrepancyType,
        decimal? expectedAmount,
        decimal? observedAmount,
        string? currency,
        string summary)
    {
        var item = ReconciliationDiscrepancy.Create(
            Id, tenantId, paymentId, Environment, ProviderKey, externalTransactionId,
            discrepancyType, expectedAmount, observedAmount, currency, summary);
        _discrepancies.Add(item);
        return item;
    }

    public void Complete(int totalChecked, int discrepanciesFound)
    {
        TotalChecked = totalChecked;
        DiscrepanciesFound = discrepanciesFound;
        CompletedAtUtc = DateTime.UtcNow;
    }
}

public class ReconciliationDiscrepancy
{
    public Guid Id { get; private set; }
    public Guid ReconciliationRunId { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string ProviderKey { get; private set; } = null!;
    public string? ExternalTransactionId { get; private set; }
    public ReconciliationDiscrepancyType DiscrepancyType { get; private set; }
    public ReconciliationDiscrepancyStatus Status { get; private set; }
    public decimal? ExpectedAmount { get; private set; }
    public decimal? ObservedAmount { get; private set; }
    public string? Currency { get; private set; }
    public string Summary { get; private set; } = null!;
    public string? ResolutionNotes { get; private set; }
    public string? ResolvedByUserId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public ReconciliationRun ReconciliationRun { get; private set; } = null!;

    private ReconciliationDiscrepancy() { }

    internal static ReconciliationDiscrepancy Create(
        Guid reconciliationRunId,
        Guid? tenantId,
        Guid? paymentId,
        BillingEnvironment environment,
        string providerKey,
        string? externalTransactionId,
        ReconciliationDiscrepancyType discrepancyType,
        decimal? expectedAmount,
        decimal? observedAmount,
        string? currency,
        string summary)
    {
        return new ReconciliationDiscrepancy
        {
            Id = Guid.NewGuid(),
            ReconciliationRunId = reconciliationRunId,
            TenantId = tenantId,
            PaymentId = paymentId,
            Environment = environment,
            ProviderKey = providerKey,
            ExternalTransactionId = string.IsNullOrWhiteSpace(externalTransactionId) ? null : externalTransactionId.Trim(),
            DiscrepancyType = discrepancyType,
            Status = ReconciliationDiscrepancyStatus.Open,
            ExpectedAmount = expectedAmount,
            ObservedAmount = observedAmount,
            Currency = string.IsNullOrWhiteSpace(currency) ? null : BillingMoney.NormalizeCurrency(currency),
            Summary = summary.Trim(),
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Resolve(bool dismiss, string resolutionNotes, string? resolvedByUserId)
    {
        if (Status != ReconciliationDiscrepancyStatus.Open)
            throw new InvalidOperationException($"Discrepancy is already '{Status}'.");
        if (string.IsNullOrWhiteSpace(resolutionNotes))
            throw new ArgumentException("ResolutionNotes are required.", nameof(resolutionNotes));

        Status = dismiss ? ReconciliationDiscrepancyStatus.Dismissed : ReconciliationDiscrepancyStatus.Resolved;
        ResolutionNotes = resolutionNotes.Trim();
        ResolvedByUserId = string.IsNullOrWhiteSpace(resolvedByUserId) ? null : resolvedByUserId.Trim();
        ResolvedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
