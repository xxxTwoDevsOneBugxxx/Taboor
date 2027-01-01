import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  BillingCycle,
  BusinessCategory,
  PagedTenantsResult,
  RenewalMode,
  TenantActivityItem,
  TenantDetail,
  TenantListItem,
  TenantMember,
  TenantPermanentDeleteEligibility,
  TenantRole,
  TenantSummary,
  TenantsQueryParams,
  TenantUsage,
} from '../types/tenant-types'

export interface CreateTenantPayload {
  name: string
  slug?: string | null
  contactEmail: string
  contactPhone: string
  logoUrl?: string | null
  category: BusinessCategory
  description?: string | null
  headquartersAddress?: string | null
  websiteUrl?: string | null
  existingOwnerUserId?: string | null
  ownerFullName?: string | null
  ownerEmail?: string | null
  ownerPhone?: string | null
  ownerJobTitle?: string | null
  assignSubscription: boolean
  planId?: number | null
  planPriceId?: string | null
  isTrial: boolean
  trialDays?: number | null
  billingCycle?: BillingCycle | null
}

export interface UpdateTenantPayload {
  name: string
  contactEmail: string
  contactPhone: string
  logoUrl?: string | null
  category?: BusinessCategory
  description?: string | null
  headquartersAddress?: string | null
  websiteUrl?: string | null
  concurrencyStamp?: string | null
}

export interface AddOrInviteTenantMemberPayload {
  role: TenantRole
  jobTitle?: string | null
  existingUserId?: string | null
  fullName?: string | null
  email?: string | null
  phoneNumber?: string | null
}

export interface UpdateTenantMemberPayload {
  role: TenantRole
  jobTitle?: string | null
}

export interface TransferTenantOwnershipPayload {
  targetUserId: string
  previousOwnerUserId?: string | null
  demotePreviousOwnerToRole?: 'Admin' | 'Staff' | null
}

export interface AssignTenantSubscriptionPayload {
  planId: number
  isTrial: boolean
  trialDays?: number
  billingCycle?: BillingCycle
  planPriceId?: string
}

export interface ChangeTenantPlanPayload {
  newPlanId: number
  billingCycle?: BillingCycle
  customDays?: number
  planPriceId?: string
}

export interface RenewTenantSubscriptionPayload {
  billingCycle?: BillingCycle
  customDays?: number
  externalPaymentId?: string
  renewalMode?: RenewalMode
  planPriceId?: string
  expectedConcurrencyStamp: string
}

export interface CancelTenantSubscriptionPayload {
  reason: string
}

export const tenantsApi = {
  getTenants: async (params: TenantsQueryParams = {}): Promise<PagedTenantsResult> => {
    const query: Record<string, string | number | boolean> = {
      pageNumber: params.pageNumber ?? 1,
      pageSize: params.pageSize ?? 10,
      sortDescending: params.sortDescending ?? true,
    }
    if (params.search?.trim()) query.search = params.search.trim()
    if (params.status) query.status = params.status
    if (params.subStatus) query.subStatus = params.subStatus
    if (params.noSubscription) query.noSubscription = true
    if (params.planId) query.planId = params.planId
    if (params.category) query.category = params.category
    if (params.creationSource) query.creationSource = params.creationSource
    if (params.deletedOnly) query.deletedOnly = true
    if (params.hasBranchesOnly) query.hasBranchesOnly = true
    if (params.sortBy) query.sortBy = params.sortBy

    const response = await apiClient.get<ApiResponse<TenantListItem[]>>('/Tenants', {
      params: query,
    })

    const totalCount =
      response.data.pagination?.totalCount ?? response.data.data.length
    const pageNumber =
      response.data.pagination?.pageNumber ?? (query.pageNumber as number)
    const pageSize =
      response.data.pagination?.pageSize ?? (query.pageSize as number)
    const totalPages =
      response.data.pagination?.totalPages ??
      Math.max(1, Math.ceil(totalCount / pageSize))

    return {
      items: response.data.data,
      totalCount,
      pageNumber,
      pageSize,
      totalPages,
    }
  },

  getTenantSummary: async (): Promise<TenantSummary> => {
    const response = await apiClient.get<ApiResponse<TenantSummary>>('/Tenants/summary')
    return response.data.data
  },

  getTenantById: async (id: string): Promise<TenantDetail> => {
    const response = await apiClient.get<ApiResponse<TenantDetail>>(`/Tenants/${id}`)
    return response.data.data
  },

  getTenantUsage: async (id: string): Promise<TenantUsage> => {
    const response = await apiClient.get<ApiResponse<TenantUsage>>(`/Tenants/${id}/usage`)
    return response.data.data
  },

  getTenantMembers: async (id: string): Promise<TenantMember[]> => {
    const response = await apiClient.get<ApiResponse<TenantMember[]>>(`/Tenants/${id}/members`)
    return response.data.data
  },

  getTenantActivity: async (id: string, pageNumber = 1, pageSize = 15) => {
    const response = await apiClient.get<ApiResponse<TenantActivityItem[]>>(
      `/Tenants/${id}/activity`,
      { params: { pageNumber, pageSize } },
    )
    return {
      items: response.data.data,
      totalCount: response.data.pagination?.totalCount ?? 0,
      pageNumber: response.data.pagination?.pageNumber ?? pageNumber,
      pageSize: response.data.pagination?.pageSize ?? pageSize,
      totalPages: response.data.pagination?.totalPages ?? 1,
    }
  },

  getPermanentDeleteEligibility: async (id: string): Promise<TenantPermanentDeleteEligibility> => {
    const response = await apiClient.get<ApiResponse<TenantPermanentDeleteEligibility>>(
      `/Tenants/${id}/permanent-delete-eligibility`,
    )
    return response.data.data
  },

  uploadLogo: async (file: File): Promise<{ logoUrl: string }> => {
    const formData = new FormData()
    formData.append('file', file)
    const response = await apiClient.post<ApiResponse<{ logoUrl: string }>>(
      '/Tenants/logo',
      formData,
      { headers: { 'Content-Type': 'multipart/form-data' } },
    )
    return response.data.data
  },

  createTenant: async (payload: CreateTenantPayload): Promise<{ id: string }> => {
    const response = await apiClient.post<ApiResponse<{ id: string }>>('/Tenants', payload)
    return response.data.data
  },

  updateTenant: async (id: string, payload: UpdateTenantPayload): Promise<void> => {
    await apiClient.put(`/Tenants/${id}`, payload)
  },

  activateTenant: async (id: string): Promise<void> => {
    await apiClient.patch(`/Tenants/${id}/activate`)
  },

  suspendTenant: async (id: string, reason: string): Promise<void> => {
    await apiClient.patch(`/Tenants/${id}/suspend`, { reason })
  },

  softDeleteTenant: async (id: string, reason?: string): Promise<void> => {
    await apiClient.delete(`/Tenants/${id}`, {
      data: reason?.trim() ? { reason: reason.trim() } : {},
    })
  },

  restoreTenant: async (id: string): Promise<void> => {
    await apiClient.post(`/Tenants/${id}/restore`)
  },

  permanentDeleteTenant: async (id: string, confirmationText: string): Promise<void> => {
    await apiClient.delete(`/Tenants/${id}/permanent`, {
      data: { confirmationText },
    })
  },

  addOrInviteMember: async (
    tenantId: string,
    payload: AddOrInviteTenantMemberPayload,
  ): Promise<TenantMember> => {
    const response = await apiClient.post<ApiResponse<TenantMember>>(
      `/Tenants/${tenantId}/members`,
      payload,
    )
    return response.data.data
  },

  updateMember: async (
    tenantId: string,
    memberId: string,
    payload: UpdateTenantMemberPayload,
  ): Promise<TenantMember> => {
    const response = await apiClient.put<ApiResponse<TenantMember>>(
      `/Tenants/${tenantId}/members/${memberId}`,
      payload,
    )
    return response.data.data
  },

  activateMember: async (tenantId: string, memberId: string): Promise<void> => {
    await apiClient.patch(`/Tenants/${tenantId}/members/${memberId}/activate`)
  },

  deactivateMember: async (tenantId: string, memberId: string): Promise<void> => {
    await apiClient.patch(`/Tenants/${tenantId}/members/${memberId}/deactivate`)
  },

  removeMember: async (tenantId: string, memberId: string): Promise<void> => {
    await apiClient.delete(`/Tenants/${tenantId}/members/${memberId}`)
  },

  transferOwnership: async (
    tenantId: string,
    payload: TransferTenantOwnershipPayload,
  ): Promise<void> => {
    await apiClient.post(`/Tenants/${tenantId}/ownership/transfer`, payload)
  },

  assignSubscription: async (
    tenantId: string,
    payload: AssignTenantSubscriptionPayload,
  ): Promise<{ id: string }> => {
    const response = await apiClient.post<ApiResponse<{ id: string }>>(
      `/Tenants/${tenantId}/subscription`,
      payload,
    )
    return response.data.data
  },

  changePlan: async (tenantId: string, payload: ChangeTenantPlanPayload): Promise<void> => {
    await apiClient.put(`/Tenants/${tenantId}/subscription/plan`, payload)
  },

  renewSubscription: async (
    tenantId: string,
    payload: RenewTenantSubscriptionPayload,
  ): Promise<void> => {
    await apiClient.post(`/Tenants/${tenantId}/subscription/renew`, payload)
  },

  cancelSubscription: async (
    tenantId: string,
    payload: CancelTenantSubscriptionPayload,
  ): Promise<void> => {
    await apiClient.post(`/Tenants/${tenantId}/subscription/cancel`, payload)
  },
}
