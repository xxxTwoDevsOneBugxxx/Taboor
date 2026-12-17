import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { toast } from '@/components/ui/toast'
import { billingApi } from '../api/billing-api'
import type { BillingEnvironment, BillingSettingsData } from '../billing-types'

export const billingKeys = {
  all: ['billing'] as const,
  overview: (params?: {
    environment?: BillingEnvironment
    fromUtc?: string
    toUtc?: string
    methodKey?: string
  }) => [...billingKeys.all, 'overview', params ?? {}] as const,
  invoices: (params: Record<string, unknown>) => [...billingKeys.all, 'invoices', params] as const,
  payments: (params: Record<string, unknown>) => [...billingKeys.all, 'payments', params] as const,
  refunds: (params: Record<string, unknown>) => [...billingKeys.all, 'refunds', params] as const,
  disputes: (params: Record<string, unknown>) => [...billingKeys.all, 'disputes', params] as const,
  reconciliation: (params: Record<string, unknown>) => [...billingKeys.all, 'reconciliation', params] as const,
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

export function useBillingInvoices(params: { pageNumber?: number; pageSize?: number; search?: string; status?: string }) {
  return useQuery({
    queryKey: billingKeys.invoices(params),
    queryFn: () => billingApi.getInvoices(params),
  })
}

export function useBillingPayments(params: { pageNumber?: number; pageSize?: number; search?: string; status?: string }) {
  return useQuery({
    queryKey: billingKeys.payments(params),
    queryFn: () => billingApi.getPayments(params),
  })
}

export function useBillingRefunds(params: { pageNumber?: number; pageSize?: number }) {
  return useQuery({
    queryKey: billingKeys.refunds(params),
    queryFn: () => billingApi.getRefunds(params),
  })
}

export function useBillingDisputes(params: { pageNumber?: number; pageSize?: number }) {
  return useQuery({
    queryKey: billingKeys.disputes(params),
    queryFn: () => billingApi.getDisputes(params),
  })
}

export function useReconciliationRuns(params: { pageNumber?: number; pageSize?: number }) {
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

export function useBillingJobs(params: { pageNumber?: number; pageSize?: number; status?: string }) {
  return useQuery({
    queryKey: billingKeys.jobs(params),
    queryFn: () => billingApi.getJobs(params),
  })
}

export function useBillingJobsSummary() {
  return useQuery({
    queryKey: billingKeys.jobsSummary(),
    queryFn: () => billingApi.getJobsSummary(),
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
  const invalidateAll = () => qc.invalidateQueries({ queryKey: billingKeys.all })
  const notifySuccess = (title: string) => toast.add({ title, type: 'success' })
  const notifyError = (title: string) => toast.add({ title, type: 'error' })

  const recordManualPayment = useMutation({
    mutationFn: ({ invoiceId, formData }: { invoiceId: string; formData: FormData }) =>
      billingApi.recordManualPayment(invoiceId, formData),
    onSuccess: () => {
      notifySuccess('Manual payment recorded.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to record manual payment.'),
  })

  const createPaymentLink = useMutation({
    mutationFn: ({ invoiceId }: { invoiceId: string }) => billingApi.createPaymentLink(invoiceId),
    onSuccess: () => {
      notifySuccess('Payment link created.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to create payment link.'),
  })

  const markComplimentary = useMutation({
    mutationFn: ({ invoiceId, reason }: { invoiceId: string; reason: string }) =>
      billingApi.markComplimentary(invoiceId, reason),
    onSuccess: () => {
      notifySuccess('Invoice marked complimentary.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to mark invoice complimentary.'),
  })

  const verifyPayment = useMutation({
    mutationFn: (id: string) => billingApi.verifyPayment(id),
    onSuccess: () => {
      notifySuccess('Payment verification completed.')
      invalidateAll()
    },
    onError: () => notifyError('Payment verification failed.'),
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
      notifySuccess(data.status === 'Confirmed' ? 'Refund confirmed.' : `Refund recorded (${data.status}).`)
      invalidateAll()
    },
    onError: () => notifyError('Refund execution failed.'),
  })

  const openDispute = useMutation({
    mutationFn: ({ paymentId, ...payload }: { paymentId: string; providerDisputeId: string; disputedAmount: number; chargebackFeeAmount: number; reason: string }) =>
      billingApi.openDispute(paymentId, payload),
    onSuccess: () => {
      notifySuccess('Dispute opened.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to open dispute.'),
  })

  const resolveDispute = useMutation({
    mutationFn: ({ id, won, adminNotes }: { id: string; won: boolean; adminNotes?: string }) =>
      billingApi.resolveDispute(id, { won, adminNotes }),
    onSuccess: () => {
      notifySuccess('Dispute resolved.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to resolve dispute.'),
  })

  const runReconciliation = useMutation({
    mutationFn: (providerKey?: string) => billingApi.runReconciliation(providerKey),
    onSuccess: () => {
      notifySuccess('Reconciliation run completed.')
      invalidateAll()
    },
    onError: () => notifyError('Reconciliation run failed.'),
  })

  const resolveDiscrepancy = useMutation({
    mutationFn: ({ id, dismiss, resolutionNotes }: { id: string; dismiss: boolean; resolutionNotes: string }) =>
      billingApi.resolveDiscrepancy(id, { dismiss, resolutionNotes }),
    onSuccess: () => {
      notifySuccess('Discrepancy updated.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to update discrepancy.'),
  })

  const toggleGateway = useMutation({
    mutationFn: ({ id, isEnabled, concurrencyStamp }: { id: string; isEnabled: boolean; concurrencyStamp: string }) =>
      billingApi.toggleGateway(id, isEnabled, concurrencyStamp),
    onSuccess: () => {
      notifySuccess('Gateway updated.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to toggle gateway.'),
  })

  const setDefaultGateway = useMutation({
    mutationFn: ({ id, concurrencyStamp }: { id: string; concurrencyStamp: string }) =>
      billingApi.setDefaultGateway(id, concurrencyStamp),
    onSuccess: () => {
      notifySuccess('Default gateway updated.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to set default gateway.'),
  })

  const testGatewayConnection = useMutation({
    mutationFn: (id: string) => billingApi.testGatewayConnection(id),
    onSuccess: (res) => {
      if (res.succeeded) notifySuccess(res.messageSafe)
      else notifyError(res.messageSafe)
    },
    onError: () => notifyError('Gateway connection test failed.'),
  })

  const retryJob = useMutation({
    mutationFn: (id: string) => billingApi.retryJob(id),
    onSuccess: () => {
      notifySuccess('Job requeued.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to retry job.'),
  })

  const updateSettings = useMutation({
    mutationFn: (payload: Partial<BillingSettingsData> & { concurrencyStamp: string }) =>
      billingApi.updateSettings(payload),
    onSuccess: () => {
      notifySuccess('Billing settings saved.')
      invalidateAll()
    },
    onError: () => notifyError('Failed to save billing settings.'),
  })

  return {
    recordManualPayment,
    createPaymentLink,
    markComplimentary,
    verifyPayment,
    executeRefund,
    openDispute,
    resolveDispute,
    runReconciliation,
    resolveDiscrepancy,
    toggleGateway,
    setDefaultGateway,
    testGatewayConnection,
    retryJob,
    updateSettings,
  }
}
