import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  FeatureActivityItem,
  FeatureBranchOption,
  FeatureGlobalImpact,
  FeatureOverrideItem,
  FeatureOverridesQueryParams,
  FeatureRegistryItem,
  FeaturesRegistryQueryParams,
  FeatureSummary,
  PagedFeaturesResult,
  PlanEntitlements,
  RevokeFeatureOverridePayload,
  TenantFeaturesOverview,
  UpdateGlobalFeatureFlagPayload,
  UpdatePlanEntitlementsPayload,
  UpsertFeatureOverridePayload,
} from '../types/feature-types'

export const featuresApi = {
  getRegistry: async (
    params: FeaturesRegistryQueryParams = {},
  ): Promise<FeatureRegistryItem[]> => {
    const query: Record<string, string> = {}
    if (params.search?.trim()) query.search = params.search.trim()
    if (params.category) query.category = params.category
    if (params.lifecycleStatus) query.lifecycleStatus = params.lifecycleStatus
    if (params.globalStatus) query.globalStatus = params.globalStatus

    const res = await apiClient.get<ApiResponse<FeatureRegistryItem[]>>(
      '/platform/features',
      { params: query },
    )
    return res.data.data
  },

  getSummary: async (): Promise<FeatureSummary> => {
    const res = await apiClient.get<ApiResponse<FeatureSummary>>(
      '/platform/features/summary',
    )
    return res.data.data
  },

  getGlobalImpact: async (featureKey: string): Promise<FeatureGlobalImpact> => {
    const res = await apiClient.get<ApiResponse<FeatureGlobalImpact>>(
      `/platform/features/${encodeURIComponent(featureKey)}/impact`,
    )
    return res.data.data
  },

  updateGlobalFlag: async (
    featureKey: string,
    payload: UpdateGlobalFeatureFlagPayload,
  ): Promise<void> => {
    await apiClient.put(
      `/platform/features/${encodeURIComponent(featureKey)}/global`,
      payload,
    )
  },

  getPlanEntitlements: async (planId: number): Promise<PlanEntitlements> => {
    const res = await apiClient.get<ApiResponse<PlanEntitlements>>(
      `/platform/features/plans/${planId}`,
    )
    return res.data.data
  },

  updatePlanEntitlements: async (
    planId: number,
    payload: UpdatePlanEntitlementsPayload,
  ): Promise<PlanEntitlements> => {
    const res = await apiClient.put<ApiResponse<PlanEntitlements>>(
      `/platform/features/plans/${planId}`,
      payload,
    )
    return res.data.data
  },

  getOverrides: async (
    params: FeatureOverridesQueryParams = {},
  ): Promise<PagedFeaturesResult<FeatureOverrideItem>> => {
    const query: Record<string, string | number | boolean> = {
      pageNumber: params.pageNumber ?? 1,
      pageSize: params.pageSize ?? 10,
    }
    if (params.scope) query.scope = params.scope
    if (params.tenantId) query.tenantId = params.tenantId
    if (params.branchId) query.branchId = params.branchId
    if (params.featureKey) query.featureKey = params.featureKey
    if (params.state) query.state = params.state
    if (params.activeOnly !== undefined) query.activeOnly = params.activeOnly
    if (params.search?.trim()) query.search = params.search.trim()

    const res = await apiClient.get<
      ApiResponse<PagedFeaturesResult<FeatureOverrideItem>>
    >('/platform/features/overrides', { params: query })
    return res.data.data
  },

  createOverride: async (
    payload: UpsertFeatureOverridePayload,
  ): Promise<{ id: string }> => {
    const res = await apiClient.post<ApiResponse<{ id: string }>>(
      '/platform/features/overrides',
      payload,
    )
    return res.data.data
  },

  updateOverride: async (
    id: string,
    payload: UpsertFeatureOverridePayload,
  ): Promise<{ id: string }> => {
    const res = await apiClient.put<ApiResponse<{ id: string }>>(
      `/platform/features/overrides/${id}`,
      payload,
    )
    return res.data.data
  },

  revokeOverride: async (
    id: string,
    payload: RevokeFeatureOverridePayload,
  ): Promise<void> => {
    await apiClient.post(`/platform/features/overrides/${id}/revoke`, payload)
  },

  getTenantEffectiveFeatures: async (
    tenantId: string,
    branchId?: string | null,
  ): Promise<TenantFeaturesOverview> => {
    const params: Record<string, string> = {}
    if (branchId) params.branchId = branchId
    const res = await apiClient.get<ApiResponse<TenantFeaturesOverview>>(
      `/platform/features/tenants/${tenantId}/effective`,
      { params },
    )
    return res.data.data
  },

  getTenantBranchesLookup: async (
    tenantId: string,
  ): Promise<FeatureBranchOption[]> => {
    const res = await apiClient.get<ApiResponse<FeatureBranchOption[]>>(
      `/platform/features/tenants/${tenantId}/branches`,
    )
    return res.data.data
  },

  getActivity: async (
    params: {
      featureKey?: string
      tenantId?: string
      pageNumber?: number
      pageSize?: number
    } = {},
  ): Promise<PagedFeaturesResult<FeatureActivityItem>> => {
    const query: Record<string, string | number> = {
      pageNumber: params.pageNumber ?? 1,
      pageSize: params.pageSize ?? 15,
    }
    if (params.featureKey) query.featureKey = params.featureKey
    if (params.tenantId) query.tenantId = params.tenantId

    const res = await apiClient.get<
      ApiResponse<PagedFeaturesResult<FeatureActivityItem>>
    >('/platform/features/activity', { params: query })
    return res.data.data
  },
}
