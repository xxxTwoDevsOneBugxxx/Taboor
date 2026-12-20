export type BillingEnvironment = 'Test' | 'Live'

export interface PagedResult<T> {
  items: T[]
  totalCount: number
  pageNumber: number
  pageSize: number
}

export interface BillingMethodBreakdown {
  methodKey: string
  count: number
  amount: number
}

export interface BillingOverview {
  environment: BillingEnvironment
  currency: string
  grossCollections: number
  refundsTotal: number
  netCollections: number
  outstandingReceivables: number
  overdueInvoicesCount: number
  failedPaymentsCount: number
  succeededPaymentsCount: number
  paymentSuccessRatePercent: number
  upcomingRenewalsCount: number
  openDisputesCount: number
  openReconciliationDiscrepanciesCount: number
  methodBreakdown: BillingMethodBreakdown[]
}

export interface BillingInvoiceListItem {
  id: string
  tenantId: string
  tenantName?: string
  tenantNameSnapshot?: string
  invoiceNumber: string
  status: string
  environment: BillingEnvironment
  workflowType: string
  purpose: string
  currency: string
  total: number
  amountPaid: number
  outstandingBalance: number
  issuedAtUtc: string | null
  dueAtUtc: string | null
  paidAtUtc: string | null
  createdAtUtc: string
  concurrencyStamp: string
}

export interface BillingPaymentListItem {
  id: string
  tenantId: string
  tenantName: string
  invoiceId: string | null
  invoiceNumber: string | null
  gatewayKey: string
  environment: BillingEnvironment
  workflowType: string
  manualPaymentMethod: string | null
  status: string
  currency: string
  amount: number
  refundedAmount: number
  internalReference: string
  externalPaymentId: string | null
  paidAtUtc: string | null
  createdAtUtc: string
}

export interface BillingRefundItem {
  id: string
  tenantId: string
  tenantName: string
  paymentId: string
  invoiceId: string | null
  invoiceNumber: string | null
  gatewayKey: string
  environment: BillingEnvironment
  status: string
  currency: string
  amount: number
  reason: string
  requestedAtUtc: string
  confirmedAtUtc: string | null
  creditNoteNumber: string | null
}

export interface UnresolvedRefundItem {
  id: string
  paymentId: string
  invoiceId: string | null
  status: 'Requested' | 'Pending' | 'Unknown' | string
  currency: string
  amount: number
  reason: string
  externalRefundId: string | null
  idempotencyKey: string | null
  requestedAtUtc: string
}

export interface PaymentUnresolvedRefundsSummary {
  paymentId: string
  tenantId: string
  environment: BillingEnvironment
  hasUnresolvedRefunds: boolean
  unresolvedCount: number
  unresolvedRefunds: UnresolvedRefundItem[]
  checkedIdempotencyKey: string | null
  checkedIdempotencyKeyStatus: string | null
  checkedIdempotencyKeyRefundId: string | null
}

export type DisputeReversalAccountingMode =
  | 'Unclassified'
  | 'Independent'
  | 'OverlapsExistingReversal'

export type DisputeAccountingEvidenceSource =
  | 'None'
  | 'ProviderSettlementReport'
  | 'BankChargebackNotice'
  | 'AcquirerLedgerReference'

export interface PaymentDisputeItem {
  id: string
  tenantId: string
  tenantName: string
  paymentId: string
  environment: BillingEnvironment
  providerKey: string
  providerDisputeId: string
  currency: string
  disputedAmount: number
  chargebackFeeAmount: number
  status: string
  reason: string
  adminNotes: string | null
  openedAtUtc: string
  resolvedAtUtc: string | null
  concurrencyStamp: string
  reversalAccountingMode?: DisputeReversalAccountingMode
  overlappingRefundId?: string | null
  overlappingDisputeId?: string | null
  overlappingAmount?: number | null
  accountingEvidenceSource?: DisputeAccountingEvidenceSource
  accountingEvidenceReference?: string | null
  accountingJustification?: string | null
  accountingClassifiedAtUtc?: string | null
}

export interface DisputeRelatedInvoiceItem {
  invoiceId: string
  invoiceNumber: string
  purpose: string
  total: number
  allocatedPaymentAmount: number
  creditFundingAmount: number
  subscriptionId: string | null
  subscriptionStatus: string | null
  fundedEntitlementId: string | null
  currentEntitlementId: string | null
  isEligibleForManualRestoration?: boolean
  restorationIneligibilityReason?: string | null
  subscriptionConcurrencyStamp?: string | null
  subscriptionEndDateUtc?: string | null
}

export interface RestoreDisputeEntitlementResult {
  disputeId: string
  subscriptionId: string
  invoiceId: string
  subscriptionStatus: string
  autoRenew: boolean
  endDateUtc: string
  remainingNetFunding: number
  concurrencyStamp: string
}

export interface DisputeRelatedRefundItem {
  refundId: string
  invoiceId: string | null
  amount: number
  status: string
  alreadyOverlappedAmount: number
  remainingOverlappableAmount: number
  confirmedAtUtc: string | null
}

export interface DisputeRelatedLostDisputeItem {
  disputeId: string
  providerDisputeId: string
  disputedAmount: number
  reversalAccountingMode: DisputeReversalAccountingMode
  alreadyOverlappedAmount: number
  remainingOverlappableAmount: number
  isOverlapTargetEligible: boolean
  resolvedAtUtc: string | null
}

export interface DisputeOpenDiscrepancyItem {
  discrepancyId: string
  discrepancyType: string
  summary: string
  expectedAmount: number | null
  observedAmount: number | null
  createdAtUtc: string
}

export interface DisputeAccountingHistoryItem {
  historyId: string
  previousMode: DisputeReversalAccountingMode
  newMode: DisputeReversalAccountingMode
  previousOverlappingRefundId: string | null
  newOverlappingRefundId: string | null
  previousOverlappingDisputeId: string | null
  newOverlappingDisputeId: string | null
  previousOverlappingAmount: number | null
  newOverlappingAmount: number | null
  evidenceSource: DisputeAccountingEvidenceSource
  evidenceReference: string
  justification: string
  actorUserId: string
  recordedAtUtc: string
  entitlementTerminatedAfterEvaluation: boolean
  entitlementEvaluationOutcome: string | null
}

export interface PaymentDisputeAccountingContext {
  dispute: PaymentDisputeItem
  paymentAmount: number
  paymentStatus: string
  paymentExternalReference: string | null
  requiresEvidenceForClassification: boolean
  hasAmbiguousReversal: boolean
  relatedInvoices: DisputeRelatedInvoiceItem[]
  confirmedRefunds: DisputeRelatedRefundItem[]
  otherLostDisputes: DisputeRelatedLostDisputeItem[]
  openDiscrepancies: DisputeOpenDiscrepancyItem[]
  accountingHistory: DisputeAccountingHistoryItem[]
}

export interface ReconciliationDiscrepancyItem {
  id: string
  tenantId: string | null
  paymentId: string | null
  environment: BillingEnvironment
  providerKey: string
  discrepancyType: string
  status: string
  expectedAmount: number | null
  observedAmount: number | null
  currency: string | null
  summary: string
  resolutionNotes: string | null
  createdAtUtc: string
}

export interface ReconciliationRunItem {
  id: string
  environment: BillingEnvironment
  providerKey: string
  periodStartUtc: string
  periodEndUtc: string
  totalChecked: number
  discrepanciesFound: number
  startedAtUtc: string
  completedAtUtc: string | null
  discrepancies: ReconciliationDiscrepancyItem[]
}

export interface BillingInvoicesSummary {
  environment: BillingEnvironment
  currency: string
  totalCount: number
  paidCount: number
  unpaidOrPartialCount: number
  outstandingTotal: number
}

export interface BillingPaymentsSummary {
  environment: BillingEnvironment
  currency: string
  succeededCount: number
  pendingOrUnknownCount: number
  failedCount: number
  grossCollected: number
}

export interface BillingRefundsSummary {
  environment: BillingEnvironment
  currency: string
  confirmedCount: number
  unresolvedCount: number
  failedCount: number
  confirmedAmount: number
}

export interface PaymentDisputesSummary {
  environment: BillingEnvironment
  currency: string
  openCount: number
  wonCount: number
  lostCount: number
  totalFees: number
}

export interface ReconciliationSummary {
  environment: BillingEnvironment
  totalRuns: number
  openDiscrepancies: number
  resolvedDiscrepancies: number
  totalChecked: number
}

export interface PaymentGatewayItem {
  id: string
  key: string
  displayNameEn: string
  displayNameAr: string
  environment: BillingEnvironment
  isEnabled: boolean
  isDefault: boolean
  supportsCheckout: boolean
  supportsPaymentLinks: boolean
  supportsWebhooks: boolean
  supportsTokenization: boolean
  supportsSavedCardCharge: boolean
  supportsRefunds: boolean
  supportsReconciliation: boolean
  merchantId: string | null
  integrationId: string | null
  iframeId: string | null
  publicKey?: string | null
  hasApiKey: boolean
  hasSecretKey: boolean
  hasHmacSecret: boolean
  concurrencyStamp: string
}

export interface BillingScheduledJobItem {
  id: string
  jobType: string
  targetEntityId: string | null
  tenantId: string | null
  environment: BillingEnvironment
  status: string
  idempotencyKey: string
  scheduledForUtc: string
  attemptCount: number
  maxAttempts: number
  lastErrorSafe: string | null
  completedAtUtc: string | null
  createdAtUtc: string
}

export interface BillingJobsSummary {
  scheduledCount: number
  pendingCount: number
  runningCount: number
  completedCount: number
  failedCount: number
}

export interface BillingSettingsData {
  id: string
  activeEnvironment: BillingEnvironment
  allowManualBilling: boolean
  allowPartialPayments: boolean
  allowComplimentarySubscriptions: boolean
  defaultCurrency: string
  supportedCurrencies: string[]
  taxEnabled: boolean
  taxRatePercent: number
  isTaxInclusive: boolean
  taxLabelEn: string | null
  taxLabelAr: string | null
  taxRegistrationNumber: string | null
  legalBusinessNameEn: string | null
  legalBusinessNameAr: string | null
  billingAddressEn: string | null
  billingAddressAr: string | null
  commercialRegistrationNumber: string | null
  supportBillingEmail: string | null
  supportBillingPhone: string | null
  invoiceNumberPrefix: string
  receiptNumberPrefix: string
  creditNoteNumberPrefix: string
  refundNumberPrefix: string
  documentSequencePadding: number
  includeYearInDocumentNumber: boolean
  defaultPaymentDueDays: number
  gracePeriodDays: number
  paymentRetryIntervalHours: number
  maxPaymentRetryAttempts: number | null
  priceChangeNoticeMinimumDays: number
  enableCashPayments: boolean
  enableBankTransferPayments: boolean
  enableInstaPayPayments: boolean
  enableMobileWalletPayments: boolean
  enableOtherManualPayments: boolean
  bankTransferInstructionsEn: string | null
  bankTransferInstructionsAr: string | null
  instaPayInstructionsEn: string | null
  instaPayInstructionsAr: string | null
  mobileWalletInstructionsEn: string | null
  mobileWalletInstructionsAr: string | null
  renewalReminderDays: number[]
  trialEndingReminderDays: number[]
  gracePeriodReminderHours: number
  version: number
  concurrencyStamp: string
}
