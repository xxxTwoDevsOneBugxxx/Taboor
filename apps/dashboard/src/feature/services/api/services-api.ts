import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  Service,
  ServiceFilterParams,
  ServicePayload,
} from '../services-types'

export const servicesApi = {
  getServices: async (params?: ServiceFilterParams): Promise<Service[]> => {
    const queryParams: Record<string, string | boolean> = {}
    const trimmedSearch = params?.search?.trim()
    if (trimmedSearch) {
      queryParams.search = trimmedSearch
    }
    if (typeof params?.isActive === 'boolean') {
      queryParams.isActive = params.isActive
    }
    if (params?.branchId) {
      queryParams.branchId = params.branchId
    }

    const response = await apiClient.get<ApiResponse<Service[]>>('/Services', {
      params: queryParams,
    })
    return response.data.data
  },

  getServiceById: async (id: string): Promise<Service> => {
    const response = await apiClient.get<ApiResponse<Service>>(
      `/Services/${id}`,
    )
    return response.data.data
  },

  createService: async (data: ServicePayload): Promise<Service> => {
    const response = await apiClient.post<ApiResponse<Service>>(
      '/Services',
      data,
    )
    return response.data.data
  },

  updateService: async (id: string, data: ServicePayload): Promise<Service> => {
    const response = await apiClient.put<ApiResponse<Service>>(
      `/Services/${id}`,
      data,
    )
    return response.data.data
  },

  activateService: async (id: string): Promise<Service> => {
    const response = await apiClient.patch<ApiResponse<Service>>(
      `/Services/${id}/activate`,
    )
    return response.data.data
  },

  deactivateService: async (id: string): Promise<Service> => {
    const response = await apiClient.patch<ApiResponse<Service>>(
      `/Services/${id}/deactivate`,
    )
    return response.data.data
  },

  deleteService: async (id: string): Promise<void> => {
    await apiClient.delete(`/Services/${id}`)
  },

  setServiceBranchAssignment: async (
    serviceId: string,
    branchId: string,
    isActive: boolean,
  ): Promise<Service> => {
    const response = await apiClient.put<ApiResponse<Service>>(
      `/Services/${serviceId}/branches/${branchId}`,
      { isActive },
    )
    return response.data.data
  },
}
