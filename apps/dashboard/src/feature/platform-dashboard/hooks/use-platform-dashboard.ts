import { useQuery } from '@tanstack/react-query'
import { useAuthStore } from '#/feature/auth/auth-store'
import { billingApi } from '#/feature/billing/api/billing-api'
import { billingKeys } from '#/feature/billing/hooks/use-billing'
import { useMyPlatformPermissions } from '#/feature/roles/hooks/use-roles'
import { platformDashboardApi } from '../api/platform-dashboard-api'
import type {
  DashboardEnvironment,
  DashboardPeriod,
} from '../platform-dashboard-types'

export const PLATFORM_DASHBOARD_QUERY_KEY = ['platform-dashboard'] as const

/**
 * Produces a deterministic, order-independent cache-scope key from the user's
 * effective platform permissions so permission changes immediately isolate
 * React Query cache entries within the same browser session.
 */
export function computePermissionScopeKey(
  permissions?: readonly string[] | null,
): string {
  if (!permissions || permissions.length === 0) return 'none'
  const sorted = [...new Set(permissions)].sort()
  let hash = 2166136261
  const joined = sorted.join('|')
  for (let i = 0; i < joined.length; i++) {
    hash ^= joined.charCodeAt(i)
    hash = Math.imul(hash, 16777619)
  }
  return `p${sorted.length}-${(hash >>> 0).toString(36)}`
}

export function buildDashboardQueryKey(
  section: 'summary' | 'actions' | 'trends' | 'activity' | 'health',
  userId: string,
  permScope: string,
  extras: readonly (string | number)[] = [],
) {
  return [
    ...PLATFORM_DASHBOARD_QUERY_KEY,
    section,
    userId,
    permScope,
    ...extras,
  ] as const
}

function useDashboardIdentity() {
  const userId = useAuthStore((s) => s.user?.id ?? 'anon')
  const { data: permissions } = useMyPlatformPermissions()
  const permScope = computePermissionScopeKey(permissions)
  return { userId, permScope }
}

interface SharedDashboardQueryOptions {
  environment: DashboardEnvironment
  currency: string
  interactionId?: string
  previousEnvironment?: DashboardEnvironment | 'None'
  enabled?: boolean
}

interface UsePlatformDashboardSummaryOptions
  extends SharedDashboardQueryOptions {
  period: DashboardPeriod
}

export function usePlatformDashboardSummary({
  period,
  environment,
  currency,
  interactionId,
  previousEnvironment,
  enabled = true,
}: UsePlatformDashboardSummaryOptions) {
  const { userId, permScope } = useDashboardIdentity()
  const interactionScope =
    environment === 'Test' ? (interactionId ?? 'none') : 'live'

  return useQuery({
    queryKey: buildDashboardQueryKey('summary', userId, permScope, [
      period,
      environment,
      currency,
      interactionScope,
    ]),
    queryFn: ({ signal }) =>
      platformDashboardApi.getSummary(
        {
          period,
          environment,
          currency,
          interactionId: environment === 'Test' ? interactionId : undefined,
          previousEnvironment:
            environment === 'Test' ? previousEnvironment : undefined,
        },
        signal,
      ),
    enabled,
    staleTime: 2 * 60_000,
    refetchOnWindowFocus: false,
  })
}

export function usePlatformDashboardActions({
  environment,
  currency,
  limit = 10,
  interactionId,
  previousEnvironment,
  enabled = true,
}: SharedDashboardQueryOptions & { limit?: number }) {
  const { userId, permScope } = useDashboardIdentity()
  const interactionScope =
    environment === 'Test' ? (interactionId ?? 'none') : 'live'

  return useQuery({
    queryKey: buildDashboardQueryKey('actions', userId, permScope, [
      environment,
      currency,
      limit,
      interactionScope,
    ]),
    queryFn: ({ signal }) =>
      platformDashboardApi.getActions(
        {
          environment,
          currency,
          limit,
          interactionId: environment === 'Test' ? interactionId : undefined,
          previousEnvironment:
            environment === 'Test' ? previousEnvironment : undefined,
        },
        signal,
      ),
    enabled,
    staleTime: 60_000,
    refetchOnWindowFocus: true,
  })
}

export function usePlatformDashboardTrends({
  period,
  environment,
  currency,
  interactionId,
  previousEnvironment,
  enabled = true,
}: UsePlatformDashboardSummaryOptions) {
  const { userId, permScope } = useDashboardIdentity()
  const interactionScope =
    environment === 'Test' ? (interactionId ?? 'none') : 'live'

  return useQuery({
    queryKey: buildDashboardQueryKey('trends', userId, permScope, [
      period,
      environment,
      currency,
      interactionScope,
    ]),
    queryFn: ({ signal }) =>
      platformDashboardApi.getTrends(
        {
          period,
          environment,
          currency,
          interactionId: environment === 'Test' ? interactionId : undefined,
          previousEnvironment:
            environment === 'Test' ? previousEnvironment : undefined,
        },
        signal,
      ),
    enabled,
    staleTime: 5 * 60_000,
    refetchOnWindowFocus: false,
  })
}

export function usePlatformDashboardActivity({
  environment,
  limit = 5,
  enabled = true,
}: {
  environment: DashboardEnvironment
  limit?: number
  enabled?: boolean
}) {
  const { userId, permScope } = useDashboardIdentity()

  return useQuery({
    queryKey: buildDashboardQueryKey('activity', userId, permScope, [
      environment,
      limit,
    ]),
    queryFn: ({ signal }) =>
      platformDashboardApi.getActivity({ environment, limit }, signal),
    enabled,
    staleTime: 2 * 60_000,
    refetchOnWindowFocus: true,
  })
}

export function usePlatformDashboardHealth({
  enabled = true,
}: {
  enabled?: boolean
} = {}) {
  const { userId, permScope } = useDashboardIdentity()

  return useQuery({
    queryKey: buildDashboardQueryKey('health', userId, permScope),
    queryFn: ({ signal }) => platformDashboardApi.getHealth(signal),
    enabled,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
  })
}

export function useDashboardBillingSettings(enabled: boolean) {
  return useQuery({
    queryKey: billingKeys.settings(),
    queryFn: ({ signal }) => billingApi.getSettings(signal),
    enabled,
    staleTime: 5 * 60_000,
    refetchOnWindowFocus: false,
  })
}
