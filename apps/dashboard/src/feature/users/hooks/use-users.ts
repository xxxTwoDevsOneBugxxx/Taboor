import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { toast } from '#/components/ui/toast'
import { usersApi } from '../api/users-api'
import type {
  CreateUserPayload,
  PagedUsersParams,
  TenantRole,
  UpdateUserPayload,
} from '../users-types'

export const USERS_QUERY_KEY = ['platform-users'] as const

function extractErrorMessage(error: unknown, fallback: string): string {
  const err = error as AxiosError<{ message?: string; errors?: string[] }> | undefined
  return (
    err?.response?.data.errors?.[0] ?? err?.response?.data.message ?? fallback
  )
}

export function useUsersSummary(enabled = true) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, 'summary'],
    queryFn: () => usersApi.getSummary(),
    enabled,
    staleTime: 30_000,
    refetchInterval: 60_000,
  })
}

export function usePlatformUsers(params: PagedUsersParams, enabled = true) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, params],
    queryFn: () => usersApi.getUsers(params),
    enabled,
    placeholderData: (prev) => prev,
  })
}

export function usePlatformUser(id: string | null, enabled = true) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, 'detail', id],
    queryFn: () => usersApi.getUserById(id!),
    enabled: Boolean(id) && enabled,
  })
}

export function useUserSessions(id: string | null, enabled = true) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, 'sessions', id],
    queryFn: () => usersApi.getUserSessions(id!),
    enabled: Boolean(id) && enabled,
  })
}

export function useUserActivity(
  id: string | null,
  pageNumber = 1,
  pageSize = 15,
  enabled = true,
) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, 'activity', id, pageNumber, pageSize],
    queryFn: () => usersApi.getUserActivity(id!, pageNumber, pageSize),
    enabled: Boolean(id) && enabled,
  })
}

export function useTenantsLookup(search: string, enabled = true) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, 'tenants-lookup', search],
    queryFn: () => usersApi.getTenantsLookup(search),
    enabled,
  })
}

export function usePermanentDeleteEligibility(
  id: string | null,
  enabled = true,
) {
  return useQuery({
    queryKey: [...USERS_QUERY_KEY, 'permanent-delete-eligibility', id],
    queryFn: () => usersApi.getPermanentDeleteEligibility(id!),
    enabled: Boolean(id) && enabled,
    retry: false,
  })
}

export function useCreateUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (payload: CreateUserPayload) => usersApi.createUser(payload),
    onSuccess: (res) => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      if (res.emailDelivered) {
        toast.add({ title: t('toasts.createdAndInvited'), type: 'success' })
      } else {
        toast.add({ title: t('toasts.createdEmailFailed'), type: 'warning' })
      }
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useUpdateUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: UpdateUserPayload }) =>
      usersApi.updateUser(id, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.updated'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useUpdateUserRoles() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({ id, roleIds }: { id: string; roleIds: string[] }) =>
      usersApi.updateUserRoles(id, roleIds),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: ['my-platform-permissions'] })
      void queryClient.invalidateQueries({ queryKey: ['platform-dashboard'] })
      toast.add({ title: t('toasts.rolesUpdated'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useRequestEmailChange() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({ id, newEmail }: { id: string; newEmail: string }) =>
      usersApi.requestEmailChange(id, newEmail),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.emailChangeRequested'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useResendInvitation() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.resendInvitation(id),
    onSuccess: (res) => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      if (res.emailDelivered) {
        toast.add({ title: t('toasts.invitationSent'), type: 'success' })
      } else {
        toast.add({ title: t('toasts.createdEmailFailed'), type: 'warning' })
      }
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useCancelInvitation() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.cancelInvitation(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.invitationCancelled'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useBlockUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({
      id,
      reason,
      blockedUntil,
    }: {
      id: string
      reason: string
      blockedUntil: string | null
    }) => usersApi.blockUser(id, reason, blockedUntil),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.blocked'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useUnblockUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.unblockUser(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.unblocked'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useResetUserPassword() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.resetPassword(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.passwordResetSent'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useSoftDeleteUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.softDeleteUser(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.deleted'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useRestoreUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.restoreUser(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.restored'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function usePermanentDeleteUser() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({ id, confirmEmail }: { id: string; confirmEmail: string }) =>
      usersApi.permanentDeleteUser(id, confirmEmail),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.permanentlyDeleted'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useRevokeUserSession() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({ id, sessionId }: { id: string; sessionId: string }) =>
      usersApi.revokeUserSession(id, sessionId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.sessionRevoked'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useRevokeAllUserSessions() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: (id: string) => usersApi.revokeAllUserSessions(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.allSessionsRevoked'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useAddUserMembership() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({
      userId,
      tenantId,
      role,
      jobTitle,
    }: {
      userId: string
      tenantId: string
      role: TenantRole
      jobTitle?: string | null
    }) => usersApi.addMembership(userId, { tenantId, role, jobTitle }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.membershipAdded'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useUpdateUserMembership() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({
      userId,
      membershipId,
      role,
      jobTitle,
    }: {
      userId: string
      membershipId: string
      role: TenantRole
      jobTitle?: string | null
    }) => usersApi.updateMembership(userId, membershipId, { role, jobTitle }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.membershipUpdated'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useRemoveUserMembership() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('users')

  return useMutation({
    mutationFn: ({
      userId,
      membershipId,
    }: {
      userId: string
      membershipId: string
    }) => usersApi.removeMembership(userId, membershipId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: USERS_QUERY_KEY })
      toast.add({ title: t('toasts.membershipRemoved'), type: 'success' })
    },
    onError: (err) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(err, t('toasts.error')),
        type: 'error',
      })
    },
  })
}
