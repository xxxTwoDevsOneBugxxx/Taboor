import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { featuresApi } from '../api/features-api'
import type {
  FeatureOverridesQueryParams,
  FeaturesRegistryQueryParams,
  RevokeFeatureOverridePayload,
  UpdateGlobalFeatureFlagPayload,
  UpdatePlanEntitlementsPayload,
  UpsertFeatureOverridePayload,
} from '../types/feature-types'

export const featuresKeys = {
  all: ['platform', 'features'] as const,
  registry: (params: FeaturesRegistryQueryParams) =>
    [...featuresKeys.all, 'registry', params] as const,
  summary: () => [...featuresKeys.all, 'summary'] as const,
  impact: (featureKey: string) =>
    [...featuresKeys.all, 'impact', featureKey] as const,
  planEntitlements: (planId: number) =>
    [...featuresKeys.all, 'plan', planId] as const,
  overrides: (params: FeatureOverridesQueryParams) =>
    [...featuresKeys.all, 'overrides', params] as const,
  tenantEffective: (tenantId: string, branchId?: string | null) =>
    [...featuresKeys.all, 'tenant-effective', tenantId, branchId ?? null] as const,
  tenantBranches: (tenantId: string) =>
    [...featuresKeys.all, 'tenant-branches', tenantId] as const,
  activity: (featureKey?: string, tenantId?: string, pageNumber = 1) =>
    [...featuresKeys.all, 'activity', featureKey ?? null, tenantId ?? null, pageNumber] as const,
}

export function useFeaturesRegistry(
  params: FeaturesRegistryQueryParams = {},
  enabled = true,
) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [...featuresKeys.registry(params), i18n.language],
    queryFn: () => featuresApi.getRegistry(params),
    enabled,
  })
}

export function useFeaturesSummary(enabled = true) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [...featuresKeys.summary(), i18n.language],
    queryFn: () => featuresApi.getSummary(),
    enabled,
  })
}

export function useGlobalFeatureImpact(
  featureKey: string | null,
  enabled = true,
) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [...featuresKeys.impact(featureKey ?? ''), i18n.language],
    queryFn: () => featuresApi.getGlobalImpact(featureKey!),
    enabled: Boolean(featureKey) && enabled,
  })
}

export function usePlanEntitlements(planId: number | null, enabled = true) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [...featuresKeys.planEntitlements(planId ?? 0), i18n.language],
    queryFn: () => featuresApi.getPlanEntitlements(planId!),
    enabled: Boolean(planId) && enabled,
  })
}

export function useFeatureOverrides(
  params: FeatureOverridesQueryParams = {},
  enabled = true,
) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [...featuresKeys.overrides(params), i18n.language],
    queryFn: () => featuresApi.getOverrides(params),
    enabled,
  })
}

export function useTenantEffectiveFeatures(
  tenantId: string | null,
  branchId?: string | null,
  enabled = true,
) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [
      ...featuresKeys.tenantEffective(tenantId ?? '', branchId),
      i18n.language,
    ],
    queryFn: () => featuresApi.getTenantEffectiveFeatures(tenantId!, branchId),
    enabled: Boolean(tenantId) && enabled,
  })
}

export function useFeatureBranchesLookup(
  tenantId: string | null,
  enabled = true,
) {
  return useQuery({
    queryKey: featuresKeys.tenantBranches(tenantId ?? ''),
    queryFn: () => featuresApi.getTenantBranchesLookup(tenantId!),
    enabled: Boolean(tenantId) && enabled,
  })
}

export function useFeatureActivity(
  featureKey?: string,
  tenantId?: string,
  pageNumber = 1,
  enabled = true,
) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: [
      ...featuresKeys.activity(featureKey, tenantId, pageNumber),
      i18n.language,
    ],
    queryFn: () =>
      featuresApi.getActivity({ featureKey, tenantId, pageNumber, pageSize: 15 }),
    enabled,
  })
}

function useInvalidateFeatureDependents() {
  const queryClient = useQueryClient()
  return () => {
    void queryClient.invalidateQueries({ queryKey: featuresKeys.all })
    void queryClient.invalidateQueries({ queryKey: ['plans'] })
    void queryClient.invalidateQueries({ queryKey: ['tenants'] })
    void queryClient.invalidateQueries({ queryKey: ['platform', 'subscriptions'] })
    void queryClient.invalidateQueries({ queryKey: ['history'] })
  }
}

export function useUpdateGlobalFeatureFlag() {
  const invalidate = useInvalidateFeatureDependents()
  return useMutation({
    mutationFn: ({
      featureKey,
      payload,
    }: {
      featureKey: string
      payload: UpdateGlobalFeatureFlagPayload
    }) => featuresApi.updateGlobalFlag(featureKey, payload),
    onSuccess: invalidate,
  })
}

export function useUpdatePlanEntitlements() {
  const invalidate = useInvalidateFeatureDependents()
  return useMutation({
    mutationFn: ({
      planId,
      payload,
    }: {
      planId: number
      payload: UpdatePlanEntitlementsPayload
    }) => featuresApi.updatePlanEntitlements(planId, payload),
    onSuccess: invalidate,
  })
}

export function useUpsertFeatureOverride() {
  const invalidate = useInvalidateFeatureDependents()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id?: string | null
      payload: UpsertFeatureOverridePayload
    }) =>
      id
        ? featuresApi.updateOverride(id, payload)
        : featuresApi.createOverride(payload),
    onSuccess: invalidate,
  })
}

export function useRevokeFeatureOverride() {
  const invalidate = useInvalidateFeatureDependents()
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string
      payload: RevokeFeatureOverridePayload
    }) => featuresApi.revokeOverride(id, payload),
    onSuccess: invalidate,
  })
}
