import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  CreatePlanInput,
  PagedResult,
  Plan,
  PlanActivity,
  PlanDeletionEligibility,
  PlansQueryParams,
  PlansSummary,
  PlanSubscriber,
  UpdatePlanInput,
} from '../plans-types'

export const plansApi = {
  getPlans: async (params: PlansQueryParams = {}): Promise<PagedResult<Plan>> => {
    const response = await apiClient.get<ApiResponse<PagedResult<Plan>>>(
      '/Plans',
      { params },
    )
    return response.data.data
  },

  getSummary: async (): Promise<PlansSummary> => {
    const response =
      await apiClient.get<ApiResponse<PlansSummary>>('/Plans/summary')
    return response.data.data
  },

  getPlanById: async (id: number): Promise<Plan> => {
    const response = await apiClient.get<ApiResponse<Plan>>(`/Plans/${id}`)
    return response.data.data
  },

  getDeleteEligibility: async (
    id: number,
  ): Promise<PlanDeletionEligibility> => {
    const response = await apiClient.get<ApiResponse<PlanDeletionEligibility>>(
      `/Plans/${id}/delete-eligibility`,
    )
    return response.data.data
  },

  getSubscribers: async (
    id: number,
    params: { pageNumber?: number; pageSize?: number; search?: string } = {},
  ): Promise<PagedResult<PlanSubscriber>> => {
    const response = await apiClient.get<
      ApiResponse<PagedResult<PlanSubscriber>>
    >(`/Plans/${id}/subscribers`, { params })
    return response.data.data
  },

  getActivity: async (
    id: number,
    params: { pageNumber?: number; pageSize?: number } = {},
  ): Promise<PagedResult<PlanActivity>> => {
    const response = await apiClient.get<
      ApiResponse<PagedResult<PlanActivity>>
    >(`/Plans/${id}/activity`, { params })
    return response.data.data
  },

  createPlan: async (data: CreatePlanInput): Promise<Plan> => {
    const response = await apiClient.post<ApiResponse<Plan>>('/Plans', data)
    return response.data.data
  },

  updatePlan: async (id: number, data: UpdatePlanInput): Promise<Plan> => {
    const response = await apiClient.put<ApiResponse<Plan>>(
      `/Plans/${id}`,
      data,
    )
    return response.data.data
  },

  activatePlan: async (id: number): Promise<void> => {
    await apiClient.patch(`/Plans/${id}/activate`)
  },

  deactivatePlan: async (id: number): Promise<void> => {
    await apiClient.patch(`/Plans/${id}/deactivate`)
  },

  deletePlan: async (id: number): Promise<void> => {
    await apiClient.delete(`/Plans/${id}`)
  },
}
