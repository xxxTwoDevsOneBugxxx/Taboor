import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { subscriptionsApi } from '../api/subscriptions-api'
import type {
  ChangeSubscriptionPlanPayload,
  ConvertTrialPayload,
  CreateSubscriptionPayload,
  ExtendTrialPayload,
  RenewSubscriptionPayload,
  ScheduleCancellationPayload,
  SubscriptionsQueryParams,
  UndoCancellationPayload,
} from '../types/subscription-types'
import type { BillingCycle } from '#/feature/tenants/types/tenant-types'

export const subscriptionKeys = {
  all: ['subscriptions'] as const,
  list: (params: SubscriptionsQueryParams) => ['subscriptions', 'list', params] as const,
  summary: () => ['subscriptions', 'summary'] as const,
  filterMetadata: () => ['subscriptions', 'filter-metadata'] as const,
  detail: (id: string) => ['subscriptions', 'detail', id] as const,
  history: (id: string) => ['subscriptions', 'history', id] as const,
  usage: (id: string) => ['subscriptions', 'usage', id] as const,
  activity: (id: string, pageNumber: number, pageSize: number) =>
    ['subscriptions', 'activity', id, pageNumber, pageSize] as const,
  eligibility: (
    id: string,
    targetPlanId: number,
    targetPlanPriceId?: string,
    targetBillingCycle?: BillingCycle,
  ) =>
    [
      'subscriptions',
      'eligibility',
      id,
      targetPlanId,
      targetPlanPriceId ?? null,
      targetBillingCycle ?? null,
    ] as const,
}

function useInvalidateSubscriptionCaches() {
  const qc = useQueryClient()
  return () => {
    qc.invalidateQueries({ queryKey: subscriptionKeys.all })
    qc.invalidateQueries({ queryKey: ['tenants'] })
    qc.invalidateQueries({ queryKey: ['plans'] })
    qc.invalidateQueries({ queryKey: ['history'] })
  }
}

export function useSubscriptions(params: SubscriptionsQueryParams, enabled = true) {
  return useQuery({
    queryKey: subscriptionKeys.list(params),
    queryFn: () => subscriptionsApi.getAll(params),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useSubscriptionsSummary(enabled = true) {
  return useQuery({
    queryKey: subscriptionKeys.summary(),
    queryFn: () => subscriptionsApi.getSummary(),
    enabled,
  })
}

export function useSubscriptionFilterMetadata(enabled = true) {
  return useQuery({
    queryKey: subscriptionKeys.filterMetadata(),
    queryFn: () => subscriptionsApi.getFilterMetadata(),
    enabled,
  })
}

export function useSubscriptionDetail(id: string | null, enabled = true) {
  return useQuery({
    queryKey: subscriptionKeys.detail(id ?? ''),
    queryFn: () => subscriptionsApi.getById(id!),
    enabled: enabled && Boolean(id),
  })
}

export function useSubscriptionActivity(
  id: string | null,
  pageNumber = 1,
  pageSize = 15,
  enabled = true,
) {
  return useQuery({
    queryKey: subscriptionKeys.activity(id ?? '', pageNumber, pageSize),
    queryFn: () => subscriptionsApi.getActivity(id!, pageNumber, pageSize),
    enabled: enabled && Boolean(id),
  })
}

export function usePlanChangeEligibility(
  id: string | null,
  targetPlanId: number | null,
  targetPlanPriceId?: string,
  targetBillingCycle?: BillingCycle,
  enabled = true,
) {
  return useQuery({
    queryKey: subscriptionKeys.eligibility(
      id ?? '',
      targetPlanId ?? 0,
      targetPlanPriceId,
      targetBillingCycle,
    ),
    queryFn: () =>
      subscriptionsApi.getPlanChangeEligibility(
        id!,
        targetPlanId!,
        targetPlanPriceId,
        targetBillingCycle,
      ),
    enabled: enabled && Boolean(id) && Boolean(targetPlanId && targetPlanId > 0),
  })
}

export function useCreateSubscription() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: (payload: CreateSubscriptionPayload) =>
      subscriptionsApi.create(payload),
    onSuccess: invalidateAll,
  })
}

export function useRenewSubscription() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: RenewSubscriptionPayload
    }) => subscriptionsApi.renew(id, payload),
    onSuccess: invalidateAll,
  })
}

export function useChangeSubscriptionPlan() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: ChangeSubscriptionPlanPayload
    }) => subscriptionsApi.changePlan(id, payload),
    onSuccess: invalidateAll,
  })
}

export function useExtendTrial() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: ExtendTrialPayload
    }) => subscriptionsApi.extendTrial(id, payload),
    onSuccess: invalidateAll,
  })
}

export function useConvertTrial() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: ConvertTrialPayload
    }) => subscriptionsApi.convertTrial(id, payload),
    onSuccess: invalidateAll,
  })
}

export function useScheduleCancellation() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: ScheduleCancellationPayload
    }) => subscriptionsApi.scheduleCancellation(id, payload),
    onSuccess: invalidateAll,
  })
}

export function useUndoCancellation() {
  const invalidateAll = useInvalidateSubscriptionCaches()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload?: UndoCancellationPayload
    }) => subscriptionsApi.undoCancellation(id, payload),
    onSuccess: invalidateAll,
  })
}
