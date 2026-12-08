import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { toast } from '@/components/ui/toast'
import type { AxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { plansApi } from '../api/plans-api'
import type {
  CreatePlanInput,
  PlansQueryParams,
  UpdatePlanInput,
} from '../plans-types'

export const PLANS_QUERY_KEY = ['plans'] as const

function extractErrorMessage(error: unknown, fallback: string): string {
  const err = error as AxiosError<{
    message?: string
    errors?: string[] | Record<string, string[]>
  }>
  const errs = err.response?.data.errors
  if (Array.isArray(errs) && errs.length > 0) return errs[0]
  if (errs && !Array.isArray(errs)) {
    const first = Object.values(errs).flat()[0]
    if (first) return first
  }
  return err.response?.data.message ?? fallback
}

export function usePlans(params: PlansQueryParams = { pageSize: 50 }) {
  return useQuery({
    queryKey: [...PLANS_QUERY_KEY, 'list', params],
    queryFn: () => plansApi.getPlans(params),
  })
}

export function usePlansSummary() {
  return useQuery({
    queryKey: [...PLANS_QUERY_KEY, 'summary'],
    queryFn: () => plansApi.getSummary(),
  })
}

export function usePlan(id: number | null, enabled = true) {
  return useQuery({
    queryKey: [...PLANS_QUERY_KEY, 'detail', id],
    queryFn: () => plansApi.getPlanById(id!),
    enabled: enabled && typeof id === 'number' && Number.isInteger(id) && id > 0,
  })
}

export function usePlanDeleteEligibility(id: number | null, enabled = true) {
  return useQuery({
    queryKey: [...PLANS_QUERY_KEY, 'delete-eligibility', id],
    queryFn: () => plansApi.getDeleteEligibility(id!),
    enabled: enabled && typeof id === 'number' && Number.isInteger(id) && id > 0,
  })
}

export function usePlanSubscribers(
  id: number | null,
  params: { pageNumber?: number; pageSize?: number; search?: string },
  enabled = true,
) {
  return useQuery({
    queryKey: [...PLANS_QUERY_KEY, 'subscribers', id, params],
    queryFn: () => plansApi.getSubscribers(id!, params),
    enabled: enabled && typeof id === 'number' && Number.isInteger(id) && id > 0,
  })
}

export function usePlanActivity(
  id: number | null,
  params: { pageNumber?: number; pageSize?: number },
  enabled = true,
) {
  return useQuery({
    queryKey: [...PLANS_QUERY_KEY, 'activity', id, params],
    queryFn: () => plansApi.getActivity(id!, params),
    enabled: enabled && typeof id === 'number' && Number.isInteger(id) && id > 0,
  })
}

export function useCreatePlan() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('plans')

  return useMutation({
    mutationFn: (data: CreatePlanInput) => plansApi.createPlan(data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: PLANS_QUERY_KEY })
      toast.add({
        title: t('toasts.created'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('form.saveError'),
        description: extractErrorMessage(error, t('form.saveError')),
        type: 'error',
      })
    },
  })
}

export function useUpdatePlan() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('plans')

  return useMutation({
    mutationFn: ({ id, data }: { id: number; data: UpdatePlanInput }) =>
      plansApi.updatePlan(id, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: PLANS_QUERY_KEY })
      toast.add({
        title: t('toasts.updated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('form.saveError'),
        description: extractErrorMessage(error, t('form.saveError')),
        type: 'error',
      })
    },
  })
}

export function useActivatePlan() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('plans')

  return useMutation({
    mutationFn: (id: number) => plansApi.activatePlan(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: PLANS_QUERY_KEY })
      toast.add({
        title: t('toasts.activated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('form.saveError'),
        description: extractErrorMessage(error, t('form.saveError')),
        type: 'error',
      })
    },
  })
}

export function useDeactivatePlan() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('plans')

  return useMutation({
    mutationFn: (id: number) => plansApi.deactivatePlan(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: PLANS_QUERY_KEY })
      toast.add({
        title: t('toasts.deactivated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({
        title: t('form.saveError'),
        description: extractErrorMessage(error, t('form.saveError')),
        type: 'error',
      })
    },
  })
}

export function useDeletePlan() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('plans')

  return useMutation({
    mutationFn: (id: number) => plansApi.deletePlan(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: PLANS_QUERY_KEY })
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
