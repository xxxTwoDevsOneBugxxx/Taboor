import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { toast } from '#/components/ui/toast'
import { useAuthStore } from '#/feature/auth/auth-store'
import { isPlatformAdmin } from '#/lib/isPlatformAdmin'
import { rolesApi } from '../api/roles-api'
import type {
  CreateRolePayload,
  PagedRolesParams,
  UpdateRolePayload,
} from '../roles-types'

export const ROLES_QUERY_KEY = ['platform-roles'] as const
export const PERMISSIONS_QUERY_KEY = ['platform-permissions'] as const
export const MY_PERMISSIONS_QUERY_KEY = ['my-platform-permissions'] as const

function extractErrorMessage(error: unknown, fallback: string): string {
  const err = error as AxiosError<{ message?: string; errors?: string[] }> | undefined
  return (
    err?.response?.data.errors?.[0] ?? err?.response?.data.message ?? fallback
  )
}

export function useMyPlatformPermissions() {
  const { isAuthenticated, user } = useAuthStore()
  const enabled = isAuthenticated && isPlatformAdmin(user)

  return useQuery({
    queryKey: [...MY_PERMISSIONS_QUERY_KEY, user?.id ?? 'anon'],
    queryFn: () => rolesApi.getMyPermissions(),
    enabled,
    staleTime: 60_000,
  })
}

export function useHasPlatformPermission(permission: string): boolean {
  const { data } = useMyPlatformPermissions()
  return Boolean(data?.includes(permission))
}

export function useRolesSummary(enabled = true) {
  return useQuery({
    queryKey: [...ROLES_QUERY_KEY, 'summary'],
    queryFn: () => rolesApi.getSummary(),
    enabled,
    staleTime: 30_000,
  })
}

export function usePlatformRoles(params: PagedRolesParams, enabled = true) {
  return useQuery({
    queryKey: [...ROLES_QUERY_KEY, params],
    queryFn: () => rolesApi.getRoles(params),
    enabled,
  })
}

export function usePlatformRole(id: string | null) {
  return useQuery({
    queryKey: [...ROLES_QUERY_KEY, 'detail', id],
    queryFn: () => rolesApi.getRoleById(id!),
    enabled: Boolean(id),
  })
}

export function useRoleAssignedUsers(
  roleId: string | null,
  params: { pageNumber?: number; pageSize?: number; search?: string } = {},
  enabled = true,
) {
  return useQuery({
    queryKey: [...ROLES_QUERY_KEY, 'users', roleId, params],
    queryFn: () => rolesApi.getRoleAssignedUsers(roleId!, params),
    enabled: Boolean(roleId) && enabled,
  })
}

export function useRoleActivity(
  roleId: string | null,
  params: { pageNumber?: number; pageSize?: number } = {},
  enabled = true,
) {
  const { i18n } = useTranslation()
  const lang = i18n.language || 'en'

  return useQuery({
    queryKey: [...ROLES_QUERY_KEY, 'activity', roleId, lang, params],
    queryFn: () => rolesApi.getRoleActivity(roleId!, params),
    enabled: Boolean(roleId) && enabled,
  })
}

export function useGroupedPermissions(enabled = true) {
  const { i18n } = useTranslation()
  const lang = i18n.language.startsWith('ar') ? 'ar' : 'en'

  return useQuery({
    queryKey: [...PERMISSIONS_QUERY_KEY, 'grouped', lang],
    queryFn: () => rolesApi.getGroupedPermissions(),
    enabled,
  })
}

export function useCreateRole() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('roles')

  return useMutation({
    mutationFn: (payload: CreateRolePayload) => rolesApi.createRole(payload),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      toast.add({ title: t('toasts.created'), type: 'success' })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(error, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useUpdateRole() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('roles')

  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: UpdateRolePayload }) =>
      rolesApi.updateRole(id, payload),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      queryClient.invalidateQueries({
        queryKey: [...ROLES_QUERY_KEY, 'detail', variables.id],
      })
      toast.add({ title: t('toasts.updated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(error, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useActivateRole() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('roles')

  return useMutation({
    mutationFn: (id: string) => rolesApi.activateRole(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      queryClient.invalidateQueries({ queryKey: MY_PERMISSIONS_QUERY_KEY })
      queryClient.invalidateQueries({ queryKey: ['platform-dashboard'] })
      toast.add({ title: t('toasts.activated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(error, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useDeactivateRole() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('roles')

  return useMutation({
    mutationFn: (id: string) => rolesApi.deactivateRole(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      queryClient.invalidateQueries({ queryKey: MY_PERMISSIONS_QUERY_KEY })
      queryClient.invalidateQueries({ queryKey: ['platform-dashboard'] })
      toast.add({ title: t('toasts.deactivated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(error, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useDeleteRole() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('roles')

  return useMutation({
    mutationFn: (id: string) => rolesApi.deleteRole(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      toast.add({ title: t('toasts.deleted'), type: 'success' })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(error, t('toasts.error')),
        type: 'error',
      })
    },
  })
}

export function useUpdateRolePermissions() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('roles')

  return useMutation({
    mutationFn: ({ id, permissions }: { id: string; permissions: string[] }) =>
      rolesApi.updateRolePermissions(id, permissions),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      queryClient.invalidateQueries({
        queryKey: [...ROLES_QUERY_KEY, 'detail', variables.id],
      })
      queryClient.invalidateQueries({ queryKey: MY_PERMISSIONS_QUERY_KEY })
      queryClient.invalidateQueries({ queryKey: ['platform-dashboard'] })
      toast.add({ title: t('toasts.permissionsUpdated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.error'),
        description: extractErrorMessage(error, t('toasts.error')),
        type: 'error',
      })
    },
  })
}
