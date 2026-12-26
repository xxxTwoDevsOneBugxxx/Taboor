import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  PlatformDashboardActionsDto,
  PlatformDashboardActionsParams,
  PlatformDashboardActivityDto,
  PlatformDashboardActivityParams,
  PlatformDashboardHealthDto,
  PlatformDashboardSummaryDto,
  PlatformDashboardSummaryParams,
  PlatformDashboardTrendsDto,
  PlatformDashboardTrendsParams,
} from '../platform-dashboard-types'

export const platformDashboardApi = {
  getSummary: async (
    params?: PlatformDashboardSummaryParams,
    signal?: AbortSignal,
  ): Promise<PlatformDashboardSummaryDto> => {
    const res = await apiClient.get<ApiResponse<PlatformDashboardSummaryDto>>(
      '/platform/dashboard/summary',
      {
        params,
        signal,
      },
    )
    return res.data.data
  },

  getActions: async (
    params?: PlatformDashboardActionsParams,
    signal?: AbortSignal,
  ): Promise<PlatformDashboardActionsDto> => {
    const res = await apiClient.get<ApiResponse<PlatformDashboardActionsDto>>(
      '/platform/dashboard/actions',
      {
        params,
        signal,
      },
    )
    return res.data.data
  },

  getTrends: async (
    params?: PlatformDashboardTrendsParams,
    signal?: AbortSignal,
  ): Promise<PlatformDashboardTrendsDto> => {
    const res = await apiClient.get<ApiResponse<PlatformDashboardTrendsDto>>(
      '/platform/dashboard/trends',
      {
        params,
        signal,
      },
    )
    return res.data.data
  },

  getActivity: async (
    params?: PlatformDashboardActivityParams,
    signal?: AbortSignal,
  ): Promise<PlatformDashboardActivityDto> => {
    const res = await apiClient.get<ApiResponse<PlatformDashboardActivityDto>>(
      '/platform/dashboard/activity',
      {
        params,
        signal,
      },
    )
    return res.data.data
  },

  getHealth: async (
    signal?: AbortSignal,
  ): Promise<PlatformDashboardHealthDto> => {
    const res = await apiClient.get<ApiResponse<PlatformDashboardHealthDto>>(
      '/platform/dashboard/health',
      { signal },
    )
    return res.data.data
  },
}
