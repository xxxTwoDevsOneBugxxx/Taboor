using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.DTOs;

public sealed record PaymentDisputeDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    Guid PaymentId,
    BillingEnvironment Environment,
    string ProviderKey,
    string ProviderDisputeId,
    string Currency,
    decimal DisputedAmount,
    decimal ChargebackFeeAmount,
    DisputeStatus Status,
    string Reason,
    string? AdminNotes,
    DateTime OpenedAtUtc,
    DateTime? ResolvedAtUtc,
    string ConcurrencyStamp,
    DisputeReversalAccountingMode ReversalAccountingMode = DisputeReversalAccountingMode.Unclassified,
    Guid? OverlappingRefundId = null,
    Guid? OverlappingDisputeId = null,
    decimal? OverlappingAmount = null,
    DisputeAccountingEvidenceSource AccountingEvidenceSource = DisputeAccountingEvidenceSource.None,
    string? AccountingEvidenceReference = null,
    string? AccountingJustification = null,
    DateTime? AccountingClassifiedAtUtc = null);

public sealed record DisputeRelatedInvoiceDto(
    Guid InvoiceId,
    string InvoiceNumber,
    string Purpose,
    decimal Total,
    decimal AllocatedPaymentAmount,
    decimal CreditFundingAmount,
    Guid? SubscriptionId,
    string? SubscriptionStatus,
    Guid? FundedEntitlementId,
    Guid? CurrentEntitlementId,
    bool IsEligibleForManualRestoration = false,
    string? RestorationIneligibilityReason = null,
    string? SubscriptionConcurrencyStamp = null,
    DateTime? SubscriptionEndDateUtc = null);

public sealed record RestoreDisputeEntitlementResultDto(
    Guid DisputeId,
    Guid SubscriptionId,
    Guid InvoiceId,
    string SubscriptionStatus,
    bool AutoRenew,
    DateTime EndDateUtc,
    decimal RemainingNetFunding,
    string ConcurrencyStamp);

public sealed record DisputeRelatedRefundDto(
    Guid RefundId,
    Guid? InvoiceId,
    decimal Amount,
    string Status,
    decimal AlreadyOverlappedAmount,
    decimal RemainingOverlappableAmount,
    DateTime? ConfirmedAtUtc);

public sealed record DisputeRelatedLostDisputeDto(
    Guid DisputeId,
    string ProviderDisputeId,
    decimal DisputedAmount,
    DisputeReversalAccountingMode ReversalAccountingMode,
    decimal AlreadyOverlappedAmount,
    decimal RemainingOverlappableAmount,
    bool IsOverlapTargetEligible,
    DateTime? ResolvedAtUtc);

public sealed record DisputeOpenDiscrepancyDto(
    Guid DiscrepancyId,
    string DiscrepancyType,
    string Summary,
    decimal? ExpectedAmount,
    decimal? ObservedAmount,
    DateTime CreatedAtUtc);

public sealed record DisputeAccountingHistoryItemDto(
    Guid HistoryId,
    DisputeReversalAccountingMode PreviousMode,
    DisputeReversalAccountingMode NewMode,
    Guid? PreviousOverlappingRefundId,
    Guid? NewOverlappingRefundId,
    Guid? PreviousOverlappingDisputeId,
    Guid? NewOverlappingDisputeId,
    decimal? PreviousOverlappingAmount,
    decimal? NewOverlappingAmount,
    DisputeAccountingEvidenceSource EvidenceSource,
    string EvidenceReference,
    string Justification,
    string ActorUserId,
    DateTime RecordedAtUtc,
    bool EntitlementTerminatedAfterEvaluation,
    string? EntitlementEvaluationOutcome);

public sealed record PaymentDisputeAccountingContextDto(
    PaymentDisputeDto Dispute,
    decimal PaymentAmount,
    string PaymentStatus,
    string? PaymentExternalReference,
    bool RequiresEvidenceForClassification,
    bool HasAmbiguousReversal,
    IReadOnlyList<DisputeRelatedInvoiceDto> RelatedInvoices,
    IReadOnlyList<DisputeRelatedRefundDto> ConfirmedRefunds,
    IReadOnlyList<DisputeRelatedLostDisputeDto> OtherLostDisputes,
    IReadOnlyList<DisputeOpenDiscrepancyDto> OpenDiscrepancies,
    IReadOnlyList<DisputeAccountingHistoryItemDto> AccountingHistory);
