import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type { BillingCycle, TenantUsage } from '#/feature/tenants/types/tenant-types'
import type {
  ChangeSubscriptionPlanPayload,
  ConvertTrialPayload,
  CreateSubscriptionPayload,
  ExtendTrialPayload,
  PagedSubscriptionsResult,
  PlanChangeEligibility,
  PlatformSubscriptionDetail,
  PlatformSubscriptionListItem,
  PlatformSubscriptionsSummary,
  RenewSubscriptionPayload,
  ScheduleCancellationPayload,
  SubscriptionActivityItem,
  SubscriptionFilterMetadata,
  SubscriptionsQueryParams,
  SubscriptionTermHistory,
  UndoCancellationPayload,
} from '../types/subscription-types'

export const subscriptionsApi = {
  getAll: async (
    params: SubscriptionsQueryParams,
  ): Promise<PagedSubscriptionsResult<PlatformSubscriptionListItem>> => {
    const res = await apiClient.get<
      ApiResponse<PagedSubscriptionsResult<PlatformSubscriptionListItem>>
    >('/platform/subscriptions', { params })
    return res.data.data
  },

  getSummary: async (): Promise<PlatformSubscriptionsSummary> => {
    const res = await apiClient.get<ApiResponse<PlatformSubscriptionsSummary>>(
      '/platform/subscriptions/summary',
    )
    return res.data.data
  },

  getFilterMetadata: async (): Promise<SubscriptionFilterMetadata> => {
    const res = await apiClient.get<ApiResponse<SubscriptionFilterMetadata>>(
      '/platform/subscriptions/filter-metadata',
    )
    return res.data.data
  },

  getById: async (id: string): Promise<PlatformSubscriptionDetail> => {
    const res = await apiClient.get<ApiResponse<PlatformSubscriptionDetail>>(
      `/platform/subscriptions/${id}`,
    )
    return res.data.data
  },

  getTermHistory: async (id: string): Promise<SubscriptionTermHistory[]> => {
    const res = await apiClient.get<ApiResponse<SubscriptionTermHistory[]>>(
      `/platform/subscriptions/${id}/history`,
    )
    return res.data.data
  },

  getUsage: async (id: string): Promise<TenantUsage> => {
    const res = await apiClient.get<ApiResponse<TenantUsage>>(
      `/platform/subscriptions/${id}/usage`,
    )
    return res.data.data
  },

  getActivity: async (
    id: string,
    pageNumber = 1,
    pageSize = 15,
  ): Promise<PagedSubscriptionsResult<SubscriptionActivityItem>> => {
    const res = await apiClient.get<
      ApiResponse<PagedSubscriptionsResult<SubscriptionActivityItem>>
    >(`/platform/subscriptions/${id}/activity`, {
      params: { pageNumber, pageSize },
    })
    return res.data.data
  },

  getPlanChangeEligibility: async (
    id: string,
    targetPlanId: number,
    targetPlanPriceId?: string,
    targetBillingCycle?: BillingCycle,
  ): Promise<PlanChangeEligibility> => {
    const res = await apiClient.get<ApiResponse<PlanChangeEligibility>>(
      `/platform/subscriptions/${id}/plan-change-eligibility`,
      {
        params: { targetPlanId, targetPlanPriceId, targetBillingCycle },
      },
    )
    return res.data.data
  },

  create: async (payload: CreateSubscriptionPayload): Promise<{ id: string }> => {
    const res = await apiClient.post<ApiResponse<{ id: string }>>(
      '/platform/subscriptions',
      payload,
    )
    return res.data.data
  },

  renew: async (
    id: string,
    payload: RenewSubscriptionPayload,
  ): Promise<void> => {
    await apiClient.post<ApiResponse<null>>(
      `/platform/subscriptions/${id}/renew`,
      payload,
    )
  },

  changePlan: async (
    id: string,
    payload: ChangeSubscriptionPlanPayload,
  ): Promise<void> => {
    await apiClient.put<ApiResponse<null>>(
      `/platform/subscriptions/${id}/plan`,
      payload,
    )
  },

  extendTrial: async (
    id: string,
    payload: ExtendTrialPayload,
  ): Promise<void> => {
    await apiClient.post<ApiResponse<null>>(
      `/platform/subscriptions/${id}/extend-trial`,
      payload,
    )
  },

  convertTrial: async (
    id: string,
    payload: ConvertTrialPayload,
  ): Promise<void> => {
    await apiClient.post<ApiResponse<null>>(
      `/platform/subscriptions/${id}/convert-trial`,
      payload,
    )
  },

  scheduleCancellation: async (
    id: string,
    payload: ScheduleCancellationPayload,
  ): Promise<void> => {
    await apiClient.post<ApiResponse<null>>(
      `/platform/subscriptions/${id}/cancel`,
      payload,
    )
  },

  undoCancellation: async (
    id: string,
    payload?: UndoCancellationPayload,
  ): Promise<void> => {
    await apiClient.post<ApiResponse<null>>(
      `/platform/subscriptions/${id}/undo-cancellation`,
      payload ?? {},
    )
  },
}
