import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  BillingCycle,
  PagedTenantsResult,
  TenantDetail,
  TenantListItem,
  TenantsQueryParams,
} from '../types/tenant-types'

export interface ChangeTenantPlanPayload {
  newPlanId: number
  billingCycle?: BillingCycle
  customDays?: number
}

export interface RenewTenantSubscriptionPayload {
  billingCycle?: BillingCycle
  customDays?: number
  externalPaymentId?: string
}

export interface CancelTenantSubscriptionPayload {
  reason?: string
}

export interface CreateTenantPayload {
  name: string
  slug: string
  contactEmail: string
  contactPhone: string
  logoUrl?: string
  ownerFullName: string
  ownerEmail: string
  ownerPhone: string
  ownerJobTitle?: string
  planId: number
  isTrial: boolean
  trialDays?: number
  billingCycle?: BillingCycle
}

export interface UpdateTenantPayload {
  name: string
  contactEmail: string
  contactPhone: string
  logoUrl?: string
}

export const tenantsApi = {
  getTenants: async (
    params?: TenantsQueryParams,
  ): Promise<PagedTenantsResult> => {
    const response = await apiClient.get<ApiResponse<TenantListItem[]>>(
      '/Tenants',
      {
        params,
      },
    )

    return {
      items: response.data.data ?? [],
      pagination: response.data.pagination ?? {
        pageNumber: params?.pageNumber ?? 1,
        pageSize: params?.pageSize ?? 10,
        totalCount: response.data.data?.length ?? 0,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    }
  },

  getTenantById: async (id: string): Promise<TenantDetail> => {
    const response = await apiClient.get<ApiResponse<TenantDetail>>(
      `/Tenants/${id}`,
    )
    return response.data.data
  },

  createTenant: async (
    payload: CreateTenantPayload,
  ): Promise<{ id: string }> => {
    const response = await apiClient.post<ApiResponse<{ id: string }>>(
      '/Tenants',
      payload,
    )
    return response.data.data
  },

  updateTenant: async (
    id: string,
    payload: UpdateTenantPayload,
  ): Promise<void> => {
    await apiClient.put(`/Tenants/${id}`, payload)
  },

  activateTenant: async (id: string): Promise<void> => {
    await apiClient.patch(`/Tenants/${id}/activate`)
  },

  suspendTenant: async (id: string, reason?: string): Promise<void> => {
    await apiClient.patch(`/Tenants/${id}/suspend`, { reason })
  },

  changePlan: async (
    id: string,
    payload: ChangeTenantPlanPayload,
  ): Promise<void> => {
    await apiClient.put(`/Tenants/${id}/subscription/plan`, payload)
  },

  renewSubscription: async (
    id: string,
    payload?: RenewTenantSubscriptionPayload,
  ): Promise<void> => {
    await apiClient.post(`/Tenants/${id}/subscription/renew`, payload ?? {})
  },

  cancelSubscription: async (
    id: string,
    payload?: CancelTenantSubscriptionPayload,
  ): Promise<void> => {
    await apiClient.post(`/Tenants/${id}/subscription/cancel`, payload ?? {})
  },
}
