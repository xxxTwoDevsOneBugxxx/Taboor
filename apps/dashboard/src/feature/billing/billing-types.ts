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
  tenantName: string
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
