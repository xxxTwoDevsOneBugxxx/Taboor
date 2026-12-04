import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { toast } from '#/components/ui/toast'
import { BRANCHES_QUERY_KEY } from '#/feature/branches/hooks/use-branches'
import { useTenantStore } from '#/feature/my-tenant/tenant-store'
import { MY_TENANTS_QUERY_KEY } from '#/feature/my-tenant/use-current-tenant'
import type { ApiResponse } from '#/types/api'
import { servicesApi } from '../api/services-api'
import type { ServiceFilterParams, ServicePayload } from '../services-types'

export const SERVICES_QUERY_KEY = ['services'] as const

function extractErrorMessage(error: unknown, fallback: string): string {
  const err = error as AxiosError<ApiResponse<unknown>>
  return (
    err.response?.data?.errors?.[0] ??
    err.response?.data?.message ??
    err.message ??
    fallback
  )
}

export function useServices(params?: ServiceFilterParams) {
  const activeTenantId = useTenantStore((s) => s.activeTenantId)

  return useQuery({
    queryKey: [...SERVICES_QUERY_KEY, activeTenantId, params ?? {}],
    queryFn: () => servicesApi.getServices(params),
    enabled: Boolean(activeTenantId),
  })
}

export function useCreateService() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('services')

  return useMutation({
    mutationFn: (data: ServicePayload) => servicesApi.createService(data),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: SERVICES_QUERY_KEY })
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

export function useUpdateService() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('services')

  return useMutation({
    mutationFn: ({ id, data }: { id: string; data: ServicePayload }) =>
      servicesApi.updateService(id, data),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: SERVICES_QUERY_KEY })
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

export function useActivateService() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('services')

  return useMutation({
    mutationFn: (id: string) => servicesApi.activateService(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: SERVICES_QUERY_KEY })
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

export function useDeactivateService() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('services')

  return useMutation({
    mutationFn: (id: string) => servicesApi.deactivateService(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: SERVICES_QUERY_KEY })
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

export function useDeleteService() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('services')

  return useMutation({
    mutationFn: (id: string) => servicesApi.deleteService(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: SERVICES_QUERY_KEY })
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

export function useSetServiceBranchAssignment() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('services')

  return useMutation({
    mutationFn: ({
      serviceId,
      branchId,
      isActive,
    }: {
      serviceId: string
      branchId: string
      isActive: boolean
    }) => servicesApi.setServiceBranchAssignment(serviceId, branchId, isActive),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: SERVICES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: BRANCHES_QUERY_KEY })
      void queryClient.invalidateQueries({ queryKey: MY_TENANTS_QUERY_KEY })
      toast.add({
        title: variables.isActive
          ? t('toasts.branchAssigned')
          : t('toasts.branchUnassigned'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('toasts.branchToggleError'),
        description: extractErrorMessage(error, t('toasts.branchToggleError')),
        type: 'error',
      })
    },
  })
}
