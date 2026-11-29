import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type { MyTenant, UpdateMyTenantPayload } from './types'

export const myTenantApi = {
  getMyTenants: async (): Promise<MyTenant[]> => {
    const response = await apiClient.get<ApiResponse<MyTenant[]>>('/tenants/me')
    return response.data.data ?? []
  },

  updateMyTenant: async (payload: UpdateMyTenantPayload): Promise<MyTenant> => {
    const response = await apiClient.put<ApiResponse<MyTenant>>(
      '/tenants/me',
      payload,
    )
    return response.data.data
  },
}
