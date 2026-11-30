import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  Branch,
  BranchFilterParams,
  BranchPayload,
  ResolvedMapLocation,
} from '../branches-types'

export const branchesApi = {
  getBranches: async (params?: BranchFilterParams): Promise<Branch[]> => {
    const queryParams: Record<string, string | boolean> = {}
    const trimmedSearch = params?.search?.trim()
    if (trimmedSearch) {
      queryParams.search = trimmedSearch
    }
    if (typeof params?.isActive === 'boolean') {
      queryParams.isActive = params.isActive
    }

    const response = await apiClient.get<ApiResponse<Branch[]>>('/Branches', {
      params: queryParams,
    })
    return response.data.data
  },

  getBranchById: async (id: string): Promise<Branch> => {
    const response = await apiClient.get<ApiResponse<Branch>>(`/Branches/${id}`)
    return response.data.data
  },

  createBranch: async (data: BranchPayload): Promise<Branch> => {
    const response = await apiClient.post<ApiResponse<Branch>>(
      '/Branches',
      data,
    )
    return response.data.data
  },

  updateBranch: async (id: string, data: BranchPayload): Promise<Branch> => {
    const response = await apiClient.put<ApiResponse<Branch>>(
      `/Branches/${id}`,
      data,
    )
    return response.data.data
  },

  activateBranch: async (id: string): Promise<Branch> => {
    const response = await apiClient.patch<ApiResponse<Branch>>(
      `/Branches/${id}/activate`,
    )
    return response.data.data
  },

  deactivateBranch: async (id: string): Promise<Branch> => {
    const response = await apiClient.patch<ApiResponse<Branch>>(
      `/Branches/${id}/deactivate`,
    )
    return response.data.data
  },

  deleteBranch: async (id: string): Promise<void> => {
    await apiClient.delete(`/Branches/${id}`)
  },

  resolveMapUrl: async (url: string): Promise<ResolvedMapLocation> => {
    const response = await apiClient.get<ApiResponse<ResolvedMapLocation>>(
      '/Branches/resolve-map-url',
      { params: { url } },
    )
    return response.data.data
  },
}
