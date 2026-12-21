namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Financial invoice aggregate owned by a Tenant. Distinct from subscription entitlements and payment collections.
/// Once issued, commercial terms and totals are immutable; corrections use Void or linked CreditNotes.
/// </summary>
public class BillingInvoice
{
    private readonly List<BillingInvoiceLineItem> _lineItems = [];

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? TenantSubscriptionId { get; private set; }
    public Guid? IntendedBaseEntitlementId { get; private set; }
    public Guid? FundedEntitlementId { get; private set; }
    public string InvoiceNumber { get; private set; } = null!;
    public InvoiceStatus Status { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public BillingWorkflowType WorkflowType { get; private set; }
    public InvoicePurpose Purpose { get; private set; } = InvoicePurpose.ManualBilling;
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;

    public decimal Subtotal { get; private set; }
    public decimal DiscountTotal { get; private set; }
    public decimal TaxableAmount { get; private set; }
    public decimal TaxTotal { get; private set; }
    public decimal Total { get; private set; }
    public decimal AmountPaid { get; private set; }
    public decimal OutstandingBalance { get; private set; }

    public bool IsTaxInclusive { get; private set; }
    public decimal TaxRateSnapshot { get; private set; }
    public int? PaymentTermsDaysSnapshot { get; private set; }
    public int? SettingsVersionSnapshot { get; private set; }

    public string TenantNameSnapshot { get; private set; } = null!;
    public string? TenantEmailSnapshot { get; private set; }
    public string? TenantPhoneSnapshot { get; private set; }
    public string? TenantAddressSnapshot { get; private set; }
    public string? PlanNameSnapshot { get; private set; }
    public DateTime? BillingPeriodStartUtc { get; private set; }
    public DateTime? BillingPeriodEndUtc { get; private set; }

    public string? IssuerNameEnSnapshot { get; private set; }
    public string? IssuerNameArSnapshot { get; private set; }
    public string? IssuerAddressEnSnapshot { get; private set; }
    public string? IssuerAddressArSnapshot { get; private set; }
    public string? IssuerCommercialRegSnapshot { get; private set; }
    public string? IssuerTaxRegSnapshot { get; private set; }
    public string? IssuerEmailSnapshot { get; private set; }
    public string? IssuerPhoneSnapshot { get; private set; }

    public DateTime? IssuedAtUtc { get; private set; }
    public DateTime? DueAtUtc { get; private set; }
    public DateTime? PaidAtUtc { get; private set; }
    public DateTime? VoidedAtUtc { get; private set; }
    public string? VoidReason { get; private set; }
    public string? Notes { get; private set; }
    public string? InternalNotes { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? RequestFingerprint { get; private set; }

    public string? CreatedByUserId { get; private set; }
    public string? IssuedByUserId { get; private set; }
    public string? VoidedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public TenantSubscription? TenantSubscription { get; private set; }
    public IReadOnlyCollection<BillingInvoiceLineItem> LineItems => _lineItems.AsReadOnly();

    private BillingInvoice() { }

    public static BillingInvoice CreateDraft(
        Guid tenantId,
        string invoiceNumber,
        string tenantNameSnapshot,
        BillingEnvironment environment,
        BillingWorkflowType workflowType,
        string? currency = null,
        Guid? tenantSubscriptionId = null,
        string? planNameSnapshot = null,
        DateTime? billingPeriodStartUtc = null,
        DateTime? billingPeriodEndUtc = null,
        bool isTaxInclusive = true,
        decimal taxRateSnapshot = 0m,
        DateTime? dueAtUtc = null,
        string? notes = null,
        string? createdByUserId = null,
        InvoicePurpose purpose = InvoicePurpose.ManualBilling,
        string? tenantEmailSnapshot = null,
        string? tenantPhoneSnapshot = null,
        string? tenantAddressSnapshot = null,
        string? internalNotes = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null,
        Guid? intendedBaseEntitlementId = null)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (intendedBaseEntitlementId.HasValue && intendedBaseEntitlementId.Value == Guid.Empty)
            throw new ArgumentException("IntendedBaseEntitlementId cannot be empty.", nameof(intendedBaseEntitlementId));
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException("Invoice number is required.", nameof(invoiceNumber));
        if (string.IsNullOrWhiteSpace(tenantNameSnapshot))
            throw new ArgumentException("Tenant name snapshot is required.", nameof(tenantNameSnapshot));
        if (taxRateSnapshot < 0m || taxRateSnapshot > 100m)
            throw new ArgumentOutOfRangeException(nameof(taxRateSnapshot), "Tax rate must be between 0 and 100.");

        return new BillingInvoice
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TenantSubscriptionId = tenantSubscriptionId,
            IntendedBaseEntitlementId = intendedBaseEntitlementId,
            InvoiceNumber = invoiceNumber.Trim(),
            Status = InvoiceStatus.Draft,
            Environment = environment,
            WorkflowType = workflowType,
            Purpose = purpose,
            Currency = BillingMoney.NormalizeCurrency(currency),
            Subtotal = 0m,
            DiscountTotal = 0m,
            TaxableAmount = 0m,
            TaxTotal = 0m,
            Total = 0m,
            AmountPaid = 0m,
            OutstandingBalance = 0m,
            IsTaxInclusive = isTaxInclusive,
            TaxRateSnapshot = BillingMoney.Round(taxRateSnapshot),
            TenantNameSnapshot = tenantNameSnapshot.Trim(),
            TenantEmailSnapshot = NormalizeOptional(tenantEmailSnapshot),
            TenantPhoneSnapshot = NormalizeOptional(tenantPhoneSnapshot),
            TenantAddressSnapshot = NormalizeOptional(tenantAddressSnapshot),
            PlanNameSnapshot = NormalizeOptional(planNameSnapshot),
            BillingPeriodStartUtc = billingPeriodStartUtc,
            BillingPeriodEndUtc = billingPeriodEndUtc,
            DueAtUtc = dueAtUtc,
            Notes = NormalizeOptional(notes),
            InternalNotes = NormalizeOptional(internalNotes),
            IdempotencyKey = NormalizeOptional(idempotencyKey),
            RequestFingerprint = NormalizeOptional(requestFingerprint),
            CreatedByUserId = NormalizeOptional(createdByUserId),
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateDraftMetadata(
        BillingWorkflowType workflowType,
        InvoicePurpose purpose,
        DateTime? billingPeriodStartUtc,
        DateTime? billingPeriodEndUtc,
        DateTime? dueAtUtc,
        string? notes,
        string? internalNotes,
        bool isTaxInclusive,
        decimal taxRateSnapshot)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot modify metadata after an invoice has left Draft status.");
        if (taxRateSnapshot < 0m || taxRateSnapshot > 100m)
            throw new ArgumentOutOfRangeException(nameof(taxRateSnapshot), "Tax rate must be between 0 and 100.");

        WorkflowType = workflowType;
        Purpose = purpose;
        BillingPeriodStartUtc = billingPeriodStartUtc;
        BillingPeriodEndUtc = billingPeriodEndUtc;
        DueAtUtc = dueAtUtc;
        Notes = NormalizeOptional(notes);
        InternalNotes = NormalizeOptional(internalNotes);
        IsTaxInclusive = isTaxInclusive;
        TaxRateSnapshot = BillingMoney.Round(taxRateSnapshot);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void ClearLineItemsForDraft()
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot clear line items after an invoice has left Draft status.");

        _lineItems.Clear();
        RecalculateDraftTotals();
    }

    public void ApplyCalculatedTotals(decimal subtotal, decimal discountTotal, decimal taxableAmount, decimal taxTotal, decimal total)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot recalculate totals after an invoice has left Draft status.");

        Subtotal = BillingMoney.RequireNonNegative(subtotal, nameof(subtotal));
        DiscountTotal = BillingMoney.RequireNonNegative(discountTotal, nameof(discountTotal));
        TaxableAmount = BillingMoney.RequireNonNegative(taxableAmount, nameof(taxableAmount));
        TaxTotal = BillingMoney.RequireNonNegative(taxTotal, nameof(taxTotal));
        Total = BillingMoney.RequireNonNegative(total, nameof(total));
        OutstandingBalance = BillingMoney.Round(Total - AmountPaid);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public BillingInvoiceLineItem AddLineItem(
        string descriptionEn,
        string descriptionAr,
        int quantity,
        decimal unitPrice,
        decimal discountAmount = 0m,
        decimal taxAmount = 0m,
        int? planId = null,
        Guid? planPriceId = null)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot modify line items after an invoice has left Draft status.");

        var item = BillingInvoiceLineItem.Create(
            Id,
            TenantId,
            descriptionEn,
            descriptionAr,
            quantity,
            unitPrice,
            discountAmount,
            taxAmount,
            Currency,
            planId,
            planPriceId,
            _lineItems.Count + 1,
            IsTaxInclusive);

        _lineItems.Add(item);
        RecalculateDraftTotals();
        return item;
    }

    public void Issue(DateTime? issuedAtUtc = null, DateTime? dueAtUtc = null)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException($"Cannot issue invoice in '{Status}' status.");

        var now = issuedAtUtc ?? DateTime.UtcNow;
        IssuedAtUtc = now;
        DueAtUtc = WorkflowType is BillingWorkflowType.Complimentary or BillingWorkflowType.FreePlan
            ? null
            : dueAtUtc ?? DueAtUtc ?? now;
        Status = Total == 0m ? InvoiceStatus.Paid : InvoiceStatus.Unpaid;
        if (Status == InvoiceStatus.Paid)
        {
            PaidAtUtc = now;
        }

        UpdatedAtUtc = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void IssueOfficial(
        string officialInvoiceNumber,
        DateTime issuedAtUtc,
        DateTime? dueAtUtc,
        int? paymentTermsDaysSnapshot,
        int? settingsVersionSnapshot,
        string? issuedByUserId,
        string? issuerNameEnSnapshot,
        string? issuerNameArSnapshot,
        string? issuerAddressEnSnapshot,
        string? issuerAddressArSnapshot,
        string? issuerCommercialRegSnapshot,
        string? issuerTaxRegSnapshot,
        string? issuerEmailSnapshot,
        string? issuerPhoneSnapshot)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException($"Cannot issue invoice in '{Status}' status.");
        if (string.IsNullOrWhiteSpace(officialInvoiceNumber))
            throw new ArgumentException("Official invoice number is required.", nameof(officialInvoiceNumber));

        InvoiceNumber = officialInvoiceNumber.Trim();
        PaymentTermsDaysSnapshot = paymentTermsDaysSnapshot;
        SettingsVersionSnapshot = settingsVersionSnapshot;
        IssuedByUserId = NormalizeOptional(issuedByUserId);
        IssuerNameEnSnapshot = NormalizeOptional(issuerNameEnSnapshot);
        IssuerNameArSnapshot = NormalizeOptional(issuerNameArSnapshot);
        IssuerAddressEnSnapshot = NormalizeOptional(issuerAddressEnSnapshot);
        IssuerAddressArSnapshot = NormalizeOptional(issuerAddressArSnapshot);
        IssuerCommercialRegSnapshot = NormalizeOptional(issuerCommercialRegSnapshot);
        IssuerTaxRegSnapshot = NormalizeOptional(issuerTaxRegSnapshot);
        IssuerEmailSnapshot = NormalizeOptional(issuerEmailSnapshot);
        IssuerPhoneSnapshot = NormalizeOptional(issuerPhoneSnapshot);

        Issue(issuedAtUtc, dueAtUtc);
    }

    public void ApplyAllocation(decimal allocatedAmount, DateTime? paidAtUtc = null)
    {
        if (Status is InvoiceStatus.Draft or InvoiceStatus.Void or InvoiceStatus.Paid)
            throw new InvalidOperationException($"Cannot allocate payment to invoice in '{Status}' status.");

        var amount = BillingMoney.RequirePositive(allocatedAmount, nameof(allocatedAmount));
        if (amount > OutstandingBalance)
            throw new InvalidOperationException("Allocated amount cannot exceed invoice outstanding balance.");

        AmountPaid = BillingMoney.Round(AmountPaid + amount);
        OutstandingBalance = BillingMoney.Round(Total - AmountPaid);

        var now = paidAtUtc ?? DateTime.UtcNow;
        if (OutstandingBalance == 0m)
        {
            Status = InvoiceStatus.Paid;
            PaidAtUtc = now;
        }
        else
        {
            Status = InvoiceStatus.PartiallyPaid;
        }

        UpdatedAtUtc = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkOverdue(DateTime? asOfUtc = null)
    {
        if (Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid))
            throw new InvalidOperationException($"Cannot mark invoice overdue in '{Status}' status.");
        if (OutstandingBalance <= 0m)
            throw new InvalidOperationException("Cannot mark an invoice overdue with zero outstanding balance.");
        var now = asOfUtc ?? DateTime.UtcNow;
        if (!DueAtUtc.HasValue || DueAtUtc.Value > now)
            throw new InvalidOperationException("Cannot mark an invoice overdue before its due date has passed.");

        Status = InvoiceStatus.Overdue;
        UpdatedAtUtc = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Void(string reason, string? voidedByUserId = null)
    {
        if (Status == InvoiceStatus.Void) return;
        if (Status == InvoiceStatus.Draft)
            throw new InvalidOperationException("Draft invoices cannot be voided; delete the draft instead.");
        if (Status == InvoiceStatus.Paid || AmountPaid > 0m)
            throw new InvalidOperationException("Cannot void an invoice with recorded collections; use a credit note instead.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Void reason is required.", nameof(reason));

        Status = InvoiceStatus.Void;
        VoidReason = reason.Trim();
        VoidedByUserId = NormalizeOptional(voidedByUserId);
        VoidedAtUtc = DateTime.UtcNow;
        OutstandingBalance = 0m;
        UpdatedAtUtc = VoidedAtUtc;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkComplimentary(string reason, string? actorUserId = null)
    {
        if (Status == InvoiceStatus.Draft)
            throw new InvalidOperationException("Draft invoices must be issued or updated before marking complimentary.");
        if (Status == InvoiceStatus.Void)
            throw new InvalidOperationException("Void invoices cannot be marked complimentary.");
        if (Status == InvoiceStatus.Paid && WorkflowType == BillingWorkflowType.Complimentary)
            return;
        if (AmountPaid > 0m)
            throw new InvalidOperationException("Cannot mark an invoice with recorded collections as complimentary.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Complimentary reason is required.", nameof(reason));

        var now = DateTime.UtcNow;
        WorkflowType = BillingWorkflowType.Complimentary;
        Status = InvoiceStatus.Paid;
        OutstandingBalance = 0m;
        PaidAtUtc = now;
        var note = $"[Complimentary Override] {reason.Trim()}";
        InternalNotes = string.IsNullOrWhiteSpace(InternalNotes) ? note : $"{InternalNotes}\n{note}";
        UpdatedAtUtc = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void SetIntendedBaseEntitlementForDraft(Guid entitlementId)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot modify IntendedBaseEntitlementId after an invoice has left Draft status.");
        if (entitlementId == Guid.Empty)
            throw new ArgumentException("EntitlementId cannot be empty.", nameof(entitlementId));
        if (!TenantSubscriptionId.HasValue)
            throw new InvalidOperationException("Cannot bind entitlement provenance to an invoice without TenantSubscriptionId.");
        if (Purpose is not (InvoicePurpose.InitialSubscription or InvoicePurpose.SubscriptionRenewal or InvoicePurpose.SubscriptionUpgrade))
            throw new InvalidOperationException($"Cannot bind entitlement provenance to an invoice with purpose '{Purpose}'.");

        IntendedBaseEntitlementId = entitlementId;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void BindFundedEntitlement(Guid entitlementId)
    {
        if (entitlementId == Guid.Empty)
            throw new ArgumentException("EntitlementId cannot be empty.", nameof(entitlementId));
        if (!TenantSubscriptionId.HasValue)
            throw new InvalidOperationException("Cannot bind entitlement provenance to an invoice without TenantSubscriptionId.");
        if (Purpose is not (InvoicePurpose.InitialSubscription or InvoicePurpose.SubscriptionRenewal or InvoicePurpose.SubscriptionUpgrade))
            throw new InvalidOperationException($"Cannot bind entitlement provenance to an invoice with purpose '{Purpose}'.");
        if (FundedEntitlementId.HasValue)
        {
            if (FundedEntitlementId.Value == entitlementId)
                return;
            throw new InvalidOperationException(
                $"Invoice '{InvoiceNumber}' is already bound to entitlement '{FundedEntitlementId.Value}' and cannot be rebound to '{entitlementId}'.");
        }

        FundedEntitlementId = entitlementId;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    private void RecalculateDraftTotals()
    {
        Subtotal = BillingMoney.Round(_lineItems.Sum(x => BillingMoney.Round(x.UnitPrice * x.Quantity)));
        DiscountTotal = BillingMoney.Round(_lineItems.Sum(x => x.DiscountAmount));
        TaxTotal = BillingMoney.Round(_lineItems.Sum(x => x.TaxAmount));
        Total = BillingMoney.Round(_lineItems.Sum(x => x.LineTotal));
        TaxableAmount = BillingMoney.Round(Math.Max(0m, Total - TaxTotal));
        OutstandingBalance = BillingMoney.Round(Total - AmountPaid);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public class BillingInvoiceLineItem
{
    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid TenantId { get; private set; }
    public string DescriptionEn { get; private set; } = null!;
    public string DescriptionAr { get; private set; } = null!;
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal LineTotal { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public int? PlanId { get; private set; }
    public Guid? PlanPriceId { get; private set; }
    public int SortOrder { get; private set; }

    public BillingInvoice Invoice { get; private set; } = null!;

    private BillingInvoiceLineItem() { }

    internal static BillingInvoiceLineItem Create(
        Guid invoiceId,
        Guid tenantId,
        string descriptionEn,
        string descriptionAr,
        int quantity,
        decimal unitPrice,
        decimal discountAmount,
        decimal taxAmount,
        string currency,
        int? planId,
        Guid? planPriceId,
        int sortOrder,
        bool isTaxInclusive)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");
        if (string.IsNullOrWhiteSpace(descriptionEn))
            throw new ArgumentException("English description is required.", nameof(descriptionEn));
        if (string.IsNullOrWhiteSpace(descriptionAr))
            throw new ArgumentException("Arabic description is required.", nameof(descriptionAr));

        var roundedUnit = BillingMoney.RequireNonNegative(unitPrice, nameof(unitPrice));
        var roundedDiscount = BillingMoney.RequireNonNegative(discountAmount, nameof(discountAmount));
        var roundedTax = BillingMoney.RequireNonNegative(taxAmount, nameof(taxAmount));
        var gross = BillingMoney.Round(roundedUnit * quantity);
        if (roundedDiscount > gross)
            throw new ArgumentOutOfRangeException(nameof(discountAmount), "Discount cannot exceed line gross amount.");

        var lineTotal = isTaxInclusive
            ? BillingMoney.Round(gross - roundedDiscount)
            : BillingMoney.Round(gross - roundedDiscount + roundedTax);

        return new BillingInvoiceLineItem
        {
            Id = Guid.NewGuid(),
            InvoiceId = invoiceId,
            TenantId = tenantId,
            DescriptionEn = descriptionEn.Trim(),
            DescriptionAr = descriptionAr.Trim(),
            Quantity = quantity,
            UnitPrice = roundedUnit,
            DiscountAmount = roundedDiscount,
            TaxAmount = roundedTax,
            LineTotal = lineTotal,
            Currency = BillingMoney.NormalizeCurrency(currency),
            PlanId = planId,
            PlanPriceId = planPriceId,
            SortOrder = sortOrder
        };
    }
}
