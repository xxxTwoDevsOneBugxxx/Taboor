namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Centralized, strongly typed singleton aggregate for platform-wide billing configuration.
/// Configuration changes apply prospectively and never rewrite historical financial records.
/// </summary>
public class BillingSettings
{
    public const string DefaultSingletonKey = "DEFAULT";
    public const string DefaultCurrencyCode = "EGP";

    public Guid Id { get; private set; }
    public string SingletonKey { get; private set; } = DefaultSingletonKey;

    // 1. General Billing
    public BillingEnvironment ActiveEnvironment { get; private set; } = BillingEnvironment.Test;
    public bool AllowManualBilling { get; private set; } = true;
    public bool AllowComplimentarySubscriptions { get; private set; } = true;

    // 2. Currency
    public string DefaultCurrency { get; private set; } = DefaultCurrencyCode;
    public string SupportedCurrenciesCsv { get; private set; } = DefaultCurrencyCode;

    // 3. Tax
    public bool TaxEnabled { get; private set; }
    public decimal TaxRatePercent { get; private set; }
    public bool IsTaxInclusive { get; private set; } = true;
    public string? TaxLabelEn { get; private set; }
    public string? TaxLabelAr { get; private set; }
    public string? TaxRegistrationNumber { get; private set; }

    // 4. Business Billing Information (all optional; no fabricated legal details)
    public string? LegalBusinessNameEn { get; private set; }
    public string? LegalBusinessNameAr { get; private set; }
    public string? BillingAddressEn { get; private set; }
    public string? BillingAddressAr { get; private set; }
    public string? CommercialRegistrationNumber { get; private set; }
    public string? SupportBillingEmail { get; private set; }
    public string? SupportBillingPhone { get; private set; }

    // 5. Financial Document Numbering
    public string InvoiceNumberPrefix { get; private set; } = "INV";
    public string ReceiptNumberPrefix { get; private set; } = "RCP";
    public string CreditNoteNumberPrefix { get; private set; } = "CN";
    public string RefundNumberPrefix { get; private set; } = "RFN";
    public bool IncludeYearInDocumentNumber { get; private set; } = true;
    public int DocumentSequencePadding { get; private set; } = 6;

    // 6. Payment Terms (approved Step 03 default: 7 days for manual payments, configurable)
    public int? DefaultPaymentDueDays { get; private set; } = 7;
    public bool AllowPartialPayments { get; private set; } = true;

    // 7. Renewal, Grace Period & Payment Retries
    public int GracePeriodDays { get; private set; } = 3;
    public int PaymentRetryIntervalHours { get; private set; } = 24;
    public int? MaxPaymentRetryAttempts { get; private set; }
    public bool HasConfiguredRetryPolicy => MaxPaymentRetryAttempts.HasValue;

    // 8. Manual Payment Methods
    public bool EnableCashPayments { get; private set; } = true;
    public bool EnableBankTransferPayments { get; private set; } = true;
    public bool EnableInstaPayPayments { get; private set; } = true;
    public bool EnableMobileWalletPayments { get; private set; } = true;
    public bool EnableOtherManualPayments { get; private set; } = true;
    public string? BankTransferInstructionsEn { get; private set; }
    public string? BankTransferInstructionsAr { get; private set; }
    public string? InstaPayInstructionsEn { get; private set; }
    public string? InstaPayInstructionsAr { get; private set; }
    public string? MobileWalletInstructionsEn { get; private set; }
    public string? MobileWalletInstructionsAr { get; private set; }

    // 9. Notification Schedules
    public string RenewalReminderDaysCsv { get; private set; } = "7,1";
    public string TrialEndingReminderDaysCsv { get; private set; } = "3,1";
    public int GracePeriodReminderHours { get; private set; } = 24;
    public int PriceChangeNoticeMinimumDays { get; private set; } = 30;

    // Metadata & Optimistic Concurrency
    public int Version { get; private set; } = 1;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    private BillingSettings() { }

    public static BillingSettings CreateDefault()
    {
        return new BillingSettings
        {
            Id = Guid.NewGuid(),
            SingletonKey = DefaultSingletonKey,
            ActiveEnvironment = BillingEnvironment.Test,
            AllowManualBilling = true,
            AllowComplimentarySubscriptions = true,
            DefaultCurrency = DefaultCurrencyCode,
            SupportedCurrenciesCsv = DefaultCurrencyCode,
            TaxEnabled = false,
            TaxRatePercent = 0m,
            IsTaxInclusive = true,
            InvoiceNumberPrefix = "INV",
            ReceiptNumberPrefix = "RCP",
            CreditNoteNumberPrefix = "CN",
            RefundNumberPrefix = "RFN",
            IncludeYearInDocumentNumber = true,
            DocumentSequencePadding = 6,
            DefaultPaymentDueDays = 7,
            AllowPartialPayments = true,
            GracePeriodDays = 3,
            PaymentRetryIntervalHours = 24,
            MaxPaymentRetryAttempts = null,
            EnableCashPayments = true,
            EnableBankTransferPayments = true,
            EnableInstaPayPayments = true,
            EnableMobileWalletPayments = true,
            EnableOtherManualPayments = true,
            RenewalReminderDaysCsv = "7,1",
            TrialEndingReminderDaysCsv = "3,1",
            GracePeriodReminderHours = 24,
            PriceChangeNoticeMinimumDays = 30,
            Version = 1,
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Update(
        BillingEnvironment activeEnvironment,
        bool allowManualBilling,
        bool allowComplimentarySubscriptions,
        string defaultCurrency,
        string supportedCurrenciesCsv,
        bool taxEnabled,
        decimal taxRatePercent,
        bool isTaxInclusive,
        string? taxLabelEn,
        string? taxLabelAr,
        string? taxRegistrationNumber,
        string? legalBusinessNameEn,
        string? legalBusinessNameAr,
        string? billingAddressEn,
        string? billingAddressAr,
        string? commercialRegistrationNumber,
        string? supportBillingEmail,
        string? supportBillingPhone,
        string invoiceNumberPrefix,
        string receiptNumberPrefix,
        string creditNoteNumberPrefix,
        string refundNumberPrefix,
        bool includeYearInDocumentNumber,
        int documentSequencePadding,
        int? defaultPaymentDueDays,
        bool allowPartialPayments,
        int gracePeriodDays,
        int paymentRetryIntervalHours,
        int? maxPaymentRetryAttempts,
        bool enableCashPayments,
        bool enableBankTransferPayments,
        bool enableInstaPayPayments,
        bool enableMobileWalletPayments,
        bool enableOtherManualPayments,
        string? bankTransferInstructionsEn,
        string? bankTransferInstructionsAr,
        string? instaPayInstructionsEn,
        string? instaPayInstructionsAr,
        string? mobileWalletInstructionsEn,
        string? mobileWalletInstructionsAr,
        string renewalReminderDaysCsv,
        string trialEndingReminderDaysCsv,
        int gracePeriodReminderHours,
        int priceChangeNoticeMinimumDays,
        string? updatedByUserId)
    {
        ActiveEnvironment = activeEnvironment;
        AllowManualBilling = allowManualBilling;
        AllowComplimentarySubscriptions = allowComplimentarySubscriptions;

        DefaultCurrency = NormalizeCurrency(defaultCurrency);
        SupportedCurrenciesCsv = NormalizeCsvUpper(supportedCurrenciesCsv);

        TaxEnabled = taxEnabled;
        TaxRatePercent = taxEnabled ? decimal.Round(taxRatePercent, 2, MidpointRounding.AwayFromZero) : 0m;
        IsTaxInclusive = isTaxInclusive;
        TaxLabelEn = NormalizeOptional(taxLabelEn);
        TaxLabelAr = NormalizeOptional(taxLabelAr);
        TaxRegistrationNumber = NormalizeOptional(taxRegistrationNumber);

        LegalBusinessNameEn = NormalizeOptional(legalBusinessNameEn);
        LegalBusinessNameAr = NormalizeOptional(legalBusinessNameAr);
        BillingAddressEn = NormalizeOptional(billingAddressEn);
        BillingAddressAr = NormalizeOptional(billingAddressAr);
        CommercialRegistrationNumber = NormalizeOptional(commercialRegistrationNumber);
        SupportBillingEmail = NormalizeOptional(supportBillingEmail);
        SupportBillingPhone = NormalizeOptional(supportBillingPhone);

        InvoiceNumberPrefix = NormalizePrefix(invoiceNumberPrefix, nameof(invoiceNumberPrefix));
        ReceiptNumberPrefix = NormalizePrefix(receiptNumberPrefix, nameof(receiptNumberPrefix));
        CreditNoteNumberPrefix = NormalizePrefix(creditNoteNumberPrefix, nameof(creditNoteNumberPrefix));
        RefundNumberPrefix = NormalizePrefix(refundNumberPrefix, nameof(refundNumberPrefix));
        IncludeYearInDocumentNumber = includeYearInDocumentNumber;
        DocumentSequencePadding = documentSequencePadding;

        DefaultPaymentDueDays = defaultPaymentDueDays;
        AllowPartialPayments = allowPartialPayments;

        GracePeriodDays = gracePeriodDays;
        PaymentRetryIntervalHours = paymentRetryIntervalHours;
        MaxPaymentRetryAttempts = maxPaymentRetryAttempts;

        EnableCashPayments = enableCashPayments;
        EnableBankTransferPayments = enableBankTransferPayments;
        EnableInstaPayPayments = enableInstaPayPayments;
        EnableMobileWalletPayments = enableMobileWalletPayments;
        EnableOtherManualPayments = enableOtherManualPayments;

        BankTransferInstructionsEn = NormalizeOptional(bankTransferInstructionsEn);
        BankTransferInstructionsAr = NormalizeOptional(bankTransferInstructionsAr);
        InstaPayInstructionsEn = NormalizeOptional(instaPayInstructionsEn);
        InstaPayInstructionsAr = NormalizeOptional(instaPayInstructionsAr);
        MobileWalletInstructionsEn = NormalizeOptional(mobileWalletInstructionsEn);
        MobileWalletInstructionsAr = NormalizeOptional(mobileWalletInstructionsAr);

        RenewalReminderDaysCsv = NormalizeIntCsv(renewalReminderDaysCsv);
        TrialEndingReminderDaysCsv = NormalizeIntCsv(trialEndingReminderDaysCsv);
        GracePeriodReminderHours = gracePeriodReminderHours;
        PriceChangeNoticeMinimumDays = priceChangeNoticeMinimumDays;

        Version++;
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = NormalizeOptional(updatedByUserId);
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public bool IsManualMethodEnabled(ManualPaymentMethod method) => method switch
    {
        ManualPaymentMethod.Cash => EnableCashPayments,
        ManualPaymentMethod.BankTransfer => EnableBankTransferPayments,
        ManualPaymentMethod.InstaPay => EnableInstaPayPayments,
        ManualPaymentMethod.MobileWallet => EnableMobileWalletPayments,
        ManualPaymentMethod.Other => EnableOtherManualPayments,
        _ => false
    };

    private static string NormalizeCurrency(string currency)
    {
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("Currency must be a 3-letter ISO 4217 code.", nameof(currency));
        return currency.Trim().ToUpperInvariant();
    }

    private static string NormalizePrefix(string prefix, string paramName)
    {
        if (string.IsNullOrWhiteSpace(prefix))
            throw new ArgumentException("Document prefix is required.", paramName);
        return prefix.Trim().ToUpperInvariant();
    }

    private static string NormalizeCsvUpper(string csv)
    {
        var items = (csv ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return items.Length == 0 ? DefaultCurrencyCode : string.Join(',', items);
    }

    private static string NormalizeIntCsv(string csv)
    {
        var items = (csv ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var val) && val > 0 ? val : (int?)null)
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .Distinct()
            .OrderByDescending(x => x)
            .ToArray();
        return string.Join(',', items);
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
