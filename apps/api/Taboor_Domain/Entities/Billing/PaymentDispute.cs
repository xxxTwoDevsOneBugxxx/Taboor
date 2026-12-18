namespace Taboor_Domain.Entities.Billing;

public class PaymentDispute
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string ProviderKey { get; private set; } = null!;
    public string ProviderDisputeId { get; private set; } = null!;
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal DisputedAmount { get; private set; }
    public decimal ChargebackFeeAmount { get; private set; }
    public DisputeStatus Status { get; private set; }
    public DisputeReversalAccountingMode ReversalAccountingMode { get; private set; } = DisputeReversalAccountingMode.Unclassified;
    public Guid? OverlappingRefundId { get; private set; }
    public Guid? OverlappingDisputeId { get; private set; }
    public decimal? OverlappingAmount { get; private set; }
    public DisputeAccountingEvidenceSource AccountingEvidenceSource { get; private set; } = DisputeAccountingEvidenceSource.None;
    public string? AccountingEvidenceReference { get; private set; }
    public string? AccountingJustification { get; private set; }
    public string? AccountingClassifiedByUserId { get; private set; }
    public DateTime? AccountingClassifiedAtUtc { get; private set; }
    public string Reason { get; private set; } = null!;
    public string? AdminNotes { get; private set; }
    public DateTime OpenedAtUtc { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public bool HasAuthoritativeAccountingEvidence =>
        AccountingEvidenceSource.IsSupportedAttestationSource()
        && !string.IsNullOrWhiteSpace(AccountingEvidenceReference);

    public Tenant Tenant { get; private set; } = null!;
    public BillingPayment Payment { get; private set; } = null!;

    private PaymentDispute() { }

    public static PaymentDispute Open(
        BillingPayment payment,
        string providerDisputeId,
        decimal disputedAmount,
        decimal chargebackFeeAmount,
        string reason,
        string? adminNotes = null)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (string.IsNullOrWhiteSpace(providerDisputeId))
            throw new ArgumentException("ProviderDisputeId is required.", nameof(providerDisputeId));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Dispute reason is required.", nameof(reason));
        if (chargebackFeeAmount < 0m)
            throw new ArgumentOutOfRangeException(nameof(chargebackFeeAmount), "ChargebackFeeAmount cannot be negative.");

        var amount = BillingMoney.RequirePositive(disputedAmount, nameof(disputedAmount));
        if (amount > payment.Amount)
            throw new InvalidOperationException("Disputed amount cannot exceed payment amount.");

        return new PaymentDispute
        {
            Id = Guid.NewGuid(),
            TenantId = payment.TenantId,
            PaymentId = payment.Id,
            Environment = payment.Environment,
            ProviderKey = payment.GatewayKey,
            ProviderDisputeId = providerDisputeId.Trim(),
            Currency = payment.Currency,
            DisputedAmount = amount,
            ChargebackFeeAmount = BillingMoney.Round(chargebackFeeAmount),
            Status = DisputeStatus.Opened,
            Reason = reason.Trim(),
            AdminNotes = string.IsNullOrWhiteSpace(adminNotes) ? null : adminNotes.Trim(),
            OpenedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateNotes(string? adminNotes, bool markUnderReview = false)
    {
        AdminNotes = string.IsNullOrWhiteSpace(adminNotes) ? null : adminNotes.Trim();
        if (markUnderReview && Status == DisputeStatus.Opened)
            Status = DisputeStatus.UnderReview;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Resolve(
        bool won,
        string? adminNotes = null,
        DisputeReversalAccountingMode reversalAccountingMode = DisputeReversalAccountingMode.Unclassified,
        Guid? overlappingRefundId = null,
        Guid? overlappingDisputeId = null,
        decimal? overlappingAmount = null,
        DisputeAccountingEvidenceSource evidenceSource = DisputeAccountingEvidenceSource.None,
        string? evidenceReference = null,
        string? justification = null,
        string? actorUserId = null,
        decimal? referencedTargetAmount = null)
    {
        if (Status is DisputeStatus.Won or DisputeStatus.Lost or DisputeStatus.Closed)
            throw new InvalidOperationException($"Dispute is already finalized in '{Status}' status.");

        var now = DateTime.UtcNow;
        if (won)
        {
            ReversalAccountingMode = DisputeReversalAccountingMode.Unclassified;
            OverlappingRefundId = null;
            OverlappingDisputeId = null;
            OverlappingAmount = null;
            AccountingEvidenceSource = DisputeAccountingEvidenceSource.None;
            AccountingEvidenceReference = null;
            AccountingJustification = null;
            AccountingClassifiedByUserId = null;
            AccountingClassifiedAtUtc = null;
        }
        else
        {
            var (normalizedOverlapAmount, normalizedRef, normalizedJustification) = ValidateAccountingClassification(
                reversalAccountingMode,
                overlappingRefundId,
                overlappingDisputeId,
                overlappingAmount,
                evidenceSource,
                evidenceReference,
                justification,
                referencedTargetAmount,
                requireEvidenceWhenOverlapping: true);

            ReversalAccountingMode = reversalAccountingMode;
            OverlappingRefundId = overlappingRefundId;
            OverlappingDisputeId = overlappingDisputeId;
            OverlappingAmount = normalizedOverlapAmount;
            AccountingEvidenceSource = evidenceSource;
            AccountingEvidenceReference = normalizedRef;
            AccountingJustification = normalizedJustification;
            AccountingClassifiedByUserId = string.IsNullOrWhiteSpace(actorUserId) ? null : actorUserId.Trim();
            AccountingClassifiedAtUtc = reversalAccountingMode != DisputeReversalAccountingMode.Unclassified || evidenceSource != DisputeAccountingEvidenceSource.None
                ? now
                : null;
        }

        Status = won ? DisputeStatus.Won : DisputeStatus.Lost;
        if (!string.IsNullOrWhiteSpace(adminNotes))
            AdminNotes = adminNotes.Trim();
        ResolvedAtUtc = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public PaymentDisputeAccountingHistory CorrectReversalAccounting(
        DisputeReversalAccountingMode newMode,
        Guid? overlappingRefundId,
        Guid? overlappingDisputeId,
        decimal? overlappingAmount,
        DisputeAccountingEvidenceSource evidenceSource,
        string evidenceReference,
        string justification,
        string actorUserId,
        decimal? referencedTargetAmount = null)
    {
        if (Status != DisputeStatus.Lost)
            throw new InvalidOperationException("Accounting classification can only be corrected on finalized Lost disputes.");
        if (newMode is not (DisputeReversalAccountingMode.Independent or DisputeReversalAccountingMode.OverlapsExistingReversal))
            throw new ArgumentException("Correction target mode must be Independent or OverlapsExistingReversal.", nameof(newMode));
        if (string.IsNullOrWhiteSpace(actorUserId))
            throw new ArgumentException("ActorUserId is required.", nameof(actorUserId));
        if (!evidenceSource.IsSupportedAttestationSource())
            throw new ArgumentException("Unsupported or invalid AccountingEvidenceSource.", nameof(evidenceSource));

        var (normalizedOverlapAmount, normalizedRef, normalizedJustification) = ValidateAccountingClassification(
            newMode,
            overlappingRefundId,
            overlappingDisputeId,
            overlappingAmount,
            evidenceSource,
            evidenceReference,
            justification,
            referencedTargetAmount,
            requireEvidenceWhenOverlapping: true);

        if (string.IsNullOrWhiteSpace(normalizedRef) || string.IsNullOrWhiteSpace(normalizedJustification))
            throw new ArgumentException("EvidenceReference and Justification are required for accounting correction.");

        var now = DateTime.UtcNow;
        var history = PaymentDisputeAccountingHistory.Create(
            Id,
            TenantId,
            PaymentId,
            Environment,
            ReversalAccountingMode,
            newMode,
            OverlappingRefundId,
            overlappingRefundId,
            OverlappingDisputeId,
            overlappingDisputeId,
            OverlappingAmount,
            normalizedOverlapAmount,
            evidenceSource,
            normalizedRef,
            normalizedJustification,
            actorUserId.Trim(),
            now);

        ReversalAccountingMode = newMode;
        OverlappingRefundId = overlappingRefundId;
        OverlappingDisputeId = overlappingDisputeId;
        OverlappingAmount = normalizedOverlapAmount;
        AccountingEvidenceSource = evidenceSource;
        AccountingEvidenceReference = normalizedRef;
        AccountingJustification = normalizedJustification;
        AccountingClassifiedByUserId = actorUserId.Trim();
        AccountingClassifiedAtUtc = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        return history;
    }

    private (decimal? NormalizedOverlapAmount, string? NormalizedRef, string? NormalizedJustification) ValidateAccountingClassification(
        DisputeReversalAccountingMode mode,
        Guid? overlappingRefundId,
        Guid? overlappingDisputeId,
        decimal? overlappingAmount,
        DisputeAccountingEvidenceSource evidenceSource,
        string? evidenceReference,
        string? justification,
        decimal? referencedTargetAmount,
        bool requireEvidenceWhenOverlapping)
    {
        string? normalizedRef = string.IsNullOrWhiteSpace(evidenceReference) ? null : evidenceReference.Trim();
        string? normalizedJustification = string.IsNullOrWhiteSpace(justification) ? null : justification.Trim();

        if (!evidenceSource.IsValidDefinedValue())
            throw new ArgumentException("Unsupported or undefined AccountingEvidenceSource value.", nameof(evidenceSource));

        if (mode == DisputeReversalAccountingMode.OverlapsExistingReversal)
        {
            if (!overlappingRefundId.HasValue && !overlappingDisputeId.HasValue)
            {
                throw new ArgumentException(
                    "OverlapsExistingReversal requires OverlappingRefundId or OverlappingDisputeId.",
                    nameof(mode));
            }

            if (overlappingRefundId.HasValue && overlappingDisputeId.HasValue)
            {
                throw new ArgumentException(
                    "Specify either OverlappingRefundId or OverlappingDisputeId, not both.",
                    nameof(overlappingDisputeId));
            }

            if (overlappingDisputeId.HasValue && overlappingDisputeId.Value == Id)
                throw new ArgumentException("A dispute cannot overlap with itself.", nameof(overlappingDisputeId));

            decimal? roundedOverlap = null;
            if (overlappingAmount.HasValue)
            {
                var r = BillingMoney.RequirePositive(overlappingAmount.Value, nameof(overlappingAmount));
                if (r > DisputedAmount)
                    throw new ArgumentOutOfRangeException(nameof(overlappingAmount), "OverlappingAmount cannot exceed DisputedAmount.");
                if (referencedTargetAmount.HasValue && r > referencedTargetAmount.Value)
                    throw new ArgumentOutOfRangeException(nameof(overlappingAmount), "OverlappingAmount cannot exceed the referenced refund or dispute amount.");
                roundedOverlap = r;
            }

            if (requireEvidenceWhenOverlapping)
            {
                ValidateEvidenceFields(evidenceSource, normalizedRef, normalizedJustification, required: true);
            }

            return (roundedOverlap, normalizedRef, normalizedJustification);
        }

        if (overlappingRefundId.HasValue || overlappingDisputeId.HasValue || overlappingAmount.HasValue)
        {
            throw new ArgumentException(
                "Overlap reference fields are only valid when ReversalAccountingMode is OverlapsExistingReversal.",
                nameof(mode));
        }

        if (mode == DisputeReversalAccountingMode.Unclassified)
        {
            if (evidenceSource != DisputeAccountingEvidenceSource.None || normalizedRef is not null || normalizedJustification is not null)
            {
                throw new ArgumentException(
                    "Evidence fields cannot be attached to an Unclassified dispute.",
                    nameof(evidenceSource));
            }
            return (null, null, null);
        }

        // Independent: evidence may be optional when sole reversal, or required by application layer when other reversals exist.
        if (evidenceSource != DisputeAccountingEvidenceSource.None || normalizedRef is not null || normalizedJustification is not null)
        {
            ValidateEvidenceFields(evidenceSource, normalizedRef, normalizedJustification, required: true);
        }

        return (null, normalizedRef, normalizedJustification);
    }

    private static void ValidateEvidenceFields(
        DisputeAccountingEvidenceSource evidenceSource,
        string? normalizedRef,
        string? normalizedJustification,
        bool required)
    {
        if (!required)
            return;

        if (evidenceSource == DisputeAccountingEvidenceSource.None || !evidenceSource.IsSupportedAttestationSource())
            throw new ArgumentException("Supported authoritative AccountingEvidenceSource is required.", nameof(evidenceSource));
        if (string.IsNullOrWhiteSpace(normalizedRef) || normalizedRef.Length < 6 || normalizedRef.Length > 200)
            throw new ArgumentException("AccountingEvidenceReference must be between 6 and 200 characters.", nameof(normalizedRef));
        if (string.IsNullOrWhiteSpace(normalizedJustification) || normalizedJustification.Length < 5 || normalizedJustification.Length > 500)
            throw new ArgumentException("AccountingJustification must be between 5 and 500 characters.", nameof(normalizedJustification));
    }
}

public class PaymentDisputeAccountingHistory
{
    public Guid Id { get; private set; }
    public Guid DisputeId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public DisputeReversalAccountingMode PreviousMode { get; private set; }
    public DisputeReversalAccountingMode NewMode { get; private set; }
    public Guid? PreviousOverlappingRefundId { get; private set; }
    public Guid? NewOverlappingRefundId { get; private set; }
    public Guid? PreviousOverlappingDisputeId { get; private set; }
    public Guid? NewOverlappingDisputeId { get; private set; }
    public decimal? PreviousOverlappingAmount { get; private set; }
    public decimal? NewOverlappingAmount { get; private set; }
    public DisputeAccountingEvidenceSource EvidenceSource { get; private set; }
    public string EvidenceReference { get; private set; } = null!;
    public string Justification { get; private set; } = null!;
    public string ActorUserId { get; private set; } = null!;
    public DateTime RecordedAtUtc { get; private set; }
    public bool EntitlementTerminatedAfterEvaluation { get; private set; }
    public string? EntitlementEvaluationOutcome { get; private set; }

    public PaymentDispute Dispute { get; private set; } = null!;

    private PaymentDisputeAccountingHistory() { }

    internal static PaymentDisputeAccountingHistory Create(
        Guid disputeId,
        Guid tenantId,
        Guid paymentId,
        BillingEnvironment environment,
        DisputeReversalAccountingMode previousMode,
        DisputeReversalAccountingMode newMode,
        Guid? previousOverlappingRefundId,
        Guid? newOverlappingRefundId,
        Guid? previousOverlappingDisputeId,
        Guid? newOverlappingDisputeId,
        decimal? previousOverlappingAmount,
        decimal? newOverlappingAmount,
        DisputeAccountingEvidenceSource evidenceSource,
        string evidenceReference,
        string justification,
        string actorUserId,
        DateTime recordedAtUtc)
        => new()
        {
            Id = Guid.NewGuid(),
            DisputeId = disputeId,
            TenantId = tenantId,
            PaymentId = paymentId,
            Environment = environment,
            PreviousMode = previousMode,
            NewMode = newMode,
            PreviousOverlappingRefundId = previousOverlappingRefundId,
            NewOverlappingRefundId = newOverlappingRefundId,
            PreviousOverlappingDisputeId = previousOverlappingDisputeId,
            NewOverlappingDisputeId = newOverlappingDisputeId,
            PreviousOverlappingAmount = previousOverlappingAmount,
            NewOverlappingAmount = newOverlappingAmount,
            EvidenceSource = evidenceSource,
            EvidenceReference = evidenceReference,
            Justification = justification,
            ActorUserId = actorUserId,
            RecordedAtUtc = recordedAtUtc
        };

    public void RecordEvaluationOutcome(bool terminated, string? outcome)
    {
        EntitlementTerminatedAfterEvaluation = terminated;
        EntitlementEvaluationOutcome = string.IsNullOrWhiteSpace(outcome) ? null : outcome.Trim();
    }
}
