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
  PaymentDisputeItem,
  PaymentGatewayItem,
  ReconciliationRunItem,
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

  getInvoices: async (params?: { pageNumber?: number; pageSize?: number; search?: string; status?: string }) => {
    const res = await apiClient.get<ApiResponse<BillingInvoiceListItem[]>>('/platform/billing/invoices', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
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

  getPayments: async (params?: { pageNumber?: number; pageSize?: number; search?: string; status?: string }) => {
    const res = await apiClient.get<ApiResponse<BillingPaymentListItem[]>>('/platform/billing/payments', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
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

  getRefunds: async (params?: { pageNumber?: number; pageSize?: number }) => {
    const res = await apiClient.get<ApiResponse<BillingRefundItem[]>>('/platform/billing/refunds', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getDisputes: async (params?: { pageNumber?: number; pageSize?: number }) => {
    const res = await apiClient.get<ApiResponse<PaymentDisputeItem[]>>('/platform/billing/disputes', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  openDispute: async (paymentId: string, payload: { providerDisputeId: string; disputedAmount: number; chargebackFeeAmount: number; reason: string }) => {
    const res = await apiClient.post<ApiResponse<PaymentDisputeItem>>(`/platform/billing/payments/${paymentId}/disputes`, payload)
    return res.data.data
  },

  resolveDispute: async (id: string, payload: { won: boolean; adminNotes?: string }) => {
    const res = await apiClient.post<ApiResponse<PaymentDisputeItem>>(`/platform/billing/disputes/${id}/resolve`, payload)
    return res.data.data
  },

  getReconciliationRuns: async (params?: { pageNumber?: number; pageSize?: number }) => {
    const res = await apiClient.get<ApiResponse<ReconciliationRunItem[]>>('/platform/billing/reconciliation/runs', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  runReconciliation: async (providerKey = 'paymob') => {
    const res = await apiClient.post<ApiResponse<ReconciliationRunItem>>('/platform/billing/reconciliation/run', { providerKey })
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

  getJobs: async (params?: { pageNumber?: number; pageSize?: number; status?: string }) => {
    const res = await apiClient.get<ApiResponse<BillingScheduledJobItem[]>>('/platform/billing/jobs', { params })
    return toPagedResult(res.data, params?.pageNumber, params?.pageSize)
  },

  getJobsSummary: async () => {
    const res = await apiClient.get<ApiResponse<BillingJobsSummary>>('/platform/billing/jobs/summary')
    return res.data.data
  },

  retryJob: async (id: string) => {
    const res = await apiClient.post<ApiResponse<BillingScheduledJobItem>>(`/platform/billing/jobs/${id}/retry`)
    return res.data.data
  },

  getSettings: async () => {
    const res = await apiClient.get<ApiResponse<BillingSettingsData>>('/platform/billing/settings')
    return res.data.data
  },

  updateSettings: async (payload: Partial<BillingSettingsData> & { concurrencyStamp: string }) => {
    const res = await apiClient.put<ApiResponse<BillingSettingsData>>('/platform/billing/settings', payload)
    return res.data.data
  },
}
