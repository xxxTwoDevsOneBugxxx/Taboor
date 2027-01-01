namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Tenant-scoped, currency-bound non-withdrawable account credit balance.
/// Never a withdrawable wallet or transferable across tenants.
/// </summary>
public class TenantAccountCreditBalance
{
    private readonly List<TenantAccountCreditLedgerEntry> _entries = [];

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public BillingEnvironment Environment { get; private set; }
    public decimal Balance { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public IReadOnlyCollection<TenantAccountCreditLedgerEntry> Entries => _entries.AsReadOnly();

    private TenantAccountCreditBalance() { }

    public static TenantAccountCreditBalance Create(
        Guid tenantId,
        BillingEnvironment environment,
        string? currency = null)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));

        return new TenantAccountCreditBalance
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Currency = BillingMoney.NormalizeCurrency(currency),
            Environment = environment,
            Balance = 0m,
            UpdatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public TenantAccountCreditLedgerEntry Credit(
        decimal amount,
        AccountCreditSourceType sourceType,
        string reason,
        string? actorUserId = null,
        string? referenceType = null,
        Guid? referenceId = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        if (sourceType == AccountCreditSourceType.InvoiceApplication)
            throw new InvalidOperationException("InvoiceApplication must debit rather than credit balance.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Credit reason is required.", nameof(reason));

        var positive = BillingMoney.RequirePositive(amount, nameof(amount));
        Balance = BillingMoney.Round(Balance + positive);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var entry = TenantAccountCreditLedgerEntry.Create(
            Id,
            TenantId,
            Currency,
            Environment,
            positive,
            Balance,
            sourceType,
            reason,
            actorUserId,
            referenceType,
            referenceId,
            idempotencyKey,
            requestFingerprint);

        _entries.Add(entry);
        return entry;
    }

    public TenantAccountCreditLedgerEntry DebitAdjustment(
        decimal amount,
        AccountCreditSourceType sourceType,
        string reason,
        string? actorUserId = null,
        string? referenceType = null,
        Guid? referenceId = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        if (sourceType == AccountCreditSourceType.InvoiceApplication)
            throw new InvalidOperationException("Use DebitForInvoice for invoice applications.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Adjustment reason is required.", nameof(reason));

        var positive = BillingMoney.RequirePositive(amount, nameof(amount));
        if (positive > Balance)
            throw new InvalidOperationException("Adjustment would result in a negative account credit balance.");

        Balance = BillingMoney.Round(Balance - positive);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var entry = TenantAccountCreditLedgerEntry.Create(
            Id,
            TenantId,
            Currency,
            Environment,
            -positive,
            Balance,
            sourceType,
            reason,
            actorUserId,
            referenceType,
            referenceId,
            idempotencyKey,
            requestFingerprint);

        _entries.Add(entry);
        return entry;
    }

    public TenantAccountCreditLedgerEntry DebitForInvoice(
        BillingInvoice invoice,
        decimal amount,
        string reason,
        string? actorUserId = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (invoice.TenantId != TenantId)
            throw new InvalidOperationException("Cross-tenant credit application is forbidden.");
        if (invoice.Environment != Environment)
            throw new InvalidOperationException("Cannot apply Test credits to a Live invoice or vice versa.");

        BillingMoney.EnsureSameCurrency(Currency, invoice.Currency, nameof(invoice));
        return DebitForInvoice(amount, invoice.Id, reason, actorUserId, idempotencyKey, requestFingerprint);
    }

    public TenantAccountCreditLedgerEntry DebitForInvoice(
        decimal amount,
        Guid invoiceId,
        string reason,
        string? actorUserId = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        if (invoiceId == Guid.Empty)
            throw new ArgumentException("InvoiceId is required.", nameof(invoiceId));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Debit reason is required.", nameof(reason));

        var positive = BillingMoney.RequirePositive(amount, nameof(amount));
        if (positive > Balance)
            throw new InvalidOperationException("Insufficient tenant account credit balance.");

        Balance = BillingMoney.Round(Balance - positive);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var entry = TenantAccountCreditLedgerEntry.Create(
            Id,
            TenantId,
            Currency,
            Environment,
            -positive,
            Balance,
            AccountCreditSourceType.InvoiceApplication,
            reason,
            actorUserId,
            nameof(BillingInvoice),
            invoiceId,
            idempotencyKey,
            requestFingerprint);

        _entries.Add(entry);
        return entry;
    }
}

public class TenantAccountCreditLedgerEntry
{
    public Guid Id { get; private set; }
    public Guid AccountCreditBalanceId { get; private set; }
    public Guid TenantId { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public BillingEnvironment Environment { get; private set; }
    public decimal AmountDelta { get; private set; }
    public decimal BalanceAfter { get; private set; }
    public AccountCreditSourceType SourceType { get; private set; }
    public string Reason { get; private set; } = null!;
    public string? ActorUserId { get; private set; }
    public string? ReferenceType { get; private set; }
    public Guid? ReferenceId { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? RequestFingerprint { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public TenantAccountCreditBalance AccountCreditBalance { get; private set; } = null!;

    private TenantAccountCreditLedgerEntry() { }

    internal static TenantAccountCreditLedgerEntry Create(
        Guid accountCreditBalanceId,
        Guid tenantId,
        string currency,
        BillingEnvironment environment,
        decimal amountDelta,
        decimal balanceAfter,
        AccountCreditSourceType sourceType,
        string reason,
        string? actorUserId,
        string? referenceType,
        Guid? referenceId,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        return new TenantAccountCreditLedgerEntry
        {
            Id = Guid.NewGuid(),
            AccountCreditBalanceId = accountCreditBalanceId,
            TenantId = tenantId,
            Currency = BillingMoney.NormalizeCurrency(currency),
            Environment = environment,
            AmountDelta = BillingMoney.Round(amountDelta),
            BalanceAfter = BillingMoney.RequireNonNegative(balanceAfter, nameof(balanceAfter)),
            SourceType = sourceType,
            Reason = reason.Trim(),
            ActorUserId = string.IsNullOrWhiteSpace(actorUserId) ? null : actorUserId.Trim(),
            ReferenceType = string.IsNullOrWhiteSpace(referenceType) ? null : referenceType.Trim(),
            ReferenceId = referenceId,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            RequestFingerprint = string.IsNullOrWhiteSpace(requestFingerprint) ? null : requestFingerprint.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}
