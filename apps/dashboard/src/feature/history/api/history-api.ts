import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  HistoryActorOption,
  HistoryDetail,
  HistoryFiltersResponse,
  HistoryPagedResponse,
  HistoryQueryParams,
  HistorySummary,
  RecordHistoryViewPayload,
} from '../history-types'

export const historyApi = {
  getSummary: async (tzOffsetMinutes: number): Promise<HistorySummary> => {
    const response = await apiClient.get<ApiResponse<HistorySummary>>(
      '/platform/history/summary',
      { params: { tzOffsetMinutes } },
    )
    return response.data.data
  },

  getHistory: async (
    params: HistoryQueryParams = {},
  ): Promise<HistoryPagedResponse> => {
    const response = await apiClient.get<ApiResponse<HistoryPagedResponse>>(
      '/platform/history',
      { params },
    )
    return response.data.data
  },

  getById: async (id: string): Promise<HistoryDetail> => {
    const response = await apiClient.get<ApiResponse<HistoryDetail>>(
      `/platform/history/${encodeURIComponent(id)}`,
    )
    return response.data.data
  },

  getFilters: async (): Promise<HistoryFiltersResponse> => {
    const response = await apiClient.get<ApiResponse<HistoryFiltersResponse>>(
      '/platform/history/filters',
    )
    return response.data.data
  },

  searchActors: async (search?: string): Promise<HistoryActorOption[]> => {
    const response = await apiClient.get<ApiResponse<HistoryActorOption[]>>(
      '/platform/history/actors',
      { params: search ? { search } : undefined },
    )
    return response.data.data
  },

  recordView: async (
    payload: RecordHistoryViewPayload,
  ): Promise<{ recorded: boolean }> => {
    const response = await apiClient.post<ApiResponse<{ recorded: boolean }>>(
      '/platform/history/views',
      payload,
    )
    return response.data.data
  },
}
