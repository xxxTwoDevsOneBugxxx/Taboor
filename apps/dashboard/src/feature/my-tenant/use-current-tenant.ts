import * as React from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { toast } from '#/components/ui/toast'
import { useAuthStore } from '#/feature/auth/auth-store'
import { isPlatformAdmin } from '#/lib/isPlatformAdmin'
import type { ApiResponse } from '#/types/api'
import { myTenantApi } from './api'
import { useTenantStore } from './tenant-store'
import type { MyTenant, UpdateMyTenantPayload } from './types'

export const MY_TENANTS_QUERY_KEY = ['my-tenants'] as const

export function useCurrentTenant() {
  const queryClient = useQueryClient()
  const isAuthenticated = useAuthStore((s) => s.isAuthenticated)
  const user = useAuthStore((s) => s.user)
  const activeTenantId = useTenantStore((s) => s.activeTenantId)
  const setActiveTenantId = useTenantStore((s) => s.setActiveTenantId)

  const isBusinessUser = isAuthenticated && !isPlatformAdmin(user)

  const query = useQuery({
    queryKey: MY_TENANTS_QUERY_KEY,
    queryFn: myTenantApi.getMyTenants,
    enabled: isBusinessUser,
    staleTime: 60_000,
  })

  const tenants = query.data ?? []

  const activeTenant = React.useMemo<MyTenant | null>(() => {
    if (tenants.length === 0) return null
    if (activeTenantId) {
      const matched = tenants.find((t) => t.id === activeTenantId)
      if (matched) return matched
    }
    return tenants[0]
  }, [tenants, activeTenantId])

  React.useEffect(() => {
    if (tenants.length === 0) return
    const hasValidSelection =
      Boolean(activeTenantId) && tenants.some((t) => t.id === activeTenantId)
    if (!hasValidSelection) {
      setActiveTenantId(tenants[0].id)
    }
  }, [tenants, activeTenantId, setActiveTenantId])

  const switchTenant = React.useCallback(
    (tenantId: string) => {
      if (tenantId === activeTenantId) return
      setActiveTenantId(tenantId)
      void queryClient.invalidateQueries({
        predicate: (q) => q.queryKey[0] !== MY_TENANTS_QUERY_KEY[0],
      })
    },
    [activeTenantId, setActiveTenantId, queryClient],
  )

  const isOwner = activeTenant?.role === 'Owner'
  const isAdmin = activeTenant?.role === 'Admin'
  const canManageBranches = isOwner || isAdmin
  const canManageServices = isOwner || isAdmin
  const isSuspended = activeTenant?.status === 'Suspended'
  const isSubscriptionOperational = Boolean(
    activeTenant?.subscription?.isOperational,
  )
  const isOperational = Boolean(
    activeTenant && !isSuspended && isSubscriptionOperational,
  )

  return {
    tenants,
    activeTenant,
    switchTenant,
    isOwner,
    isAdmin,
    canManageBranches,
    canManageServices,
    isSuspended,
    isSubscriptionOperational,
    isOperational,
    isLoading: query.isLoading,
    isError: query.isError,
  }
}

export function useUpdateMyTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('common')

  return useMutation({
    mutationFn: (payload: UpdateMyTenantPayload) =>
      myTenantApi.updateMyTenant(payload),
    onSuccess: (updatedTenant) => {
      queryClient.setQueryData<MyTenant[]>(MY_TENANTS_QUERY_KEY, (old) => {
        if (!old) return [updatedTenant]
        return old.map((item) =>
          item.id === updatedTenant.id ? updatedTenant : item,
        )
      })

      toast.add({
        title: t('workspace.settings.saveSuccess'),
        type: 'success',
      })
    },
    onError: (error: AxiosError<ApiResponse<unknown>>) => {
      toast.add({
        title: t('workspace.settings.saveError'),
        description:
          error.response?.data?.errors?.[0] ??
          error.response?.data?.message ??
          error.message,
        type: 'error',
      })
    },
  })
}
