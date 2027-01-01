import * as React from 'react'
import { useQueries, useQueryClient } from '@tanstack/react-query'
import {
  AlertTriangleIcon,
  InfoIcon,
  RotateCcwIcon,
  SaveIcon,
  SearchIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { toast } from '#/components/ui/toast'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { featuresApi } from '../api/features-api'
import { featuresKeys, useFeaturesRegistry } from '../hooks/use-features'
import type {
  FeatureLifecycleStatus,
  FeatureRegistryItem,
  PlanEntitlements,
} from '../types/feature-types'
import { EntitlementControl } from './EntitlementControl'
import { FeatureLifecycleBadge } from './FeatureStatusBadges'
import { TablePaginationBar } from './TablePaginationBar'

interface PlanEntitlementsMatrixProps {
  onDirtyChange?: (isDirty: boolean) => void
}

function setsEqual(a: string[], b: string[]): boolean {
  if (a.length !== b.length) return false
  const setA = new Set(a)
  return b.every((item) => setA.has(item))
}

function extractApiErrorMessage(error: unknown, fallback: string): string {
  const maybeAxios = error as {
    response?: { data?: { message?: string; title?: string } }
    message?: string
  }
  return (
    maybeAxios.response?.data?.message ||
    maybeAxios.response?.data?.title ||
    maybeAxios.message ||
    fallback
  )
}

export function PlanEntitlementsMatrix({
  onDirtyChange,
}: PlanEntitlementsMatrixProps) {
  const { t } = useTranslation('features')
  const queryClient = useQueryClient()
  const canManage = useHasPlatformPermission(
    'Platform.Features.ManagePlanEntitlements',
  )

  const [search, setSearch] = React.useState('')
  const [category, setCategory] = React.useState('ALL')
  const [lifecycle, setLifecycle] = React.useState<
    FeatureLifecycleStatus | 'ALL'
  >('ALL')
  const [pageNumber, setPageNumber] = React.useState(1)
  const pageSize = 10

  // Preserves unsaved selections per plan across filtering & pagination
  const [draftOverrides, setDraftOverrides] = React.useState<
    Record<number, string[]>
  >({})
  const [isSaving, setIsSaving] = React.useState(false)
  const [saveErrorBanner, setSaveErrorBanner] = React.useState<string | null>(
    null,
  )

  const {
    data: plansData,
    isLoading: isPlansLoading,
    isError: isPlansError,
  } = usePlans({ pageSize: 100 })
  const plans = plansData?.items ?? []

  const {
    data: registry = [],
    isLoading: isRegistryLoading,
    isError: isRegistryError,
  } = useFeaturesRegistry({})

  const entitlementQueries = useQueries({
    queries: plans.map((plan) => ({
      queryKey: featuresKeys.planEntitlements(plan.id),
      queryFn: () => featuresApi.getPlanEntitlements(plan.id),
      enabled: plans.length > 0,
    })),
  })

  const isEntitlementsLoading = entitlementQueries.some((q) => q.isLoading)
  const entitlementsByPlanId = React.useMemo(() => {
    const map = new Map<number, PlanEntitlements>()
    for (const q of entitlementQueries) {
      if (q.data) {
        map.set(q.data.planId, q.data)
      }
    }
    return map
  }, [entitlementQueries])

  const getOriginalKeys = React.useCallback(
    (planId: number): string[] =>
      entitlementsByPlanId.get(planId)?.entitledFeatureKeys ?? [],
    [entitlementsByPlanId],
  )

  const getCurrentKeys = React.useCallback(
    (planId: number): string[] =>
      draftOverrides[planId] ?? getOriginalKeys(planId),
    [draftOverrides, getOriginalKeys],
  )

  const modifiedPlanIds = React.useMemo(() => {
    const ids: number[] = []
    for (const plan of plans) {
      const ent = entitlementsByPlanId.get(plan.id)
      if (!ent) continue
      const draft = Object.prototype.hasOwnProperty.call(
        draftOverrides,
        plan.id,
      )
        ? draftOverrides[plan.id]
        : undefined
      if (draft !== undefined && !setsEqual(draft, ent.entitledFeatureKeys)) {
        ids.push(plan.id)
      }
    }
    return ids
  }, [plans, entitlementsByPlanId, draftOverrides])

  const isDirty = modifiedPlanIds.length > 0

  React.useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])

  React.useEffect(() => {
    if (!isDirty) return
    const handler = (e: BeforeUnloadEvent) => {
      e.preventDefault()
      e.returnValue = ''
    }
    window.addEventListener('beforeunload', handler)
    return () => window.removeEventListener('beforeunload', handler)
  }, [isDirty])

  const categories = React.useMemo(() => {
    const seen = new Map<string, string>()
    for (const f of registry) {
      if (!seen.has(f.category)) {
        seen.set(f.category, f.categoryLabel)
      }
    }
    return Array.from(seen.entries()).map(([key, label]) => ({ key, label }))
  }, [registry])

  // Apply search and filters BEFORE pagination
  const filteredFeatures = React.useMemo(() => {
    const q = search.trim().toLowerCase()
    return registry.filter((f) => {
      if (category !== 'ALL' && f.category !== category) return false
      if (lifecycle !== 'ALL' && f.lifecycleStatus !== lifecycle) return false
      if (q) {
        const hay = `${f.name} ${f.description} ${f.key}`.toLowerCase()
        if (!hay.includes(q)) return false
      }
      return true
    })
  }, [registry, search, category, lifecycle])

  const totalCount = filteredFeatures.length
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize))
  const safePageNumber = Math.min(pageNumber, totalPages)
  const paginatedFeatures = filteredFeatures.slice(
    (safePageNumber - 1) * pageSize,
    safePageNumber * pageSize,
  )

  const groupedPageFeatures = React.useMemo(() => {
    const groups: Array<{
      category: string
      categoryLabel: string
      items: FeatureRegistryItem[]
    }> = []
    const indexByCat = new Map<string, number>()

    for (const f of paginatedFeatures) {
      const existingIdx = indexByCat.get(f.category)
      if (existingIdx !== undefined) {
        groups[existingIdx].items.push(f)
      } else {
        indexByCat.set(f.category, groups.length)
        groups.push({
          category: f.category,
          categoryLabel: f.categoryLabel,
          items: [f],
        })
      }
    }
    return groups
  }, [paginatedFeatures])

  // Validate dependency prerequisites across all modified plans
  const dependencyErrors = React.useMemo(() => {
    const errors: string[] = []
    const featureByKey = new Map(registry.map((f) => [f.key, f]))

    for (const planId of modifiedPlanIds) {
      const plan = plans.find((p) => p.id === planId)
      const currentSet = new Set(getCurrentKeys(planId))
      for (const key of currentSet) {
        const feat = featureByKey.get(key)
        if (!feat) continue
        for (const depKey of feat.dependencies) {
          if (!currentSet.has(depKey)) {
            const depName = featureByKey.get(depKey)?.name ?? depKey
            errors.push(
              `${plan?.name ?? `#${planId}`}: ${feat.name} → ${depName}`,
            )
          }
        }
      }
    }
    return errors
  }, [modifiedPlanIds, plans, registry, getCurrentKeys])

  const toggleFeatureForPlan = (
    planId: number,
    featureKey: string,
    checked: boolean,
  ) => {
    setSaveErrorBanner(null)
    setDraftOverrides((prev) => {
      const base = prev[planId] ?? getOriginalKeys(planId)
      const next = checked
        ? Array.from(new Set([...base, featureKey]))
        : base.filter((k) => k !== featureKey)

      const original = getOriginalKeys(planId)
      if (setsEqual(next, original)) {
        const copy = { ...prev }
        delete copy[planId]
        return copy
      }
      return { ...prev, [planId]: next }
    })
  }

  const handleDiscard = () => {
    setDraftOverrides({})
    setSaveErrorBanner(null)
  }

  const handleSave = async () => {
    if (!isDirty || dependencyErrors.length > 0 || isSaving) return

    setIsSaving(true)
    setSaveErrorBanner(null)

    const targets = modifiedPlanIds
      .map((planId) => {
        const plan = plans.find((p) => p.id === planId)
        const ent = entitlementsByPlanId.get(planId)
        return {
          planId,
          planName: plan?.name ?? `#${planId}`,
          featureKeys: getCurrentKeys(planId),
          concurrencyStamp: ent?.concurrencyStamp,
        }
      })
      .filter((item) => item.concurrencyStamp !== undefined)

    const results = await Promise.allSettled(
      targets.map(async (target) => {
        await featuresApi.updatePlanEntitlements(target.planId, {
          featureKeys: target.featureKeys,
          expectedConcurrencyStamp: target.concurrencyStamp,
        })
        return target
      }),
    )

    const succeededIds: number[] = []
    const failures: Array<{ planId: number; planName: string; message: string }> =
      []

    results.forEach((result, idx) => {
      const target = targets[idx]
      if (result.status === 'fulfilled') {
        succeededIds.push(target.planId)
      } else {
        failures.push({
          planId: target.planId,
          planName: target.planName,
          message: extractApiErrorMessage(result.reason, t('toasts.error')),
        })
      }
    })

    if (succeededIds.length > 0) {
      setDraftOverrides((prev) => {
        const next = { ...prev }
        for (const id of succeededIds) {
          delete next[id]
        }
        return next
      })
      await Promise.all([
        ...succeededIds.map((id) =>
          queryClient.invalidateQueries({
            queryKey: featuresKeys.planEntitlements(id),
          }),
        ),
        queryClient.invalidateQueries({ queryKey: featuresKeys.all }),
        queryClient.invalidateQueries({ queryKey: ['platform', 'plans'] }),
      ])
    }

    setIsSaving(false)

    if (failures.length === 0) {
      toast.add({
        title: t('toasts.planEntitlementsUpdated'),
        type: 'success',
      })
      return
    }

    // Also refresh failed plans' stamps in background only if needed? No — keep draft intact and inform user
    const details = failures
      .map((f) => `${f.planName}: ${f.message}`)
      .join(' | ')
    const bannerMessage =
      succeededIds.length > 0
        ? t('planEntitlements.partialSaveError', {
            saved: succeededIds.length,
            failed: failures.length,
            details,
          })
        : t('planEntitlements.saveFailed', { details })

    setSaveErrorBanner(bannerMessage)
    toast.add({
      title: bannerMessage,
      type: 'error',
    })
  }

  const isLoading = isPlansLoading || isRegistryLoading || isEntitlementsLoading
  const isError = isPlansError || isRegistryError

  return (
    <div className="space-y-4">
      <div className="flex flex-col gap-3 rounded-xl border border-border bg-card p-3 shadow-2xs lg:flex-row lg:flex-nowrap lg:items-center lg:justify-between">
        <div className="relative min-w-[200px] flex-1">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setPageNumber(1)
            }}
            placeholder={t('filters.searchFeatures')}
            className="ps-9 pe-9"
          />
          {search && (
            <button
              type="button"
              onClick={() => {
                setSearch('')
                setPageNumber(1)
              }}
              aria-label={t('filters.clearSearch')}
              className="absolute top-1/2 end-2.5 -translate-y-1/2 text-muted-foreground hover:text-foreground"
            >
              <XIcon className="size-4" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2 lg:flex-nowrap lg:shrink-0">
          <Select
            value={category}
            onValueChange={(v) => {
              setCategory(v ?? 'ALL')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-auto min-w-[150px] whitespace-nowrap">
              <SelectValue>
                {category === 'ALL'
                  ? t('filters.allCategories')
                  : (categories.find((c) => c.key === category)?.label ??
                    category)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">{t('filters.allCategories')}</SelectItem>
              {categories.map((c) => (
                <SelectItem key={c.key} value={c.key}>
                  {c.label}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>

          <Select
            value={lifecycle}
            onValueChange={(v) => {
              setLifecycle(v ?? 'ALL')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-auto min-w-[150px] whitespace-nowrap">
              <SelectValue>
                {lifecycle === 'ALL'
                  ? t('filters.allLifecycles')
                  : t(`lifecycle.${lifecycle}`)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">{t('filters.allLifecycles')}</SelectItem>
              <SelectItem value="Available">{t('lifecycle.Available')}</SelectItem>
              <SelectItem value="Planned">{t('lifecycle.Planned')}</SelectItem>
              <SelectItem value="Deprecated">
                {t('lifecycle.Deprecated')}
              </SelectItem>
              <SelectItem value="Retired">{t('lifecycle.Retired')}</SelectItem>
            </SelectContent>
          </Select>
        </div>
      </div>

      <div className="flex flex-col gap-3 rounded-xl border border-border bg-card p-3.5 shadow-2xs sm:flex-row sm:items-center sm:justify-between">
        <div className="flex items-start gap-2.5 text-xs text-foreground">
          <InfoIcon className="mt-0.5 size-4 shrink-0 text-primary" />
          <div className="space-y-0.5">
            <p>{t('planEntitlements.snapshotNotice')}</p>
            <p className="text-muted-foreground">
              {t('planEntitlements.globalRestrictionNotice')}
            </p>
          </div>
        </div>

        {canManage && (
          <div className="flex flex-wrap items-center gap-2 shrink-0">
            {isDirty && (
              <Badge variant="warning">
                {t('planEntitlements.modifiedPlansCount', {
                  count: modifiedPlanIds.length,
                })}
              </Badge>
            )}
            {isDirty && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={handleDiscard}
                disabled={isSaving}
              >
                <RotateCcwIcon className="me-1.5 size-3.5" />
                {t('planEntitlements.discard')}
              </Button>
            )}
            <Button
              type="button"
              size="sm"
              onClick={() => void handleSave()}
              disabled={!isDirty || dependencyErrors.length > 0 || isSaving}
            >
              {isSaving ? (
                <Spinner className="me-1.5 size-3.5" />
              ) : (
                <SaveIcon className="me-1.5 size-3.5" />
              )}
              {t('planEntitlements.saveChanges')}
            </Button>
          </div>
        )}
      </div>

      {dependencyErrors.length > 0 && (
        <div
          role="alert"
          className="flex items-start gap-2.5 rounded-xl border border-amber-500/35 bg-amber-500/10 p-3 text-xs text-amber-800 dark:text-amber-300"
        >
          <AlertTriangleIcon className="mt-0.5 size-4 shrink-0" />
          <span>
            {t('planEntitlements.missingDepWarning', {
              deps: dependencyErrors.join(', '),
            })}
          </span>
        </div>
      )}

      {saveErrorBanner && (
        <div
          role="alert"
          className="flex items-start gap-2.5 rounded-xl border border-destructive/35 bg-destructive/10 p-3 text-xs text-destructive"
        >
          <AlertTriangleIcon className="mt-0.5 size-4 shrink-0" />
          <span>{saveErrorBanner}</span>
        </div>
      )}

      <div className="overflow-hidden rounded-xl border border-border bg-card shadow-2xs">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead className="sticky start-0 z-20 min-w-[260px] max-w-[320px] bg-card shadow-[inset_-1px_0_0_var(--border)] rtl:shadow-[inset_1px_0_0_var(--border)]">
                {t('table.feature')}
              </TableHead>
              {plans.map((plan) => {
                const isModified = modifiedPlanIds.includes(plan.id)
                return (
                  <TableHead
                    key={plan.id}
                    className="min-w-[130px] text-center align-middle"
                  >
                    <div className="flex flex-col items-center gap-1">
                      <span className="font-semibold text-foreground">
                        {plan.name}
                      </span>
                      <div className="flex items-center gap-1">
                        {!plan.isActive && (
                          <Badge variant="outline" className="text-[10px]">
                            {t('planEntitlements.inactivePlan')}
                          </Badge>
                        )}
                        {isModified && (
                          <span
                            className="inline-block size-2 rounded-full bg-amber-500"
                            aria-label={t('planEntitlements.modifiedPlansCount', {
                              count: 1,
                            })}
                          />
                        )}
                      </div>
                    </div>
                  </TableHead>
                )
              })}
            </TableRow>
          </TableHeader>
          <TableBody>
            {isLoading ? (
              <TableRow>
                <TableCell
                  colSpan={1 + Math.max(plans.length, 1)}
                  className="py-10 text-center text-muted-foreground"
                >
                  <Spinner className="mx-auto size-5" />
                </TableCell>
              </TableRow>
            ) : isError ? (
              <TableRow>
                <TableCell
                  colSpan={1 + Math.max(plans.length, 1)}
                  className="py-10 text-center text-destructive"
                >
                  {t('toasts.error')}
                </TableCell>
              </TableRow>
            ) : plans.length === 0 ? (
              <TableRow>
                <TableCell
                  colSpan={2}
                  className="py-10 text-center text-muted-foreground"
                >
                  {t('planEntitlements.noPlans')}
                </TableCell>
              </TableRow>
            ) : filteredFeatures.length === 0 ? (
              <TableRow>
                <TableCell
                  colSpan={1 + plans.length}
                  className="py-10 text-center text-muted-foreground"
                >
                  {t('empty.features')}
                </TableCell>
              </TableRow>
            ) : (
              groupedPageFeatures.map((group) => (
                <React.Fragment key={group.category}>
                  <TableRow className="bg-muted/35 hover:bg-muted/35">
                    <TableCell
                      colSpan={1 + plans.length}
                      className="py-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground"
                    >
                      {group.categoryLabel}
                    </TableCell>
                  </TableRow>
                  {group.items.map((feature) => {
                    const featureNameByKey = new Map(
                      registry.map((r) => [r.key, r.name]),
                    )
                    return (
                      <TableRow key={feature.key}>
                        <TableCell className="sticky start-0 z-10 min-w-[260px] max-w-[320px] whitespace-normal bg-card align-top shadow-[inset_-1px_0_0_var(--border)] rtl:shadow-[inset_1px_0_0_var(--border)]">
                          <div className="space-y-1">
                            <div className="flex flex-wrap items-center gap-1.5">
                              <span className="font-medium text-foreground">
                                {feature.name}
                              </span>
                              <FeatureLifecycleBadge
                                status={feature.lifecycleStatus}
                              />
                            </div>
                            <p className="text-xs text-muted-foreground">
                              {feature.description}
                            </p>
                            {feature.dependencies.length > 0 && (
                              <p className="text-[11px] text-muted-foreground">
                                {t('planEntitlements.dependencies')}:{' '}
                                {feature.dependencies
                                  .map((dep) => featureNameByKey.get(dep) ?? dep)
                                  .join(', ')}
                              </p>
                            )}
                            {feature.lifecycleStatus === 'Planned' && (
                              <p className="text-[11px] text-sky-700 dark:text-sky-300">
                                {t('planEntitlements.plannedBadge')}
                              </p>
                            )}
                            {feature.lifecycleStatus === 'Deprecated' && (
                              <p className="text-[11px] text-amber-700 dark:text-amber-300">
                                {t('planEntitlements.deprecatedCannotAdd')}
                              </p>
                            )}
                            {feature.lifecycleStatus === 'Retired' && (
                              <p className="text-[11px] text-muted-foreground">
                                {t('planEntitlements.retiredBadge')}
                              </p>
                            )}
                          </div>
                        </TableCell>

                        {plans.map((plan) => {
                          const originalSet = new Set(getOriginalKeys(plan.id))
                          const currentSet = new Set(getCurrentKeys(plan.id))
                          const isChecked = currentSet.has(feature.key)
                          const originallyIncluded = originalSet.has(
                            feature.key,
                          )

                          return (
                            <TableCell
                              key={`${feature.key}-${plan.id}`}
                              className="text-center align-middle"
                            >
                              <div className="flex justify-center">
                                <EntitlementControl
                                  featureName={feature.name}
                                  planName={plan.name}
                                  lifecycleStatus={feature.lifecycleStatus}
                                  supportsPlanEntitlement={
                                    feature.supportsPlanEntitlement
                                  }
                                  checked={isChecked}
                                  originallyIncluded={originallyIncluded}
                                  canManage={canManage}
                                  isSaving={isSaving}
                                  onCheckedChange={(checked) =>
                                    toggleFeatureForPlan(
                                      plan.id,
                                      feature.key,
                                      checked,
                                    )
                                  }
                                />
                              </div>
                            </TableCell>
                          )
                        })}
                      </TableRow>
                    )
                  })}
                </React.Fragment>
              ))
            )}
          </TableBody>
        </Table>
        <TablePaginationBar
          pageNumber={safePageNumber}
          pageSize={pageSize}
          totalCount={totalCount}
          totalPages={totalPages}
          onPageChange={setPageNumber}
        />
      </div>
    </div>
  )
}
