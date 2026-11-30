import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { toast } from '#/components/ui/toast'
import { useTenantStore } from '#/feature/my-tenant/tenant-store'
import { MY_TENANTS_QUERY_KEY } from '#/feature/my-tenant/use-current-tenant'
import type { ApiResponse } from '#/types/api'
import { branchesApi } from '../api/branches-api'
import type { BranchFilterParams, BranchPayload } from '../branches-types'

export const BRANCHES_QUERY_KEY = ['branches'] as const

function extractErrorMessage(error: unknown, fallback: string): string {
  const err = error as AxiosError<ApiResponse<unknown>>
  return (
    err.response?.data?.errors?.[0] ??
    err.response?.data?.message ??
    err.message ??
    fallback
  )
}

export function useBranches(params?: BranchFilterParams) {
  const activeTenantId = useTenantStore((s) => s.activeTenantId)

  return useQuery({
    queryKey: [...BRANCHES_QUERY_KEY, activeTenantId, params ?? {}],
    queryFn: () => branchesApi.getBranches(params),
    enabled: Boolean(activeTenantId),
  })
}

export function useCreateBranch() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('branches')

  return useMutation({
    mutationFn: (data: BranchPayload) => branchesApi.createBranch(data),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: BRANCHES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: MY_TENANTS_QUERY_KEY })
      toast.add({
        title: t('toasts.created'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.saveError'),
        description: extractErrorMessage(error, t('toasts.saveError')),
        type: 'error',
      })
    },
  })
}

export function useUpdateBranch() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('branches')

  return useMutation({
    mutationFn: ({ id, data }: { id: string; data: BranchPayload }) =>
      branchesApi.updateBranch(id, data),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: BRANCHES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: MY_TENANTS_QUERY_KEY })
      toast.add({
        title: t('toasts.updated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.saveError'),
        description: extractErrorMessage(error, t('toasts.saveError')),
        type: 'error',
      })
    },
  })
}

export function useActivateBranch() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('branches')

  return useMutation({
    mutationFn: (id: string) => branchesApi.activateBranch(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: BRANCHES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: MY_TENANTS_QUERY_KEY })
      toast.add({
        title: t('toasts.activated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.toggleError'),
        description: extractErrorMessage(error, t('toasts.toggleError')),
        type: 'error',
      })
    },
  })
}

export function useDeactivateBranch() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('branches')

  return useMutation({
    mutationFn: (id: string) => branchesApi.deactivateBranch(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: BRANCHES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: MY_TENANTS_QUERY_KEY })
      toast.add({
        title: t('toasts.deactivated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.toggleError'),
        description: extractErrorMessage(error, t('toasts.toggleError')),
        type: 'error',
      })
    },
  })
}

export function useDeleteBranch() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('branches')

  return useMutation({
    mutationFn: (id: string) => branchesApi.deleteBranch(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: BRANCHES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: MY_TENANTS_QUERY_KEY })
      toast.add({
        title: t('toasts.deleted'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.deleteError'),
        description: extractErrorMessage(error, t('toasts.deleteError')),
        type: 'error',
      })
    },
  })
}

export function useResolveMapUrl() {
  return useMutation({
    mutationFn: (url: string) => branchesApi.resolveMapUrl(url),
  })
}
