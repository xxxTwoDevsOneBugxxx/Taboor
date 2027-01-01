import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  BillingEnvironment,
  BillingInvoiceListItem,
  BillingJobsSummary,
  BillingOverview,
  BillingPaymentListItem,
  BillingRefundItem,
  BillingScheduledJobItem,
  BillingSettingsData,
  PagedResult,
  PaymentDisputeAccountingContext,
  PaymentDisputeItem,
  DisputeReversalAccountingMode,
  DisputeAccountingEvidenceSource,
  RestoreDisputeEntitlementResult,
  PaymentGatewayItem,
  PaymentUnresolvedRefundsSummary,
  ReconciliationRunItem,
  BillingInvoicesSummary,
  BillingPaymentsSummary,
  BillingRefundsSummary,
  PaymentDisputesSummary,
  ReconciliationSummary,
} from '../billing-types'

function toPagedResult<T>(
  data: ApiResponse<T[]>,
  pageNumber = 1,
  pageSize = 20,
): PagedResult<T> {
  const items = Array.isArray(data.data) ? data.data : []
  const pagination = (data as unknown as { pagination?: { totalCount?: number } }).pagination
  return {
    items,
    totalCount: pagination?.totalCount ?? items.length,
    pageNumber,
    pageSize,
  }
}

export const billingApi = {
  getOverview: async (params?: {
    environment?: BillingEnvironment
    currency?: string
    fromUtc?: string
    toUtc?: string
    methodKey?: string
  }) => {
    const res = await apiClient.get<ApiResponse<BillingOverview>>('/platform/billing/overview', { params })
    return res.data.data
  },

  getInvoices: async (params?: {
    pageNumber?: number
    pageSize?: number
    search?: string
    status?: string
    environment?: BillingEnvironment
    currency?: string
  }) => {
    const res = await apiClient.get<ApiResponse<BillingInvoiceListItem[]>>('/platform/billing/invoices', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getInvoicesSummary: async (params?: { environment?: BillingEnvironment; currency?: string }) => {
    const res = await apiClient.get<ApiResponse<BillingInvoicesSummary>>('/platform/billing/invoices/summary', { params })
    return res.data.data
  },

  createDraftInvoice: async (payload: {
    tenantId: string
    tenantSubscriptionId?: string | null
    workflowType: 'OnlinePaymentLink' | 'Manual'
    purpose: 'ManualBilling'
    currency: string
    notes?: string | null
    internalNotes?: string | null
    lineItems: Array<{
      descriptionEn: string
      descriptionAr: string
      quantity: number
      unitPrice: number
    }>
  }) => {
    const res = await apiClient.post<ApiResponse<{ id: string; concurrencyStamp: string }>>(
      '/platform/billing/invoices',
      payload,
    )
    return res.data.data
  },

  issueInvoice: async (id: string, concurrencyStamp: string) => {
    const res = await apiClient.post<ApiResponse<BillingInvoiceListItem>>(
      `/platform/billing/invoices/${id}/issue`,
      { concurrencyStamp },
    )
    return res.data.data
  },

  downloadInvoicePdf: async (id: string, language: 'English' | 'Arabic') => {
    const res = await apiClient.get<Blob>(`/platform/billing/invoices/${id}/pdf`, {
      params: { language },
      responseType: 'blob',
    })
    return res.data
  },

  recordManualPayment: async (invoiceId: string, formData: FormData) => {
    const res = await apiClient.post<ApiResponse<BillingPaymentListItem>>(
      `/platform/billing/invoices/${invoiceId}/manual-payment`,
      formData,
      { headers: { 'Content-Type': 'multipart/form-data' } },
    )
    return res.data.data
  },

  createPaymentLink: async (invoiceId: string, expiresInHours = 72) => {
    const res = await apiClient.post<ApiResponse<{ token: string; externalCheckoutUrl?: string }>>(
      `/platform/billing/invoices/${invoiceId}/payment-link`,
      { expiresInHours },
    )
    return res.data.data
  },

  markComplimentary: async (invoiceId: string, reason: string) => {
    const res = await apiClient.post<ApiResponse<unknown>>(
      `/platform/billing/invoices/${invoiceId}/complimentary`,
      { reason },
    )
    return res.data.data
  },

  getPayments: async (params?: {
    pageNumber?: number
    pageSize?: number
    search?: string
    status?: string
    environment?: BillingEnvironment
  }) => {
    const res = await apiClient.get<ApiResponse<BillingPaymentListItem[]>>('/platform/billing/payments', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getPaymentsSummary: async (params?: { environment?: BillingEnvironment; currency?: string }) => {
    const res = await apiClient.get<ApiResponse<BillingPaymentsSummary>>('/platform/billing/payments/summary', { params })
    return res.data.data
  },

  verifyPayment: async (id: string) => {
    const res = await apiClient.post<ApiResponse<unknown>>(`/platform/billing/payments/${id}/verify`)
    return res.data.data
  },

  executeRefund: async (
    paymentId: string,
    payload: { amount: number; reason: string; invoiceId?: string | null; idempotencyKey?: string },
  ) => {
    const res = await apiClient.post<ApiResponse<BillingRefundItem>>(
      `/platform/billing/payments/${paymentId}/refunds`,
      payload,
      payload.idempotencyKey
        ? { headers: { 'Idempotency-Key': payload.idempotencyKey } }
        : undefined,
    )
    return res.data.data
  },

  getRefunds: async (params?: {
    pageNumber?: number
    pageSize?: number
    paymentId?: string
    status?: string
    environment?: BillingEnvironment
  }) => {
    const res = await apiClient.get<ApiResponse<BillingRefundItem[]>>('/platform/billing/refunds', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getRefundsSummary: async (params?: { environment?: BillingEnvironment; currency?: string }) => {
    const res = await apiClient.get<ApiResponse<BillingRefundsSummary>>('/platform/billing/refunds/summary', { params })
    return res.data.data
  },

  getPaymentUnresolvedRefunds: async (paymentId: string, idempotencyKey?: string) => {
    const res = await apiClient.get<ApiResponse<PaymentUnresolvedRefundsSummary>>(
      `/platform/billing/payments/${paymentId}/unresolved-refunds`,
      idempotencyKey ? { params: { idempotencyKey } } : undefined,
    )
    return res.data.data
  },

  confirmRefund: async (refundId: string, payload?: { externalRefundId?: string }) => {
    const res = await apiClient.post<ApiResponse<BillingRefundItem>>(
      `/platform/billing/refunds/${refundId}/confirm`,
      payload ?? {},
    )
    return res.data.data
  },

  getDisputes: async (params?: {
    pageNumber?: number
    pageSize?: number
    status?: string
    environment?: BillingEnvironment
  }) => {
    const res = await apiClient.get<ApiResponse<PaymentDisputeItem[]>>('/platform/billing/disputes', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getDisputesSummary: async (params?: { environment?: BillingEnvironment; currency?: string }) => {
    const res = await apiClient.get<ApiResponse<PaymentDisputesSummary>>('/platform/billing/disputes/summary', { params })
    return res.data.data
  },

  getReconciliationSummary: async (params?: { environment?: BillingEnvironment }) => {
    const res = await apiClient.get<ApiResponse<ReconciliationSummary>>('/platform/billing/reconciliation/summary', { params })
    return res.data.data
  },

  openDispute: async (paymentId: string, payload: { providerDisputeId: string; disputedAmount: number; chargebackFeeAmount: number; reason: string }) => {
    const res = await apiClient.post<ApiResponse<PaymentDisputeItem>>(`/platform/billing/payments/${paymentId}/disputes`, payload)
    return res.data.data
  },

  resolveDispute: async (
    id: string,
    payload: {
      won: boolean
      adminNotes?: string
      reversalAccountingMode?: DisputeReversalAccountingMode
      overlappingRefundId?: string | null
      overlappingDisputeId?: string | null
      overlappingAmount?: number | null
      evidenceSource?: DisputeAccountingEvidenceSource
      evidenceReference?: string | null
      justification?: string | null
    },
  ) => {
    const res = await apiClient.post<ApiResponse<PaymentDisputeItem>>(`/platform/billing/disputes/${id}/resolve`, payload)
    return res.data.data
  },

  getDisputeAccountingContext: async (id: string) => {
    const res = await apiClient.get<ApiResponse<PaymentDisputeAccountingContext>>(
      `/platform/billing/disputes/${id}/accounting-context`,
    )
    return res.data.data
  },

  correctDisputeAccounting: async (
    id: string,
    payload: {
      expectedConcurrencyStamp: string
      reversalAccountingMode: DisputeReversalAccountingMode
      evidenceSource: DisputeAccountingEvidenceSource
      evidenceReference: string
      justification: string
      overlappingRefundId?: string | null
      overlappingDisputeId?: string | null
      overlappingAmount?: number | null
    },
  ) => {
    const res = await apiClient.post<ApiResponse<PaymentDisputeItem>>(
      `/platform/billing/disputes/${id}/correct-accounting`,
      payload,
    )
    return res.data.data
  },

  restoreDisputeEntitlement: async (
    id: string,
    payload: {
      subscriptionId: string
      invoiceId: string
      expectedSubscriptionConcurrencyStamp: string
      reason: string
      confirmRestoration: boolean
    },
  ) => {
    const res = await apiClient.post<ApiResponse<RestoreDisputeEntitlementResult>>(
      `/platform/billing/disputes/${id}/restore-entitlement`,
      payload,
    )
    return res.data.data
  },

  getReconciliationRuns: async (params?: {
    pageNumber?: number
    pageSize?: number
    environment?: BillingEnvironment
  }) => {
    const res = await apiClient.get<ApiResponse<ReconciliationRunItem[]>>('/platform/billing/reconciliation/runs', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  runReconciliation: async (providerKey = 'paymob', environment?: BillingEnvironment) => {
    const res = await apiClient.post<ApiResponse<ReconciliationRunItem>>('/platform/billing/reconciliation/run', {
      providerKey,
      ...(environment ? { environment } : {}),
    })
    return res.data.data
  },

  resolveDiscrepancy: async (id: string, payload: { dismiss: boolean; resolutionNotes: string }) => {
    const res = await apiClient.post<ApiResponse<unknown>>(`/platform/billing/reconciliation/discrepancies/${id}/resolve`, payload)
    return res.data.data
  },

  getGateways: async () => {
    const res = await apiClient.get<ApiResponse<PaymentGatewayItem[]>>('/platform/billing/gateways')
    return res.data.data
  },

  updateGatewayConfiguration: async (
    id: string,
    payload: {
      displayNameEn: string
      displayNameAr: string
      merchantId?: string | null
      integrationId?: string | null
      iframeId?: string | null
      publicKey?: string | null
      supportedPaymentMethods?: string[] | null
      concurrencyStamp: string
    },
  ) => {
    const res = await apiClient.put<ApiResponse<PaymentGatewayItem>>(
      `/platform/billing/gateways/${id}/configuration`,
      payload,
    )
    return res.data.data
  },

  updateGatewayCredentials: async (
    id: string,
    payload: {
      apiKey?: string | null
      clearApiKey: boolean
      secretKey?: string | null
      clearSecretKey: boolean
      hmacSecret?: string | null
      clearHmacSecret: boolean
      concurrencyStamp: string
    },
  ) => {
    const res = await apiClient.put<ApiResponse<PaymentGatewayItem>>(
      `/platform/billing/gateways/${id}/credentials`,
      payload,
    )
    return res.data.data
  },

  toggleGateway: async (id: string, isEnabled: boolean, concurrencyStamp: string) => {
    const res = await apiClient.patch<ApiResponse<PaymentGatewayItem>>(`/platform/billing/gateways/${id}/toggle`, {
      isEnabled,
      concurrencyStamp,
    })
    return res.data.data
  },

  setDefaultGateway: async (id: string, concurrencyStamp: string) => {
    const res = await apiClient.patch<ApiResponse<PaymentGatewayItem>>(`/platform/billing/gateways/${id}/default`, {
      concurrencyStamp,
    })
    return res.data.data
  },

  testGatewayConnection: async (id: string) => {
    const res = await apiClient.post<ApiResponse<{ succeeded: boolean; messageSafe: string }>>(
      `/platform/billing/gateways/${id}/test`,
    )
    return res.data.data
  },

  getJobs: async (params?: {
    pageNumber?: number
    pageSize?: number
    status?: string
    environment?: BillingEnvironment
  }) => {
    const res = await apiClient.get<ApiResponse<BillingScheduledJobItem[]>>('/platform/billing/jobs', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getJobsSummary: async (params?: { environment?: BillingEnvironment }) => {
    const res = await apiClient.get<ApiResponse<BillingJobsSummary>>('/platform/billing/jobs/summary', { params })
    return res.data.data
  },

  retryJob: async (id: string) => {
    const res = await apiClient.post<ApiResponse<BillingScheduledJobItem>>(`/platform/billing/jobs/${id}/retry`)
    return res.data.data
  },

  getSettings: async (signal?: AbortSignal) => {
    const res = await apiClient.get<ApiResponse<BillingSettingsData>>(
      '/platform/billing/settings',
      { signal },
    )
    return res.data.data
  },

  updateSettings: async (payload: Partial<BillingSettingsData> & { concurrencyStamp: string }) => {
    const res = await apiClient.put<ApiResponse<BillingSettingsData>>('/platform/billing/settings', payload)
    return res.data.data
  },
}
