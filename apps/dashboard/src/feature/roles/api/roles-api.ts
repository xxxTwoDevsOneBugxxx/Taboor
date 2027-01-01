import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  CreateRolePayload,
  PagedResponse,
  PagedRolesParams,
  PermissionGroup,
  PermissionItem,
  RoleActivityItem,
  RoleAssignedUser,
  RoleDetail,
  RoleListItem,
  RolesSummary,
  UpdateRolePayload,
} from '../roles-types'

export const rolesApi = {
  getSummary: async (): Promise<RolesSummary> => {
    const response =
      await apiClient.get<ApiResponse<RolesSummary>>('/platform/roles/summary')
    return response.data.data
  },

  getRoles: async (
    params: PagedRolesParams = {},
  ): Promise<PagedResponse<RoleListItem>> => {
    const queryParams: Record<string, unknown> = {
      pageNumber: params.pageNumber ?? 1,
      pageSize: params.pageSize ?? 10,
      sortDescending: params.sortDescending ?? false,
    }
    if (params.search?.trim()) queryParams.search = params.search.trim()
    if (params.isActive !== null && params.isActive !== undefined) {
      queryParams.isActive = params.isActive
    }
    if (params.isSystemRole !== null && params.isSystemRole !== undefined) {
      queryParams.isSystemRole = params.isSystemRole
    }
    if (params.sortBy) queryParams.sortBy = params.sortBy

    const response = await apiClient.get<ApiResponse<RoleListItem[]>>(
      '/platform/roles',
      { params: queryParams },
    )

    const pagination = response.data.pagination
    const items = response.data.data
    return {
      items,
      pageNumber: pagination?.pageNumber ?? params.pageNumber ?? 1,
      pageSize: pagination?.pageSize ?? params.pageSize ?? 10,
      totalCount: pagination?.totalCount ?? items.length,
      totalPages: pagination?.totalPages ?? 1,
    }
  },

  getRoleById: async (id: string): Promise<RoleDetail> => {
    const response = await apiClient.get<ApiResponse<RoleDetail>>(
      `/platform/roles/${id}`,
    )
    return response.data.data
  },

  createRole: async (payload: CreateRolePayload): Promise<RoleDetail> => {
    const response = await apiClient.post<ApiResponse<RoleDetail>>(
      '/platform/roles',
      payload,
    )
    return response.data.data
  },

  updateRole: async (
    id: string,
    payload: UpdateRolePayload,
  ): Promise<RoleDetail> => {
    const response = await apiClient.put<ApiResponse<RoleDetail>>(
      `/platform/roles/${id}`,
      payload,
    )
    return response.data.data
  },

  activateRole: async (id: string): Promise<void> => {
    await apiClient.patch(`/platform/roles/${id}/activate`)
  },

  deactivateRole: async (id: string): Promise<void> => {
    await apiClient.patch(`/platform/roles/${id}/deactivate`)
  },

  deleteRole: async (id: string): Promise<void> => {
    await apiClient.delete(`/platform/roles/${id}`)
  },

  getRolePermissions: async (id: string): Promise<string[]> => {
    const response = await apiClient.get<ApiResponse<string[]>>(
      `/platform/roles/${id}/permissions`,
    )
    return response.data.data
  },

  updateRolePermissions: async (
    id: string,
    permissions: string[],
  ): Promise<string[]> => {
    const response = await apiClient.put<ApiResponse<string[]>>(
      `/platform/roles/${id}/permissions`,
      { permissions },
    )
    return response.data.data
  },

  getRoleAssignedUsers: async (
    id: string,
    params: { pageNumber?: number; pageSize?: number; search?: string } = {},
  ): Promise<PagedResponse<RoleAssignedUser>> => {
    const queryParams: Record<string, unknown> = {
      pageNumber: params.pageNumber ?? 1,
      pageSize: params.pageSize ?? 20,
    }
    if (params.search?.trim()) queryParams.search = params.search.trim()

    const response = await apiClient.get<ApiResponse<RoleAssignedUser[]>>(
      `/platform/roles/${id}/users`,
      { params: queryParams },
    )
    const pagination = response.data.pagination
    const items = response.data.data
    return {
      items,
      pageNumber: pagination?.pageNumber ?? params.pageNumber ?? 1,
      pageSize: pagination?.pageSize ?? params.pageSize ?? 20,
      totalCount: pagination?.totalCount ?? items.length,
      totalPages: pagination?.totalPages ?? 1,
    }
  },

  getAvailablePermissions: async (): Promise<PermissionItem[]> => {
    const response = await apiClient.get<ApiResponse<PermissionItem[]>>(
      '/platform/permissions',
    )
    return response.data.data
  },

  getGroupedPermissions: async (): Promise<PermissionGroup[]> => {
    const response = await apiClient.get<ApiResponse<PermissionGroup[]>>(
      '/platform/permissions/grouped',
    )
    return response.data.data
  },

  getMyPermissions: async (): Promise<string[]> => {
    const response = await apiClient.get<ApiResponse<string[]>>(
      '/platform/permissions/me',
    )
    return response.data.data
  },

  getRoleActivity: async (
    roleId: string,
    params: { pageNumber?: number; pageSize?: number } = {},
  ): Promise<PagedResponse<RoleActivityItem>> => {
    const response = await apiClient.get<ApiResponse<RoleActivityItem[]>>(
      `/platform/roles/${encodeURIComponent(roleId)}/activity`,
      { params },
    )
    const pagination = response.data.pagination
    const items = response.data.data
    return {
      items,
      pageNumber: pagination?.pageNumber ?? params.pageNumber ?? 1,
      pageSize: pagination?.pageSize ?? params.pageSize ?? 15,
      totalCount: pagination?.totalCount ?? items.length,
      totalPages: pagination?.totalPages ?? 1,
    }
  },
}
