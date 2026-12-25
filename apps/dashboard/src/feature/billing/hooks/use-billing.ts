import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { toast } from '@/components/ui/toast'
import { billingApi } from '../api/billing-api'
import type {
  BillingEnvironment,
  BillingSettingsData,
  DisputeAccountingEvidenceSource,
  DisputeReversalAccountingMode,
} from '../billing-types'

export const billingKeys = {
  all: ['billing'] as const,
  overview: (params?: {
    environment?: BillingEnvironment
    fromUtc?: string
    toUtc?: string
    methodKey?: string
  }) => [...billingKeys.all, 'overview', params ?? {}] as const,
  invoices: (params: Record<string, unknown>) => [...billingKeys.all, 'invoices', params] as const,
  invoicesSummary: () => [...billingKeys.all, 'invoices-summary'] as const,
  payments: (params: Record<string, unknown>) => [...billingKeys.all, 'payments', params] as const,
  paymentsSummary: () => [...billingKeys.all, 'payments-summary'] as const,
  refunds: (params: Record<string, unknown>) => [...billingKeys.all, 'refunds', params] as const,
  refundsSummary: () => [...billingKeys.all, 'refunds-summary'] as const,
  paymentUnresolvedRefunds: (paymentId?: string, idempotencyKey?: string) =>
    [...billingKeys.all, 'payment-unresolved-refunds', paymentId ?? '', idempotencyKey ?? ''] as const,
  disputes: (params: Record<string, unknown>) => [...billingKeys.all, 'disputes', params] as const,
  disputesSummary: () => [...billingKeys.all, 'disputes-summary'] as const,
  disputeAccountingContext: (disputeId?: string | null) =>
    [...billingKeys.all, 'dispute-accounting-context', disputeId ?? ''] as const,
  reconciliation: (params: Record<string, unknown>) => [...billingKeys.all, 'reconciliation', params] as const,
  reconciliationSummary: () => [...billingKeys.all, 'reconciliation-summary'] as const,
  gateways: () => [...billingKeys.all, 'gateways'] as const,
  jobs: (params: Record<string, unknown>) => [...billingKeys.all, 'jobs', params] as const,
  jobsSummary: () => [...billingKeys.all, 'jobs-summary'] as const,
  settings: () => [...billingKeys.all, 'settings'] as const,
}

export function useBillingOverview(
  environment?: BillingEnvironment,
  filters?: { fromUtc?: string; toUtc?: string; methodKey?: string },
) {
  const params = {
    ...(environment ? { environment } : {}),
    ...(filters?.fromUtc ? { fromUtc: filters.fromUtc } : {}),
    ...(filters?.toUtc ? { toUtc: filters.toUtc } : {}),
    ...(filters?.methodKey ? { methodKey: filters.methodKey } : {}),
  }
  return useQuery({
    queryKey: billingKeys.overview(params),
    queryFn: () => billingApi.getOverview(Object.keys(params).length > 0 ? params : undefined),
  })
}

export function useBillingInvoicesSummary(params?: { environment?: BillingEnvironment; currency?: string }) {
  return useQuery({
    queryKey: [...billingKeys.invoicesSummary(), params?.environment ?? 'default', params?.currency ?? 'default'],
    queryFn: () => billingApi.getInvoicesSummary(params),
  })
}

export function useBillingInvoices(params: {
  pageNumber?: number
  pageSize?: number
  search?: string
  status?: string
  environment?: BillingEnvironment
  currency?: string
}) {
  return useQuery({
    queryKey: billingKeys.invoices(params),
    queryFn: () => billingApi.getInvoices(params),
  })
}

export function useBillingPaymentsSummary(params?: { environment?: BillingEnvironment; currency?: string }) {
  return useQuery({
    queryKey: [...billingKeys.paymentsSummary(), params?.environment ?? 'default', params?.currency ?? 'default'],
    queryFn: () => billingApi.getPaymentsSummary(params),
  })
}

export function useBillingRefundsSummary(params?: { environment?: BillingEnvironment; currency?: string }) {
  return useQuery({
    queryKey: [...billingKeys.refundsSummary(), params?.environment ?? 'default', params?.currency ?? 'default'],
    queryFn: () => billingApi.getRefundsSummary(params),
  })
}

export function useBillingDisputesSummary(params?: { environment?: BillingEnvironment; currency?: string }) {
  return useQuery({
    queryKey: [...billingKeys.disputesSummary(), params?.environment ?? 'default', params?.currency ?? 'default'],
    queryFn: () => billingApi.getDisputesSummary(params),
  })
}

export function useReconciliationSummary(params?: { environment?: BillingEnvironment }) {
  return useQuery({
    queryKey: [...billingKeys.reconciliationSummary(), params?.environment ?? 'default'],
    queryFn: () => billingApi.getReconciliationSummary(params),
  })
}

export function useBillingPayments(params: {
  pageNumber?: number
  pageSize?: number
  search?: string
  status?: string
  environment?: BillingEnvironment
}) {
  return useQuery({
    queryKey: billingKeys.payments(params),
    queryFn: () => billingApi.getPayments(params),
  })
}

export function useBillingRefunds(
  params: {
    pageNumber?: number
    pageSize?: number
    paymentId?: string
    status?: string
    environment?: BillingEnvironment
  },
  options?: { enabled?: boolean },
) {
  return useQuery({
    queryKey: billingKeys.refunds(params),
    queryFn: () => billingApi.getRefunds(params),
    enabled: options?.enabled ?? true,
  })
}

export function usePaymentUnresolvedRefunds(
  paymentId: string | undefined,
  idempotencyKey?: string,
  options?: { enabled?: boolean },
) {
  return useQuery({
    queryKey: billingKeys.paymentUnresolvedRefunds(paymentId, idempotencyKey),
    queryFn: () => billingApi.getPaymentUnresolvedRefunds(paymentId!, idempotencyKey),
    enabled: (options?.enabled ?? true) && !!paymentId,
    staleTime: 30_000,
    refetchOnMount: 'always',
    retry: false,
  })
}

export function useBillingDisputes(params: {
  pageNumber?: number
  pageSize?: number
  status?: string
  environment?: BillingEnvironment
}) {
  return useQuery({
    queryKey: billingKeys.disputes(params),
    queryFn: () => billingApi.getDisputes(params),
  })
}

export function useBillingDisputeAccountingContext(disputeId: string | null) {
  return useQuery({
    queryKey: billingKeys.disputeAccountingContext(disputeId),
    queryFn: () => billingApi.getDisputeAccountingContext(disputeId!),
    enabled: Boolean(disputeId),
    retry: false,
  })
}

export function useReconciliationRuns(params: {
  pageNumber?: number
  pageSize?: number
  environment?: BillingEnvironment
}) {
  return useQuery({
    queryKey: billingKeys.reconciliation(params),
    queryFn: () => billingApi.getReconciliationRuns(params),
  })
}

export function usePaymentGateways() {
  return useQuery({
    queryKey: billingKeys.gateways(),
    queryFn: () => billingApi.getGateways(),
  })
}

export function useBillingJobs(params: {
  pageNumber?: number
  pageSize?: number
  status?: string
  environment?: BillingEnvironment
}) {
  return useQuery({
    queryKey: billingKeys.jobs(params),
    queryFn: () => billingApi.getJobs(params),
  })
}

export function useBillingJobsSummary(params?: { environment?: BillingEnvironment }) {
  return useQuery({
    queryKey: [...billingKeys.jobsSummary(), params?.environment ?? 'default'],
    queryFn: () => billingApi.getJobsSummary(params),
  })
}

export function useBillingSettings() {
  return useQuery({
    queryKey: billingKeys.settings(),
    queryFn: () => billingApi.getSettings(),
  })
}

export function useBillingMutations() {
  const qc = useQueryClient()
  const { t } = useTranslation('billing')
  const invalidateAll = () => qc.invalidateQueries({ queryKey: billingKeys.all })
  const notifySuccess = (title: string) => toast.add({ title, type: 'success' })
  const notifyWarning = (title: string) => toast.add({ title, type: 'warning' })
  const notifyError = (title: string) => toast.add({ title, type: 'error' })

  const recordManualPayment = useMutation({
    mutationFn: ({ invoiceId, formData }: { invoiceId: string; formData: FormData }) =>
      billingApi.recordManualPayment(invoiceId, formData),
    onSuccess: () => {
      notifySuccess(t('toasts.manualPaymentRecorded'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.manualPaymentFailed')),
  })

  const createDraftInvoice = useMutation({
    mutationFn: (payload: Parameters<typeof billingApi.createDraftInvoice>[0]) =>
      billingApi.createDraftInvoice(payload),
    onError: () => notifyError(t('invoices.createFailed')),
  })

  const issueInvoice = useMutation({
    mutationFn: ({ id, concurrencyStamp }: { id: string; concurrencyStamp: string }) =>
      billingApi.issueInvoice(id, concurrencyStamp),
    onSuccess: () => {
      notifySuccess(t('invoices.issuedSuccess'))
      invalidateAll()
    },
    onError: () => notifyError(t('invoices.issueFailed')),
  })

  const createPaymentLink = useMutation({
    mutationFn: ({ invoiceId }: { invoiceId: string }) => billingApi.createPaymentLink(invoiceId),
    onSuccess: () => {
      notifySuccess(t('toasts.paymentLinkCreated'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.paymentLinkFailed')),
  })

  const markComplimentary = useMutation({
    mutationFn: ({ invoiceId, reason }: { invoiceId: string; reason: string }) =>
      billingApi.markComplimentary(invoiceId, reason),
    onSuccess: () => {
      notifySuccess(t('toasts.invoiceComplimentary'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.invoiceComplimentaryFailed')),
  })

  const verifyPayment = useMutation({
    mutationFn: (id: string) => billingApi.verifyPayment(id),
    onSuccess: () => {
      notifySuccess(t('toasts.paymentVerified'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.paymentVerifyFailed')),
  })

  const executeRefund = useMutation({
    mutationFn: ({
      paymentId,
      amount,
      reason,
      invoiceId,
      idempotencyKey,
    }: {
      paymentId: string
      amount: number
      reason: string
      invoiceId?: string | null
      idempotencyKey?: string
    }) => billingApi.executeRefund(paymentId, { amount, reason, invoiceId, idempotencyKey }),
    onSuccess: (data) => {
      if (data.status === 'Confirmed') {
        notifySuccess(t('toasts.refundConfirmed'))
      } else if (data.status === 'Failed') {
        notifyError(t('toasts.refundFailed'))
      } else {
        notifyWarning(t('toasts.refundNeedsReconciliation', { status: data.status }))
      }
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.refundExecutionFailed')),
  })

  const confirmRefund = useMutation({
    mutationFn: ({ refundId, externalRefundId }: { refundId: string; externalRefundId?: string }) =>
      billingApi.confirmRefund(refundId, externalRefundId ? { externalRefundId } : undefined),
    onSuccess: (data) => {
      if (data.status === 'Confirmed') {
        notifySuccess(t('toasts.refundConfirmed'))
      } else {
        notifyWarning(t('toasts.refundNeedsReconciliation', { status: data.status }))
      }
      invalidateAll()
    },
    onError: () => {
      notifyError(t('toasts.refundVerifyNotConfirmed'))
      invalidateAll()
    },
  })

  const openDispute = useMutation({
    mutationFn: ({ paymentId, ...payload }: { paymentId: string; providerDisputeId: string; disputedAmount: number; chargebackFeeAmount: number; reason: string }) =>
      billingApi.openDispute(paymentId, payload),
    onSuccess: () => {
      notifySuccess(t('toasts.disputeOpened'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.disputeOpenFailed')),
  })

  const resolveDispute = useMutation({
    mutationFn: ({
      id,
      ...payload
    }: {
      id: string
      won: boolean
      adminNotes?: string
      reversalAccountingMode?: DisputeReversalAccountingMode
      overlappingRefundId?: string | null
      overlappingDisputeId?: string | null
      overlappingAmount?: number | null
      evidenceSource?: DisputeAccountingEvidenceSource
      evidenceReference?: string | null
      justification?: string | null
    }) => billingApi.resolveDispute(id, payload),
    onSuccess: () => {
      notifySuccess(t('toasts.disputeResolved'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.disputeResolveFailed')),
  })

  const correctDisputeAccounting = useMutation({
    mutationFn: ({
      id,
      ...payload
    }: {
      id: string
      expectedConcurrencyStamp: string
      reversalAccountingMode: DisputeReversalAccountingMode
      evidenceSource: DisputeAccountingEvidenceSource
      evidenceReference: string
      justification: string
      overlappingRefundId?: string | null
      overlappingDisputeId?: string | null
      overlappingAmount?: number | null
    }) => billingApi.correctDisputeAccounting(id, payload),
    onSuccess: () => {
      notifySuccess(t('toasts.disputeAccountingCorrected'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.disputeAccountingCorrectFailed')),
  })

  const restoreDisputeEntitlement = useMutation({
    mutationFn: ({
      id,
      ...payload
    }: {
      id: string
      subscriptionId: string
      invoiceId: string
      expectedSubscriptionConcurrencyStamp: string
      reason: string
      confirmRestoration: boolean
    }) => billingApi.restoreDisputeEntitlement(id, payload),
    onSuccess: () => {
      notifySuccess(t('toasts.entitlementRestored'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.entitlementRestoreFailed')),
  })

  const runReconciliation = useMutation({
    mutationFn: (input?: string | { providerKey?: string; environment?: BillingEnvironment }) => {
      if (typeof input === 'string' || input === undefined) {
        return billingApi.runReconciliation(input)
      }
      return billingApi.runReconciliation(input.providerKey, input.environment)
    },
    onSuccess: () => {
      notifySuccess(t('toasts.reconciliationCompleted'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.reconciliationFailed')),
  })

  const resolveDiscrepancy = useMutation({
    mutationFn: ({ id, dismiss, resolutionNotes }: { id: string; dismiss: boolean; resolutionNotes: string }) =>
      billingApi.resolveDiscrepancy(id, { dismiss, resolutionNotes }),
    onSuccess: () => {
      notifySuccess(t('toasts.discrepancyUpdated'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.discrepancyUpdateFailed')),
  })

  const updateGatewayConfiguration = useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: Parameters<typeof billingApi.updateGatewayConfiguration>[1]
    }) => billingApi.updateGatewayConfiguration(id, payload),
    onSuccess: () => {
      notifySuccess(t('gateways.messages.configSaved'))
      invalidateAll()
    },
    onError: () => notifyError(t('gateways.messages.configSaveFailed')),
  })

  const updateGatewayCredentials = useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: Parameters<typeof billingApi.updateGatewayCredentials>[1]
    }) => billingApi.updateGatewayCredentials(id, payload),
    onSuccess: () => {
      notifySuccess(t('gateways.messages.credentialsSaved'))
      invalidateAll()
    },
    onError: () => notifyError(t('gateways.messages.credentialsSaveFailed')),
  })

  const toggleGateway = useMutation({
    mutationFn: ({ id, isEnabled, concurrencyStamp }: { id: string; isEnabled: boolean; concurrencyStamp: string }) =>
      billingApi.toggleGateway(id, isEnabled, concurrencyStamp),
    onSuccess: () => {
      notifySuccess(t('gateways.messages.updated'))
      invalidateAll()
    },
    onError: () => notifyError(t('gateways.messages.toggleFailed')),
  })

  const setDefaultGateway = useMutation({
    mutationFn: ({ id, concurrencyStamp }: { id: string; concurrencyStamp: string }) =>
      billingApi.setDefaultGateway(id, concurrencyStamp),
    onSuccess: () => {
      notifySuccess(t('gateways.messages.defaultUpdated'))
      invalidateAll()
    },
    onError: () => notifyError(t('gateways.messages.defaultFailed')),
  })

  const testGatewayConnection = useMutation({
    mutationFn: (id: string) => billingApi.testGatewayConnection(id),
    onSuccess: (res) => {
      const msg = res.messageSafe.toLowerCase()
      if (res.succeeded) {
        notifySuccess(t('gateways.messages.testSucceeded'))
      } else if (msg.includes('authentication failed') || msg.includes('verify your api key')) {
        notifyError(t('gateways.messages.testAuthFailed'))
      } else if (msg.includes('not configured')) {
        notifyError(t('gateways.messages.testNotConfigured'))
      } else if (msg.includes('unable to reach')) {
        notifyError(t('gateways.messages.testUnreachable'))
      } else {
        notifyError(res.messageSafe || t('gateways.messages.testFailed'))
      }
    },
    onError: () => notifyError(t('gateways.messages.testFailed')),
  })

  const retryJob = useMutation({
    mutationFn: (id: string) => billingApi.retryJob(id),
    onSuccess: () => {
      notifySuccess(t('toasts.jobRequeued'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.jobRetryFailed')),
  })

  const updateSettings = useMutation({
    mutationFn: (payload: Partial<BillingSettingsData> & { concurrencyStamp: string }) =>
      billingApi.updateSettings(payload),
    onSuccess: () => {
      notifySuccess(t('toasts.settingsSaved'))
      invalidateAll()
    },
    onError: () => notifyError(t('toasts.settingsSaveFailed')),
  })

  return {
    recordManualPayment,
    createDraftInvoice,
    issueInvoice,
    createPaymentLink,
    markComplimentary,
    verifyPayment,
    executeRefund,
    confirmRefund,
    openDispute,
    resolveDispute,
    correctDisputeAccounting,
    restoreDisputeEntitlement,
    runReconciliation,
    resolveDiscrepancy,
    toggleGateway,
    updateGatewayConfiguration,
    updateGatewayCredentials,
    setDefaultGateway,
    testGatewayConnection,
    retryJob,
    updateSettings,
  }
}
