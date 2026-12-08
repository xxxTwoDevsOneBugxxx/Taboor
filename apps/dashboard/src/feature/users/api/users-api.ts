import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  CreateUserPayload,
  CreateUserResult,
  InvitationValidation,
  PagedUsersParams,
  PagedUsersResponse,
  PermanentDeleteEligibility,
  TenantLookup,
  TenantRole,
  UpdateUserPayload,
  UserAuditLog,
  UserDetail,
  UserListItem,
  UserMembershipSummary,
  UserRoleSummary,
  UserSession,
  UsersSummary,
} from '../users-types'

export const usersApi = {
  getSummary: async (): Promise<UsersSummary> => {
    const response =
      await apiClient.get<ApiResponse<UsersSummary>>('/platform/users/summary')
    return response.data.data
  },

  getUsers: async (
    params: PagedUsersParams = {},
  ): Promise<PagedUsersResponse<UserListItem>> => {
    const queryParams: Record<string, unknown> = {
      pageNumber: params.pageNumber ?? 1,
      pageSize: params.pageSize ?? 10,
      sortDescending: params.sortDescending ?? true,
    }
    if (params.search?.trim()) queryParams.search = params.search.trim()
    if (!params.deletedOnly && params.status && params.status !== 'all') {
      queryParams.status = params.status
    }
    if (params.roleIds && params.roleIds.length > 0) {
      queryParams.roleIds = params.roleIds
    }
    if (
      params.emailConfirmed !== null &&
      params.emailConfirmed !== undefined
    ) {
      queryParams.emailConfirmed = params.emailConfirmed
    }
    if (params.sortBy) queryParams.sortBy = params.sortBy

    const endpoint = params.deletedOnly
      ? '/platform/users/deleted'
      : '/platform/users'

    const response = await apiClient.get<ApiResponse<UserListItem[]>>(
      endpoint,
      {
        params: queryParams,
        paramsSerializer: { indexes: null },
      },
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

  getUserById: async (id: string): Promise<UserDetail> => {
    const response = await apiClient.get<ApiResponse<UserDetail>>(
      `/platform/users/${id}`,
    )
    return response.data.data
  },

  createUser: async (payload: CreateUserPayload): Promise<CreateUserResult> => {
    const response = await apiClient.post<ApiResponse<CreateUserResult>>(
      '/platform/users',
      payload,
    )
    return response.data.data
  },

  updateUser: async (
    id: string,
    payload: UpdateUserPayload,
  ): Promise<UserDetail> => {
    const response = await apiClient.put<ApiResponse<UserDetail>>(
      `/platform/users/${id}`,
      payload,
    )
    return response.data.data
  },

  updateUserRoles: async (
    id: string,
    roleIds: string[],
  ): Promise<UserRoleSummary[]> => {
    const response = await apiClient.put<ApiResponse<UserRoleSummary[]>>(
      `/platform/users/${id}/roles`,
      { roleIds },
    )
    return response.data.data
  },

  requestEmailChange: async (id: string, newEmail: string): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/email-change`, { newEmail })
  },

  resendInvitation: async (id: string): Promise<CreateUserResult> => {
    const response = await apiClient.post<ApiResponse<CreateUserResult>>(
      `/platform/users/${id}/invitation/resend`,
    )
    return response.data.data
  },

  cancelInvitation: async (id: string): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/invitation/cancel`)
  },

  blockUser: async (
    id: string,
    reason: string,
    blockedUntil: string | null,
  ): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/block`, {
      reason,
      blockedUntil,
    })
  },

  unblockUser: async (id: string): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/unblock`)
  },

  resetPassword: async (id: string): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/reset-password`)
  },

  softDeleteUser: async (id: string): Promise<void> => {
    await apiClient.delete(`/platform/users/${id}`)
  },

  restoreUser: async (id: string): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/restore`)
  },

  getPermanentDeleteEligibility: async (
    id: string,
  ): Promise<PermanentDeleteEligibility> => {
    const response = await apiClient.get<
      ApiResponse<PermanentDeleteEligibility>
    >(`/platform/users/${id}/permanent-delete-eligibility`)
    return response.data.data
  },

  permanentDeleteUser: async (
    id: string,
    confirmEmail: string,
  ): Promise<void> => {
    await apiClient.post(`/platform/users/${id}/permanent-delete`, {
      confirmEmail,
    })
  },

  getUserSessions: async (id: string): Promise<UserSession[]> => {
    const response = await apiClient.get<ApiResponse<UserSession[]>>(
      `/platform/users/${id}/sessions`,
    )
    return response.data.data
  },

  revokeUserSession: async (id: string, sessionId: string): Promise<void> => {
    await apiClient.delete(`/platform/users/${id}/sessions/${sessionId}`)
  },

  revokeAllUserSessions: async (id: string): Promise<void> => {
    await apiClient.delete(`/platform/users/${id}/sessions`)
  },

  getUserActivity: async (
    id: string,
    pageNumber = 1,
    pageSize = 20,
  ): Promise<PagedUsersResponse<UserAuditLog>> => {
    const response = await apiClient.get<ApiResponse<UserAuditLog[]>>(
      `/platform/users/${id}/activity`,
      { params: { pageNumber, pageSize } },
    )
    const pagination = response.data.pagination
    const items = response.data.data
    return {
      items,
      pageNumber: pagination?.pageNumber ?? pageNumber,
      pageSize: pagination?.pageSize ?? pageSize,
      totalCount: pagination?.totalCount ?? items.length,
      totalPages: pagination?.totalPages ?? 1,
    }
  },

  getTenantsLookup: async (search?: string): Promise<TenantLookup[]> => {
    const response = await apiClient.get<ApiResponse<TenantLookup[]>>(
      '/platform/users/tenants-lookup',
      { params: search ? { search } : undefined },
    )
    return response.data.data
  },

  addMembership: async (
    userId: string,
    payload: { tenantId: string; role: TenantRole; jobTitle?: string | null },
  ): Promise<UserMembershipSummary> => {
    const response = await apiClient.post<ApiResponse<UserMembershipSummary>>(
      `/platform/users/${userId}/memberships`,
      payload,
    )
    return response.data.data
  },

  updateMembership: async (
    userId: string,
    membershipId: string,
    payload: { role: TenantRole; jobTitle?: string | null },
  ): Promise<UserMembershipSummary> => {
    const response = await apiClient.put<ApiResponse<UserMembershipSummary>>(
      `/platform/users/${userId}/memberships/${membershipId}`,
      payload,
    )
    return response.data.data
  },

  removeMembership: async (
    userId: string,
    membershipId: string,
  ): Promise<void> => {
    await apiClient.delete(
      `/platform/users/${userId}/memberships/${membershipId}`,
    )
  },

  validateInvitation: async (token: string): Promise<InvitationValidation> => {
    const response = await apiClient.get<ApiResponse<InvitationValidation>>(
      '/invitations/validate',
      { params: { token } },
    )
    return response.data.data
  },

  acceptInvitation: async (
    token: string,
    newPassword: string,
  ): Promise<void> => {
    await apiClient.post('/invitations/accept', { token, newPassword })
  },

  verifyEmailChange: async (token: string): Promise<void> => {
    await apiClient.post('/invitations/verify-email-change', { token })
  },
}
