import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  AnalyticsReportResponse,
  CommercialReportRow,
  CommercialReportTableParams,
  FeatureReportRow,
  FeaturesReportTableParams,
  PagedReportResult,
  PlansUtilizationParams,
  ReportFilterState,
  ReportsLandingResponse,
  SubscriptionReportRow,
  SubscriptionsReportTableParams,
  TenantQuotaUtilizationRow,
  TenantReportRow,
  TenantsReportTableParams,
  UserReportRow,
  UsersReportTableParams,
} from '../types/report-types'

function extractPaged<T>(
  response: ApiResponse<T[]>,
  pageNumber = 1,
  pageSize = 10,
): PagedReportResult<T> {
  const items = response.data
  const totalCount = response.pagination?.totalCount ?? items.length
  const totalPages =
    response.pagination?.totalPages ?? Math.max(1, Math.ceil(totalCount / pageSize))

  return {
    items,
    totalCount,
    pageNumber: response.pagination?.pageNumber ?? pageNumber,
    pageSize: response.pagination?.pageSize ?? pageSize,
    totalPages,
  }
}

export const reportsApi = {
  getLanding: async (
    params: ReportFilterState | string = 'Last30Days',
  ): Promise<ReportsLandingResponse> => {
    const queryParams =
      typeof params === 'string' ? { preset: params } : params
    const response = await apiClient.get<ApiResponse<ReportsLandingResponse>>(
      '/platform/reports/landing',
      { params: queryParams },
    )
    return response.data.data
  },

  getTenantsReport: async (
    params: ReportFilterState,
  ): Promise<AnalyticsReportResponse> => {
    const response = await apiClient.get<ApiResponse<AnalyticsReportResponse>>(
      '/platform/reports/tenants',
      { params },
    )
    return response.data.data
  },

  getTenantsTable: async (
    params: TenantsReportTableParams,
  ): Promise<PagedReportResult<TenantReportRow>> => {
    const response = await apiClient.get<ApiResponse<TenantReportRow[]>>(
      '/platform/reports/tenants/table',
      { params },
    )
    return extractPaged(response.data, params.pageNumber, params.pageSize)
  },

  getSubscriptionsReport: async (
    params: ReportFilterState,
  ): Promise<AnalyticsReportResponse> => {
    const response = await apiClient.get<ApiResponse<AnalyticsReportResponse>>(
      '/platform/reports/subscriptions',
      { params },
    )
    return response.data.data
  },

  getSubscriptionsTable: async (
    params: SubscriptionsReportTableParams,
  ): Promise<PagedReportResult<SubscriptionReportRow>> => {
    const response = await apiClient.get<ApiResponse<SubscriptionReportRow[]>>(
      '/platform/reports/subscriptions/table',
      { params },
    )
    return extractPaged(response.data, params.pageNumber, params.pageSize)
  },

  getPlansReport: async (
    params: ReportFilterState,
  ): Promise<AnalyticsReportResponse> => {
    const response = await apiClient.get<ApiResponse<AnalyticsReportResponse>>(
      '/platform/reports/plans',
      { params },
    )
    return response.data.data
  },

  getPlansUtilization: async (
    params: PlansUtilizationParams,
  ): Promise<PagedReportResult<TenantQuotaUtilizationRow>> => {
    const response = await apiClient.get<ApiResponse<TenantQuotaUtilizationRow[]>>(
      '/platform/reports/plans/utilization',
      { params },
    )
    return extractPaged(response.data, params.pageNumber, params.pageSize)
  },

  getUsersReport: async (
    params: ReportFilterState,
  ): Promise<AnalyticsReportResponse> => {
    const response = await apiClient.get<ApiResponse<AnalyticsReportResponse>>(
      '/platform/reports/users',
      { params },
    )
    return response.data.data
  },

  getUsersTable: async (
    params: UsersReportTableParams,
  ): Promise<PagedReportResult<UserReportRow>> => {
    const response = await apiClient.get<ApiResponse<UserReportRow[]>>(
      '/platform/reports/users/table',
      { params },
    )
    return extractPaged(response.data, params.pageNumber, params.pageSize)
  },

  getFeaturesReport: async (
    params: ReportFilterState,
  ): Promise<AnalyticsReportResponse> => {
    const response = await apiClient.get<ApiResponse<AnalyticsReportResponse>>(
      '/platform/reports/features',
      { params },
    )
    return response.data.data
  },

  getFeaturesTable: async (
    params: FeaturesReportTableParams,
  ): Promise<PagedReportResult<FeatureReportRow>> => {
    const response = await apiClient.get<ApiResponse<FeatureReportRow[]>>(
      '/platform/reports/features/table',
      { params },
    )
    return extractPaged(response.data, params.pageNumber, params.pageSize)
  },

  getCommercialReport: async (
    params: ReportFilterState,
  ): Promise<AnalyticsReportResponse> => {
    const response = await apiClient.get<ApiResponse<AnalyticsReportResponse>>(
      '/platform/reports/commercial',
      { params },
    )
    return response.data.data
  },

  getCommercialTable: async (
    params: CommercialReportTableParams,
  ): Promise<PagedReportResult<CommercialReportRow>> => {
    const response = await apiClient.get<ApiResponse<CommercialReportRow[]>>(
      '/platform/reports/commercial/table',
      { params },
    )
    return extractPaged(response.data, params.pageNumber, params.pageSize)
  },
}
