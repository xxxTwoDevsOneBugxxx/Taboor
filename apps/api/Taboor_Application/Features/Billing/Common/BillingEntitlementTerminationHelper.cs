using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Common;

public sealed record EntitlementBindingResult(
    bool Bound,
    bool RequiresReconciliation,
    string Outcome,
    Guid? SubscriptionId,
    Guid? InvoiceId,
    Guid? IntendedBaseEntitlementId,
    Guid? FundedEntitlementId,
    Guid? CurrentEntitlementId,
    string Reason);

public sealed record EntitlementTerminationResult(
    bool Terminated,
    string Outcome,
    Guid? SubscriptionId,
    Guid? InvoiceId,
    Guid? FundedEntitlementId,
    Guid? CurrentEntitlementId,
    string Reason,
    bool HasUnresolvedFinancialAmbiguity = false);

public sealed record InvoiceFundingReversalSummary(
    decimal PaymentFunding,
    decimal CreditFunding,
    decimal TotalAuthoritativeFunding,
    decimal TotalProvableReversal,
    decimal RemainingNetFunding,
    bool HasUnresolvedFinancialAmbiguity,
    bool HasOverReversal);

public sealed record ManualRestorationEligibilityResult(
    bool IsEligible,
    string? IneligibilityReason,
    decimal RemainingNetFunding);

public static class BillingEntitlementTerminationHelper
{
    public static async Task<EntitlementBindingResult> BindSubscriptionEntitlementOnInvoicePaidAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        string? actorUserId,
        CancellationToken ct,
        Guid? paymentId = null,
        string? providerKey = null)
    {
        if (invoice.Status != InvoiceStatus.Paid || !invoice.TenantSubscriptionId.HasValue)
        {
            return new EntitlementBindingResult(
                false, false, "NotApplicable", invoice.TenantSubscriptionId, invoice.Id,
                invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, null,
                "Invoice is not a paid subscription invoice.");
        }

        if (invoice.Purpose is not (InvoicePurpose.InitialSubscription
            or InvoicePurpose.SubscriptionRenewal
            or InvoicePurpose.SubscriptionUpgrade))
        {
            return new EntitlementBindingResult(
                false, false, "NotApplicable", invoice.TenantSubscriptionId, invoice.Id,
                invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, null,
                $"Invoice purpose '{invoice.Purpose}' does not bind a subscription entitlement.");
        }

        if (invoice.FundedEntitlementId.HasValue)
        {
            return new EntitlementBindingResult(
                false, false, "AlreadyBound", invoice.TenantSubscriptionId, invoice.Id,
                invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, null,
                $"Invoice is already bound to entitlement '{invoice.FundedEntitlementId.Value}'.");
        }

        var normalizedProvider = string.IsNullOrWhiteSpace(providerKey) ? "billing" : providerKey.Trim();
        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == invoice.TenantSubscriptionId.Value, ct);

        if (!invoice.IntendedBaseEntitlementId.HasValue)
        {
            var reason = "Invoice lacks IntendedBaseEntitlementId (legacy/unprovenanced record); late settlement preserved without binding entitlement.";
            await EnsureLateSettlementDiscrepancyAsync(context, invoice, paymentId, normalizedProvider, reason, actorUserId, ct);
            return new EntitlementBindingResult(
                false, true, "WithheldLegacyMissingIntendedEntitlement", invoice.TenantSubscriptionId, invoice.Id,
                null, null, sub?.CurrentEntitlementId, reason);
        }

        if (sub is null || sub.TenantId != invoice.TenantId || sub.Status == SubscriptionStatus.Canceled)
        {
            var reason = sub is null || sub.TenantId != invoice.TenantId
                ? "Associated subscription was not found for this tenant; late settlement requires manual reconciliation."
                : $"Subscription '{sub.Id}' is Canceled; late settlement preserved without reactivating or binding entitlement.";
            await EnsureLateSettlementDiscrepancyAsync(context, invoice, paymentId, normalizedProvider, reason, actorUserId, ct);
            return new EntitlementBindingResult(
                false, true, "StaleSubscriptionInactiveOrCanceled", invoice.TenantSubscriptionId, invoice.Id,
                invoice.IntendedBaseEntitlementId, null, sub?.CurrentEntitlementId, reason);
        }

        if (sub.CurrentEntitlementId != invoice.IntendedBaseEntitlementId.Value)
        {
            var reason = $"Stale invoice intended entitlement '{invoice.IntendedBaseEntitlementId.Value}', but subscription is now on entitlement '{sub.CurrentEntitlementId}'.";
            await EnsureLateSettlementDiscrepancyAsync(context, invoice, paymentId, normalizedProvider, reason, actorUserId, ct);
            return new EntitlementBindingResult(
                false, true, "StaleInvoiceEntitlementMismatch", sub.Id, invoice.Id,
                invoice.IntendedBaseEntitlementId, null, sub.CurrentEntitlementId, reason);
        }

        if (invoice.Purpose == InvoicePurpose.SubscriptionRenewal)
        {
            if (sub.LastRenewalInvoiceId.HasValue && sub.LastRenewalInvoiceId.Value != invoice.Id)
            {
                var reason = $"Renewal invoice '{invoice.InvoiceNumber}' was superseded by renewal invoice '{sub.LastRenewalInvoiceId.Value}'.";
                await EnsureLateSettlementDiscrepancyAsync(context, invoice, paymentId, normalizedProvider, reason, actorUserId, ct);
                return new EntitlementBindingResult(
                    false, true, "StaleRenewalSuperseded", sub.Id, invoice.Id,
                    invoice.IntendedBaseEntitlementId, null, sub.CurrentEntitlementId, reason);
            }

            var termHistory = sub.CompletePaidRenewal(actorUserId);
            context.TenantSubscriptionTermHistories.Add(termHistory);
            invoice.BindFundedEntitlement(sub.CurrentEntitlementId);
            return new EntitlementBindingResult(
                true, false, "BoundPaidRenewal", sub.Id, invoice.Id,
                invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, sub.CurrentEntitlementId,
                $"Completed paid renewal and bound entitlement '{sub.CurrentEntitlementId}'.");
        }

        if (invoice.Purpose == InvoicePurpose.InitialSubscription)
        {
            if (sub.Status is SubscriptionStatus.PastDue or SubscriptionStatus.Trialing or SubscriptionStatus.Expired)
            {
                var termHistory = sub.CompletePaidRenewal(actorUserId);
                context.TenantSubscriptionTermHistories.Add(termHistory);
                invoice.BindFundedEntitlement(sub.CurrentEntitlementId);
                return new EntitlementBindingResult(
                    true, false, "BoundInitialActivation", sub.Id, invoice.Id,
                    invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, sub.CurrentEntitlementId,
                    $"Activated subscription and bound initial entitlement '{sub.CurrentEntitlementId}'.");
            }

            if (sub.Status == SubscriptionStatus.Active)
            {
                var alreadyOwned = await context.BillingInvoices
                    .AsNoTracking()
                    .AnyAsync(i => i.TenantSubscriptionId == sub.Id
                        && i.Id != invoice.Id
                        && i.FundedEntitlementId == sub.CurrentEntitlementId, ct);

                if (alreadyOwned)
                {
                    var reason = $"Current entitlement '{sub.CurrentEntitlementId}' is already funded by another invoice.";
                    await EnsureLateSettlementDiscrepancyAsync(context, invoice, paymentId, normalizedProvider, reason, actorUserId, ct);
                    return new EntitlementBindingResult(
                        false, true, "StaleEntitlementAlreadyFunded", sub.Id, invoice.Id,
                        invoice.IntendedBaseEntitlementId, null, sub.CurrentEntitlementId, reason);
                }

                invoice.BindFundedEntitlement(sub.CurrentEntitlementId);
                return new EntitlementBindingResult(
                    true, false, "BoundInitialActive", sub.Id, invoice.Id,
                    invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, sub.CurrentEntitlementId,
                    $"Bound initial active entitlement '{sub.CurrentEntitlementId}'.");
            }
        }

        if (invoice.Purpose == InvoicePurpose.SubscriptionUpgrade)
        {
            var upgradeLine = await context.BillingInvoiceLineItems
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.InvoiceId == invoice.Id && l.PlanId.HasValue, ct);

            if (upgradeLine?.PlanId is int targetPlanId)
            {
                var targetPlan = await context.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == targetPlanId, ct);
                var targetPrice = upgradeLine.PlanPriceId.HasValue
                    ? await context.PlanPrices.AsNoTracking().FirstOrDefaultAsync(pp => pp.Id == upgradeLine.PlanPriceId.Value, ct)
                    : null;

                if (targetPlan is not null && targetPrice is not null)
                {
                    var pendingScheduled = await context.ScheduledPlanChanges
                        .Where(s => s.TenantSubscriptionId == sub.Id && s.Status == ScheduledPlanChangeStatus.Pending)
                        .ToListAsync(ct);
                    foreach (var item in pendingScheduled)
                        item.Supersede();

                    var termHistory = sub.ApplyPaidUpgrade(
                        targetPlan.Id,
                        targetPrice.Id,
                        targetPlan.Name,
                        targetPrice.BillingCycle,
                        targetPrice.Amount,
                        targetPrice.Currency,
                        targetPlan.GetLimits(),
                        DateTime.UtcNow,
                        actorUserId);
                    context.TenantSubscriptionTermHistories.Add(termHistory);
                    invoice.BindFundedEntitlement(sub.CurrentEntitlementId);
                    return new EntitlementBindingResult(
                        true, false, "BoundPaidUpgrade", sub.Id, invoice.Id,
                        invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, sub.CurrentEntitlementId,
                        $"Applied paid upgrade and bound entitlement '{sub.CurrentEntitlementId}'.");
                }
            }

            var missingPlanReason = "Upgrade invoice lacks valid target plan or price metadata for automatic entitlement binding.";
            await EnsureLateSettlementDiscrepancyAsync(context, invoice, paymentId, normalizedProvider, missingPlanReason, actorUserId, ct);
            return new EntitlementBindingResult(
                false, true, "WithheldUpgradeMetadataMissing", sub.Id, invoice.Id,
                invoice.IntendedBaseEntitlementId, null, sub.CurrentEntitlementId, missingPlanReason);
        }

        return new EntitlementBindingResult(
            false, false, "NotApplicable", sub.Id, invoice.Id,
            invoice.IntendedBaseEntitlementId, invoice.FundedEntitlementId, sub.CurrentEntitlementId,
            "No entitlement binding required.");
    }

    private static async Task EnsureLateSettlementDiscrepancyAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        Guid? paymentId,
        string providerKey,
        string reason,
        string? actorUserId,
        CancellationToken ct)
    {
        var prefix = $"[LateSettlement:{invoice.InvoiceNumber}]";
        var existingOpen = await context.ReconciliationDiscrepancies
            .AsNoTracking()
            .AnyAsync(d => d.TenantId == invoice.TenantId
                && d.Environment == invoice.Environment
                && d.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch
                && d.Status == ReconciliationDiscrepancyStatus.Open
                && ((paymentId.HasValue && d.PaymentId == paymentId.Value)
                    || d.Summary.StartsWith(prefix)), ct);

        if (existingOpen)
            return;

        var nowUtc = DateTime.UtcNow;
        var rawSummary = $"{prefix} {reason}";
        var summary = rawSummary.Length <= 500 ? rawSummary : rawSummary[..500];

        var run = ReconciliationRun.Start(invoice.Environment, providerKey, nowUtc, nowUtc, actorUserId);
        var discrepancy = run.AddDiscrepancy(
            invoice.TenantId,
            paymentId,
            invoice.InvoiceNumber,
            ReconciliationDiscrepancyType.StatusMismatch,
            invoice.Total,
            invoice.AmountPaid,
            invoice.Currency,
            summary);
        run.Complete(1, 1);

        context.ReconciliationRuns.Add(run);
        context.ReconciliationDiscrepancies.Add(discrepancy);
    }

    public static async Task<EntitlementTerminationResult> EvaluateAndTerminateEntitlementAsync(
        IApplicationDbContext context,
        BillingInvoice? sourceInvoice,
        Guid expectedTenantId,
        string cancellationReason,
        CancellationToken ct,
        SubscriptionCancellationSource? cancellationSource = null,
        Guid? triggerPaymentId = null,
        Guid? triggerDisputeId = null,
        Guid? triggerRefundId = null,
        string? actorUserId = null)
    {
        if (sourceInvoice is null)
        {
            return new EntitlementTerminationResult(
                false, "WithheldLegacyMissingProvenance", null, null, null, null,
                "No source invoice is linked to this financial operation; entitlement termination withheld.");
        }

        if (sourceInvoice.TenantId != expectedTenantId)
        {
            return new EntitlementTerminationResult(
                false, "WithheldCrossTenant", sourceInvoice.TenantSubscriptionId, sourceInvoice.Id,
                sourceInvoice.FundedEntitlementId, null,
                "Source invoice belongs to a different tenant.");
        }

        if (!sourceInvoice.TenantSubscriptionId.HasValue
            || sourceInvoice.Purpose is not (InvoicePurpose.InitialSubscription
                or InvoicePurpose.SubscriptionRenewal
                or InvoicePurpose.SubscriptionUpgrade))
        {
            return new EntitlementTerminationResult(
                false, "WithheldNonSubscriptionInvoice", sourceInvoice.TenantSubscriptionId, sourceInvoice.Id,
                sourceInvoice.FundedEntitlementId, null,
                $"Invoice purpose '{sourceInvoice.Purpose}' does not fund a subscription entitlement.");
        }

        if (!sourceInvoice.FundedEntitlementId.HasValue)
        {
            return new EntitlementTerminationResult(
                false, "WithheldLegacyMissingProvenance", sourceInvoice.TenantSubscriptionId, sourceInvoice.Id,
                null, null,
                "Source invoice lacks an authoritative FundedEntitlementId (legacy/unprovenanced record); entitlement termination withheld.");
        }

        var fundedEntitlementId = sourceInvoice.FundedEntitlementId.Value;
        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == sourceInvoice.TenantSubscriptionId.Value, ct);

        if (sub is null || sub.TenantId != expectedTenantId)
        {
            return new EntitlementTerminationResult(
                false, "WithheldSubscriptionNotFound", sourceInvoice.TenantSubscriptionId, sourceInvoice.Id,
                fundedEntitlementId, null,
                "Associated subscription was not found for this tenant.");
        }

        if (sub.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue))
        {
            return new EntitlementTerminationResult(
                false, "WithheldSubscriptionNotActive", sub.Id, sourceInvoice.Id,
                fundedEntitlementId, sub.CurrentEntitlementId,
                $"Subscription is in '{sub.Status}' status and cannot be terminated.");
        }

        if (sub.CurrentEntitlementId != fundedEntitlementId)
        {
            return new EntitlementTerminationResult(
                false, "WithheldHistoricalEntitlement", sub.Id, sourceInvoice.Id,
                fundedEntitlementId, sub.CurrentEntitlementId,
                $"Source invoice funded historical entitlement '{fundedEntitlementId}', which differs from current entitlement '{sub.CurrentEntitlementId}'.");
        }

        if (cancellationSource is SubscriptionCancellationSource.FinancialRefundReversal or SubscriptionCancellationSource.FinancialDisputeReversal)
        {
            var termHistory = sub.TerminateByFinancialReversal(
                cancellationSource.Value,
                sourceInvoice.Id,
                triggerPaymentId,
                triggerDisputeId,
                triggerRefundId,
                cancellationReason,
                actorUserId);
            context.TenantSubscriptionTermHistories.Add(termHistory);
        }
        else
        {
            sub.Cancel(cancellationReason);
            sub.SetAutoRenew(false);
        }

        return new EntitlementTerminationResult(
            true, "Terminated", sub.Id, sourceInvoice.Id,
            fundedEntitlementId, sub.CurrentEntitlementId,
            $"Terminated current entitlement '{sub.CurrentEntitlementId}'.");
    }

    public static async Task<EntitlementTerminationResult> EvaluateAndTerminateOnInvoiceFundingReversalAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        Guid expectedTenantId,
        string cancellationReason,
        CancellationToken ct,
        SubscriptionCancellationSource? cancellationSource = null,
        Guid? triggerPaymentId = null,
        Guid? triggerDisputeId = null,
        Guid? triggerRefundId = null,
        string? actorUserId = null)
    {
        if (invoice.Total <= 0m)
        {
            return new EntitlementTerminationResult(
                false, "WithheldZeroTotalInvoice", invoice.TenantSubscriptionId, invoice.Id,
                invoice.FundedEntitlementId, null,
                "Invoice total is zero; entitlement termination withheld.");
        }

        var summary = await EvaluateInvoiceFundingReversalSummaryAsync(context, invoice, ct, recordDiscrepancies: true);

        if (summary.TotalAuthoritativeFunding <= 0m)
        {
            return new EntitlementTerminationResult(
                false, "WithheldNoAuthoritativeFunding", invoice.TenantSubscriptionId, invoice.Id,
                invoice.FundedEntitlementId, null,
                "Invoice has no authoritative payment or account-credit funding; entitlement termination withheld.",
                summary.HasUnresolvedFinancialAmbiguity);
        }

        if (summary.HasUnresolvedFinancialAmbiguity && (summary.TotalProvableReversal < invoice.Total || summary.RemainingNetFunding > 0m))
        {
            return new EntitlementTerminationResult(
                false, "WithheldAmbiguousReversalOverlap", invoice.TenantSubscriptionId, invoice.Id,
                invoice.FundedEntitlementId, null,
                $"Ambiguous reversal overlap on invoice ({summary.TotalProvableReversal:0.00} provable vs {invoice.Total:0.00} total); entitlement termination withheld pending reconciliation.",
                HasUnresolvedFinancialAmbiguity: true);
        }

        if (summary.TotalProvableReversal < invoice.Total || summary.RemainingNetFunding > 0m)
        {
            return new EntitlementTerminationResult(
                false, "WithheldPartialFundingReversal", invoice.TenantSubscriptionId, invoice.Id,
                invoice.FundedEntitlementId, null,
                $"Confirmed funding reversal on invoice ({summary.TotalProvableReversal:0.00}) leaves net funding ({summary.RemainingNetFunding:0.00}) against invoice total ({invoice.Total:0.00}; paymentFunding={summary.PaymentFunding:0.00}, creditFunding={summary.CreditFunding:0.00}); partial funding reversal preserves access.",
                summary.HasUnresolvedFinancialAmbiguity);
        }

        var termination = await EvaluateAndTerminateEntitlementAsync(
            context,
            invoice,
            expectedTenantId,
            cancellationReason,
            ct,
            cancellationSource,
            triggerPaymentId,
            triggerDisputeId,
            triggerRefundId,
            actorUserId);

        return termination with { HasUnresolvedFinancialAmbiguity = summary.HasUnresolvedFinancialAmbiguity };
    }

    public static async Task<InvoiceFundingReversalSummary> EvaluateInvoiceFundingReversalSummaryAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        CancellationToken ct,
        bool recordDiscrepancies = true)
    {

        var paymentAllocations = await context.BillingPaymentAllocations
            .AsNoTracking()
            .Where(a => a.InvoiceId == invoice.Id
                && a.TenantId == invoice.TenantId
                && a.Environment == invoice.Environment
                && a.Currency == invoice.Currency
                && (a.Payment.Status == PaymentStatus.Succeeded
                    || a.Payment.Status == PaymentStatus.PartiallyRefunded
                    || a.Payment.Status == PaymentStatus.Refunded))
            .Select(a => new
            {
                a.PaymentId,
                PaymentAmount = a.Payment.Amount,
                a.AllocatedAmount
            })
            .ToListAsync(ct);

        var fundingByPayment = paymentAllocations
            .GroupBy(a => a.PaymentId)
            .Select(g => new
            {
                PaymentId = g.Key,
                PaymentAmount = g.First().PaymentAmount,
                AllocatedToInvoice = BillingMoney.Round(g.Sum(x => x.AllocatedAmount))
            })
            .ToList();

        var creditFunding = BillingMoney.Round(
            await context.TenantAccountCreditLedgerEntries
                .AsNoTracking()
                .Where(e => e.TenantId == invoice.TenantId
                    && e.Environment == invoice.Environment
                    && e.Currency == invoice.Currency
                    && e.SourceType == AccountCreditSourceType.InvoiceApplication
                    && e.ReferenceType == "BillingInvoice"
                    && e.ReferenceId == invoice.Id
                    && e.AmountDelta < 0m)
                .SumAsync(e => (decimal?)(-e.AmountDelta), ct) ?? 0m);

        var paymentFunding = BillingMoney.Round(fundingByPayment.Sum(p => p.AllocatedToInvoice));
        var totalAuthoritativeFunding = BillingMoney.Round(paymentFunding + creditFunding);

        if (totalAuthoritativeFunding <= 0m)
        {
            return new InvoiceFundingReversalSummary(0m, 0m, 0m, 0m, 0m, false, false);
        }

        var paymentIds = fundingByPayment.Select(p => p.PaymentId).ToList();

        var confirmedRefunds = paymentIds.Count == 0
            ? []
            : await context.BillingRefunds
                .AsNoTracking()
                .Where(r => paymentIds.Contains(r.PaymentId)
                    && r.TenantId == invoice.TenantId
                    && r.Environment == invoice.Environment
                    && r.Currency == invoice.Currency
                    && r.Status == RefundStatus.Confirmed)
                .Select(r => new { r.Id, r.PaymentId, r.InvoiceId, r.Amount })
                .ToListAsync(ct);

        var lostDisputes = paymentIds.Count == 0
            ? []
            : await context.PaymentDisputes
                .AsNoTracking()
                .Where(d => paymentIds.Contains(d.PaymentId)
                    && d.TenantId == invoice.TenantId
                    && d.Environment == invoice.Environment
                    && d.Currency == invoice.Currency
                    && d.Status == DisputeStatus.Lost)
                .Select(d => new
                {
                    d.Id,
                    d.PaymentId,
                    d.DisputedAmount,
                    d.ReversalAccountingMode,
                    d.OverlappingRefundId,
                    d.OverlappingDisputeId,
                    d.OverlappingAmount,
                    d.AccountingEvidenceSource,
                    d.AccountingEvidenceReference,
                    d.ResolvedAtUtc
                })
                .ToListAsync(ct);

        decimal totalProvableReversal = 0m;
        var overReversalWarnings = new List<(Guid PaymentId, decimal PaymentAmount, decimal AuthoritativeReversal)>();
        var ambiguousOverlapWarnings = new List<string>();

        foreach (var p in fundingByPayment)
        {
            var alloc = p.AllocatedToInvoice;
            var otherPortion = Math.Max(0m, BillingMoney.Round(p.PaymentAmount - alloc));

            var refundsOnP = confirmedRefunds.Where(r => r.PaymentId == p.PaymentId).ToList();
            var totalConfirmedRefundsOnP = BillingMoney.Round(refundsOnP.Sum(r => r.Amount));
            var explicitRefundsOnI = BillingMoney.Round(refundsOnP.Where(r => r.InvoiceId == invoice.Id).Sum(r => r.Amount));
            var otherExplicitRefundsOnP = BillingMoney.Round(refundsOnP.Where(r => r.InvoiceId.HasValue && r.InvoiceId != invoice.Id).Sum(r => r.Amount));
            var unlinkedRefundsOnP = BillingMoney.Round(refundsOnP.Where(r => r.InvoiceId == null).Sum(r => r.Amount));

            var disputesOnP = lostDisputes.Where(d => d.PaymentId == p.PaymentId).ToList();
            var hasMultipleReversalsOnP = (totalConfirmedRefundsOnP > 0m ? 1 : 0) + disputesOnP.Count > 1;

            var verifiedIndependentDisputes = new List<(Guid Id, decimal DisputedAmount)>();
            var unverifiedOrUnclassifiedDisputes = new List<(Guid Id, decimal DisputedAmount)>();
            var overlappingDisputes = disputesOnP
                .Where(d => d.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal)
                .OrderBy(d => d.ResolvedAtUtc ?? DateTime.MaxValue)
                .ThenBy(d => d.Id)
                .ToList();

            foreach (var d in disputesOnP)
            {
                if (d.ReversalAccountingMode == DisputeReversalAccountingMode.Independent)
                {
                    var hasEvidence = d.AccountingEvidenceSource.IsSupportedAttestationSource()
                        && !string.IsNullOrWhiteSpace(d.AccountingEvidenceReference);
                    if (!hasMultipleReversalsOnP || hasEvidence)
                        verifiedIndependentDisputes.Add((d.Id, d.DisputedAmount));
                    else
                        unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                }
                else if (d.ReversalAccountingMode == DisputeReversalAccountingMode.Unclassified)
                {
                    unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                }
            }

            var paymentHasAmbiguousOverlap = false;
            decimal soleUnclassifiedAmount = 0m;

            // Single-reversal unambiguous fast path: sole unclassified lost dispute with no refunds or other lost disputes.
            if (unverifiedOrUnclassifiedDisputes.Count == 1
                && totalConfirmedRefundsOnP == 0m
                && verifiedIndependentDisputes.Count == 0
                && overlappingDisputes.Count == 0)
            {
                soleUnclassifiedAmount = unverifiedOrUnclassifiedDisputes[0].DisputedAmount;
            }
            else if (unverifiedOrUnclassifiedDisputes.Count > 0)
            {
                paymentHasAmbiguousOverlap = true;
                ambiguousOverlapWarnings.Add(
                    $"Payment {p.PaymentId} has {unverifiedOrUnclassifiedDisputes.Count} unclassified or unverified lost dispute(s) alongside other reversals.");
            }

            var independentDisputeSum = BillingMoney.Round(verifiedIndependentDisputes.Sum(d => d.DisputedAmount) + soleUnclassifiedAmount);

            // Track remaining overlappable capacity per target refund and non-overlapping root lost dispute.
            var remainingRefundCap = refundsOnP.ToDictionary(r => r.Id, r => r.Amount);
            var remainingDisputeCap = disputesOnP
                .Where(d => d.ReversalAccountingMode != DisputeReversalAccountingMode.OverlapsExistingReversal)
                .ToDictionary(d => d.Id, d => d.DisputedAmount);

            decimal netIncrementalFromOverlapping = 0m;
            foreach (var d in overlappingDisputes)
            {
                var hasEvidence = d.AccountingEvidenceSource.IsSupportedAttestationSource()
                    && !string.IsNullOrWhiteSpace(d.AccountingEvidenceReference);
                if (!hasEvidence)
                {
                    paymentHasAmbiguousOverlap = true;
                    unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                    ambiguousOverlapWarnings.Add($"Overlapping dispute {d.Id} on payment {p.PaymentId} lacks authoritative evidence.");
                    continue;
                }

                if (d.OverlappingRefundId.HasValue == d.OverlappingDisputeId.HasValue)
                {
                    paymentHasAmbiguousOverlap = true;
                    unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                    ambiguousOverlapWarnings.Add($"Overlapping dispute {d.Id} on payment {p.PaymentId} must reference exactly one refund or dispute.");
                    continue;
                }

                decimal requestedOverlap;
                if (d.OverlappingRefundId.HasValue)
                {
                    var refRefund = refundsOnP.FirstOrDefault(r => r.Id == d.OverlappingRefundId.Value);
                    if (refRefund is null)
                    {
                        paymentHasAmbiguousOverlap = true;
                        unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                        ambiguousOverlapWarnings.Add(
                            $"Dispute {d.Id} references missing/unconfirmed refund {d.OverlappingRefundId.Value} on payment {p.PaymentId}.");
                        continue;
                    }

                    requestedOverlap = d.OverlappingAmount.HasValue
                        ? BillingMoney.Round(d.OverlappingAmount.Value)
                        : Math.Min(d.DisputedAmount, refRefund.Amount);

                    if (requestedOverlap <= 0m
                        || requestedOverlap > d.DisputedAmount
                        || requestedOverlap > refRefund.Amount
                        || requestedOverlap > remainingRefundCap[refRefund.Id])
                    {
                        paymentHasAmbiguousOverlap = true;
                        unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                        ambiguousOverlapWarnings.Add(
                            $"Dispute {d.Id} overlapping amount ({requestedOverlap:0.00}) exceeds remaining overlappable capacity ({remainingRefundCap[refRefund.Id]:0.00}) on refund {refRefund.Id}.");
                        continue;
                    }

                    remainingRefundCap[refRefund.Id] = BillingMoney.Round(remainingRefundCap[refRefund.Id] - requestedOverlap);
                }
                else
                {
                    var targetDisputeId = d.OverlappingDisputeId!.Value;
                    var refDisp = disputesOnP.FirstOrDefault(x => x.Id == targetDisputeId);
                    if (refDisp is null || refDisp.Id == d.Id || refDisp.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal)
                    {
                        paymentHasAmbiguousOverlap = true;
                        unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                        ambiguousOverlapWarnings.Add(
                            $"Dispute {d.Id} references invalid, missing, or chained overlapping dispute {targetDisputeId} on payment {p.PaymentId}.");
                        continue;
                    }

                    requestedOverlap = d.OverlappingAmount.HasValue
                        ? BillingMoney.Round(d.OverlappingAmount.Value)
                        : Math.Min(d.DisputedAmount, refDisp.DisputedAmount);

                    if (requestedOverlap <= 0m
                        || requestedOverlap > d.DisputedAmount
                        || requestedOverlap > refDisp.DisputedAmount
                        || requestedOverlap > remainingDisputeCap[refDisp.Id])
                    {
                        paymentHasAmbiguousOverlap = true;
                        unverifiedOrUnclassifiedDisputes.Add((d.Id, d.DisputedAmount));
                        ambiguousOverlapWarnings.Add(
                            $"Dispute {d.Id} overlapping amount ({requestedOverlap:0.00}) exceeds remaining overlappable capacity ({remainingDisputeCap[refDisp.Id]:0.00}) on dispute {refDisp.Id}.");
                        continue;
                    }

                    remainingDisputeCap[refDisp.Id] = BillingMoney.Round(remainingDisputeCap[refDisp.Id] - requestedOverlap);
                }

                netIncrementalFromOverlapping = BillingMoney.Round(
                    netIncrementalFromOverlapping + Math.Max(0m, BillingMoney.Round(d.DisputedAmount - requestedOverlap)));
            }

            var authoritativeDisputeTotalOnP = BillingMoney.Round(independentDisputeSum + netIncrementalFromOverlapping);
            var rawAuthoritativeTotalOnP = BillingMoney.Round(totalConfirmedRefundsOnP + authoritativeDisputeTotalOnP);

            if (rawAuthoritativeTotalOnP > p.PaymentAmount)
            {
                overReversalWarnings.Add((p.PaymentId, p.PaymentAmount, rawAuthoritativeTotalOnP));
            }

            var remainingOtherPortion = Math.Max(0m, BillingMoney.Round(otherPortion - otherExplicitRefundsOnP));
            var paymentLevelAuthoritativeReversals = BillingMoney.Round(unlinkedRefundsOnP + authoritativeDisputeTotalOnP);
            var provablePaymentLevelOnI = Math.Max(0m, BillingMoney.Round(paymentLevelAuthoritativeReversals - remainingOtherPortion));
            var authoritativeReversalOnI = Math.Min(alloc, BillingMoney.Round(explicitRefundsOnI + provablePaymentLevelOnI));

            if (paymentHasAmbiguousOverlap && unverifiedOrUnclassifiedDisputes.Count > 0)
            {
                // Even if unclassified/unverified disputes overlap maximally, at least the largest single dispute is provable.
                var maxUnverified = unverifiedOrUnclassifiedDisputes.Max(d => d.DisputedAmount);
                var minProvableOnI = Math.Min(
                    alloc,
                    Math.Max(
                        authoritativeReversalOnI,
                        Math.Max(0m, BillingMoney.Round(maxUnverified - remainingOtherPortion))));
                totalProvableReversal = BillingMoney.Round(totalProvableReversal + minProvableOnI);
            }
            else
            {
                totalProvableReversal = BillingMoney.Round(totalProvableReversal + authoritativeReversalOnI);
            }
        }

        if (recordDiscrepancies && overReversalWarnings.Count > 0)
        {
            var firstOver = overReversalWarnings[0];
            await EnsureReversalReconciliationDiscrepancyAsync(
                context,
                invoice,
                firstOver.PaymentId,
                ReconciliationDiscrepancyType.AmountMismatch,
                $"[OverReversal:{invoice.InvoiceNumber}]",
                $"Authoritative reversals ({firstOver.AuthoritativeReversal:0.00}) exceed payment amount ({firstOver.PaymentAmount:0.00}) on payment {firstOver.PaymentId}.",
                firstOver.PaymentAmount,
                firstOver.AuthoritativeReversal,
                ct);
        }

        if (recordDiscrepancies && ambiguousOverlapWarnings.Count > 0)
        {
            await EnsureReversalReconciliationDiscrepancyAsync(
                context,
                invoice,
                fundingByPayment.FirstOrDefault()?.PaymentId,
                ReconciliationDiscrepancyType.StatusMismatch,
                $"[AmbiguousReversal:{invoice.InvoiceNumber}]",
                string.Join(" ", ambiguousOverlapWarnings),
                invoice.Total,
                totalProvableReversal,
                ct);
        }

        var remainingNetFunding = BillingMoney.Round(Math.Max(0m, totalAuthoritativeFunding - totalProvableReversal));
        return new InvoiceFundingReversalSummary(
            paymentFunding,
            creditFunding,
            totalAuthoritativeFunding,
            totalProvableReversal,
            remainingNetFunding,
            HasUnresolvedFinancialAmbiguity: ambiguousOverlapWarnings.Count > 0,
            HasOverReversal: overReversalWarnings.Count > 0);
    }

    private static async Task EnsureReversalReconciliationDiscrepancyAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        Guid? paymentId,
        ReconciliationDiscrepancyType discrepancyType,
        string prefix,
        string reason,
        decimal expectedAmount,
        decimal observedAmount,
        CancellationToken ct)
    {
        var existingOpen = await context.ReconciliationDiscrepancies
            .AsNoTracking()
            .AnyAsync(d => d.TenantId == invoice.TenantId
                && d.Environment == invoice.Environment
                && d.DiscrepancyType == discrepancyType
                && d.Status == ReconciliationDiscrepancyStatus.Open
                && d.Summary.StartsWith(prefix), ct);

        if (existingOpen)
            return;

        var nowUtc = DateTime.UtcNow;
        var rawSummary = $"{prefix} {reason}";
        var summary = rawSummary.Length <= 500 ? rawSummary : rawSummary[..500];

        var run = ReconciliationRun.Start(invoice.Environment, "reversal-accounting", nowUtc, nowUtc, null);
        var discrepancy = run.AddDiscrepancy(
            invoice.TenantId,
            paymentId,
            invoice.InvoiceNumber,
            discrepancyType,
            expectedAmount,
            observedAmount,
            invoice.Currency,
            summary);
        run.Complete(1, 1);

        context.ReconciliationRuns.Add(run);
        context.ReconciliationDiscrepancies.Add(discrepancy);
    }

    public static async Task ResolveClearedAmbiguousDiscrepanciesAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        string resolutionNotes,
        string? actorUserId,
        CancellationToken ct)
    {
        var prefix = $"[AmbiguousReversal:{invoice.InvoiceNumber}]";
        var openDiscrepancies = await context.ReconciliationDiscrepancies
            .Where(d => d.TenantId == invoice.TenantId
                && d.Environment == invoice.Environment
                && d.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch
                && d.Status == ReconciliationDiscrepancyStatus.Open
                && d.Summary.StartsWith(prefix))
            .ToListAsync(ct);

        foreach (var discrepancy in openDiscrepancies)
        {
            discrepancy.Resolve(dismiss: false, resolutionNotes, actorUserId);
        }
    }

    public static Task<EntitlementTerminationResult> EvaluateAndTerminateOnConfirmedInvoiceRefundAsync(
        IApplicationDbContext context,
        BillingInvoice invoice,
        Guid expectedTenantId,
        string cancellationReason,
        CancellationToken ct,
        Guid? triggerPaymentId = null,
        Guid? triggerRefundId = null,
        string? actorUserId = null)
        => EvaluateAndTerminateOnInvoiceFundingReversalAsync(
            context,
            invoice,
            expectedTenantId,
            cancellationReason,
            ct,
            cancellationSource: triggerRefundId.HasValue ? SubscriptionCancellationSource.FinancialRefundReversal : null,
            triggerPaymentId: triggerPaymentId,
            triggerDisputeId: null,
            triggerRefundId: triggerRefundId,
            actorUserId: actorUserId);

    public static async Task<ManualRestorationEligibilityResult> EvaluateManualRestorationEligibilityAsync(
        IApplicationDbContext context,
        PaymentDispute dispute,
        Tenant? tenant,
        BillingInvoice invoice,
        TenantSubscription? sub,
        DateTime nowUtc,
        CancellationToken ct)
    {
        if (dispute.Status != DisputeStatus.Lost)
            return new ManualRestorationEligibilityResult(false, "Dispute is not in Lost status.", 0m);

        if (tenant is null || tenant.IsDeleted || tenant.Status == TenantStatus.Suspended)
            return new ManualRestorationEligibilityResult(false, "Tenant is deleted or suspended.", 0m);

        if (invoice.TenantId != dispute.TenantId
            || invoice.Environment != dispute.Environment
            || !string.Equals(invoice.Currency, dispute.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return new ManualRestorationEligibilityResult(false, "Invoice tenant, environment, or currency does not match the dispute.", 0m);
        }

        if (!invoice.TenantSubscriptionId.HasValue || sub is null || sub.Id != invoice.TenantSubscriptionId.Value || sub.TenantId != dispute.TenantId)
            return new ManualRestorationEligibilityResult(false, "Associated subscription was not found for this tenant.", 0m);

        if (!invoice.FundedEntitlementId.HasValue)
            return new ManualRestorationEligibilityResult(false, "Invoice does not have an authoritative FundedEntitlementId.", 0m);

        if (sub.Status != SubscriptionStatus.Canceled)
            return new ManualRestorationEligibilityResult(false, $"Subscription is '{sub.Status}', not Canceled.", 0m);

        if (sub.CancellationSource is not (SubscriptionCancellationSource.FinancialDisputeReversal or SubscriptionCancellationSource.FinancialRefundReversal))
        {
            return new ManualRestorationEligibilityResult(
                false,
                $"Subscription cancellation source '{sub.CancellationSource}' is not an authoritative financial reversal termination.",
                0m);
        }

        if (!sub.CanceledEntitlementId.HasValue
            || sub.CanceledEntitlementId.Value != sub.CurrentEntitlementId
            || sub.CanceledEntitlementId.Value != invoice.FundedEntitlementId.Value)
        {
            return new ManualRestorationEligibilityResult(
                false,
                "Canceled entitlement provenance does not match the current entitlement and invoice FundedEntitlementId.",
                0m);
        }

        if (!sub.CancellationInvoiceId.HasValue || sub.CancellationInvoiceId.Value != invoice.Id)
        {
            return new ManualRestorationEligibilityResult(
                false,
                "Subscription cancellation invoice provenance does not match this invoice.",
                0m);
        }

        if (!sub.LastFinancialTerminationAtUtc.HasValue)
        {
            return new ManualRestorationEligibilityResult(
                false,
                "Subscription lacks authoritative LastFinancialTerminationAtUtc provenance.",
                0m);
        }

        if (sub.CancellationSource == SubscriptionCancellationSource.FinancialDisputeReversal && !sub.CancellationTriggerDisputeId.HasValue)
        {
            return new ManualRestorationEligibilityResult(
                false,
                "Subscription lacks CancellationTriggerDisputeId provenance.",
                0m);
        }

        if (sub.CancellationSource == SubscriptionCancellationSource.FinancialRefundReversal && !sub.CancellationTriggerRefundId.HasValue)
        {
            return new ManualRestorationEligibilityResult(
                false,
                "Subscription lacks CancellationTriggerRefundId provenance.",
                0m);
        }

        var hasSubsequentCorrection = await context.PaymentDisputeAccountingHistories
            .AsNoTracking()
            .AnyAsync(h => h.DisputeId == dispute.Id
                && h.TenantId == dispute.TenantId
                && h.Environment == dispute.Environment
                && h.RecordedAtUtc >= sub.LastFinancialTerminationAtUtc.Value, ct);

        if (!hasSubsequentCorrection)
        {
            return new ManualRestorationEligibilityResult(
                false,
                "No accounting correction has been recorded after the financial termination.",
                0m);
        }

        if (sub.EndDate <= nowUtc)
            return new ManualRestorationEligibilityResult(false, "Subscription period has already expired.", 0m);

        var hasConflictingOrNewerSub = await context.TenantSubscriptions
            .AsNoTracking()
            .AnyAsync(s => s.TenantId == sub.TenantId
                && s.Id != sub.Id
                && (s.Status == SubscriptionStatus.Active
                    || s.Status == SubscriptionStatus.Trialing
                    || s.CreatedAt > sub.CreatedAt), ct);

        if (hasConflictingOrNewerSub)
            return new ManualRestorationEligibilityResult(false, "Tenant already has an active, trialing, or newer subscription.", 0m);

        var summary = await EvaluateInvoiceFundingReversalSummaryAsync(context, invoice, ct, recordDiscrepancies: false);
        if (summary.HasUnresolvedFinancialAmbiguity)
            return new ManualRestorationEligibilityResult(false, "Financial reversal ambiguity remains unresolved on this invoice.", summary.RemainingNetFunding);

        if (summary.RemainingNetFunding <= 0m)
            return new ManualRestorationEligibilityResult(false, "Invoice funding remains fully reversed.", summary.RemainingNetFunding);

        return new ManualRestorationEligibilityResult(true, null, summary.RemainingNetFunding);
    }

    public static async Task<bool> TerminateSubscriptionIfCurrentPeriodAsync(
        IApplicationDbContext context,
        Guid subscriptionId,
        BillingInvoice? sourceInvoice,
        string cancellationReason,
        CancellationToken ct,
        DateTime? fallbackPaymentTimestampUtc = null)
    {
        if (sourceInvoice is null || sourceInvoice.TenantSubscriptionId != subscriptionId)
            return false;

        var result = await EvaluateAndTerminateEntitlementAsync(
            context,
            sourceInvoice,
            sourceInvoice.TenantId,
            cancellationReason,
            ct);

        return result.Terminated;
    }

    public static string ComputeRequestFingerprint(params object?[] parts)
    {
        var encoded = parts.Select(p => p switch
        {
            null => new { t = "null", v = (string?)null },
            decimal d => new { t = "dec", v = (string?)d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) },
            bool b => new { t = "bool", v = (string?)(b ? "true" : "false") },
            Guid g => new { t = "guid", v = (string?)g.ToString("D") },
            Enum e => new { t = "enum", v = (string?)e.ToString() },
            string s => new { t = "str", v = (string?)s.Trim() },
            _ => new { t = "obj", v = (string?)(p.ToString() ?? string.Empty) }
        });
        var json = System.Text.Json.JsonSerializer.Serialize(encoded);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return $"v2:{Convert.ToHexString(bytes)}";
    }

    public static string ComputeLegacyV1RequestFingerprint(params object?[] parts)
    {
        var canonical = string.Join("|", parts.Select(p => p switch
        {
            null => string.Empty,
            decimal d => d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            string s => s.Trim(),
            _ => p.ToString() ?? string.Empty
        }));
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes);
    }

    public static bool IsV2RequestFingerprint(string? persistedFingerprint)
        => !string.IsNullOrWhiteSpace(persistedFingerprint)
           && persistedFingerprint.StartsWith("v2:", StringComparison.Ordinal);

    public static bool MatchesRequestFingerprint(string? persistedFingerprint, params object?[] parts)
    {
        if (string.IsNullOrWhiteSpace(persistedFingerprint))
            return false;

        if (persistedFingerprint.StartsWith("v2:", StringComparison.Ordinal))
            return string.Equals(persistedFingerprint, ComputeRequestFingerprint(parts), StringComparison.Ordinal);

        return string.Equals(persistedFingerprint, ComputeLegacyV1RequestFingerprint(parts), StringComparison.Ordinal);
    }
}
