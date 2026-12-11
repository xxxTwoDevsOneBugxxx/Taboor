import * as React from 'react'
import { AlertTriangleIcon, InfoIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Label } from '#/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  usePlanEntitlements,
  useUpdatePlanEntitlements,
} from '../hooks/use-features'
import { EntitlementControl } from './EntitlementControl'
import { FeatureLifecycleBadge } from './FeatureStatusBadges'

import { PlanEntitlementsMatrix } from './PlanEntitlementsMatrix'

interface PlanEntitlementsTabProps {
  fixedPlanId?: number | null
  onDirtyChange?: (isDirty: boolean) => void
}

export function PlanEntitlementsTab({
  fixedPlanId = null,
  onDirtyChange,
}: PlanEntitlementsTabProps) {
  if (!fixedPlanId) {
    return <PlanEntitlementsMatrix onDirtyChange={onDirtyChange} />
  }

  return <SinglePlanEntitlementsEditor fixedPlanId={fixedPlanId} />
}

function SinglePlanEntitlementsEditor({
  fixedPlanId,
}: {
  fixedPlanId: number
}) {
  const { t } = useTranslation('features')
  const canManage = useHasPlatformPermission(
    'Platform.Features.ManagePlanEntitlements',
  )

  const { data: plansData, isLoading: isPlansLoading } = usePlans(
    { pageSize: 50 },
  )
  const plans = plansData?.items ?? []

  const [selectedPlanId, setSelectedPlanId] = React.useState<number | null>(
    fixedPlanId,
  )

  React.useEffect(() => {
    if (fixedPlanId) {
      setSelectedPlanId(fixedPlanId)
    } else if (!selectedPlanId && plans.length > 0) {
      setSelectedPlanId(plans[0].id)
    }
  }, [fixedPlanId, plans, selectedPlanId])

  const { data: entitlements, isLoading: isEntLoading } = usePlanEntitlements(
    selectedPlanId,
    Boolean(selectedPlanId),
  )
  const updateMutation = useUpdatePlanEntitlements()

  const [draftKeys, setDraftKeys] = React.useState<string[]>([])

  React.useEffect(() => {
    if (entitlements) {
      setDraftKeys(entitlements.entitledFeatureKeys)
    }
  }, [entitlements])

  const originalSet = React.useMemo(
    () => new Set(entitlements?.entitledFeatureKeys ?? []),
    [entitlements],
  )
  const draftSet = React.useMemo(() => new Set(draftKeys), [draftKeys])

  const addedKeys = draftKeys.filter((k) => !originalSet.has(k))
  const removedKeys = (entitlements?.entitledFeatureKeys ?? []).filter(
    (k) => !draftSet.has(k),
  )
  const hasChanges = addedKeys.length > 0 || removedKeys.length > 0

  const missingDependencies = React.useMemo(() => {
    if (!entitlements) return []
    const nameByKey = new Map(
      entitlements.features.map((f) => [f.featureKey, f.featureName]),
    )
    const missing: string[] = []
    for (const item of entitlements.features) {
      if (!draftSet.has(item.featureKey)) continue
      for (const dep of item.dependencies) {
        if (!draftSet.has(dep)) {
          missing.push(`${item.featureName} → ${nameByKey.get(dep) ?? dep}`)
        }
      }
    }
    return missing
  }, [entitlements, draftSet])

  const toggleFeature = (featureKey: string, checked: boolean) => {
    setDraftKeys((prev) =>
      checked
        ? Array.from(new Set([...prev, featureKey]))
        : prev.filter((k) => k !== featureKey),
    )
  }

  const handleSave = async () => {
    if (!entitlements || !hasChanges || missingDependencies.length > 0) return
    try {
      await updateMutation.mutateAsync({
        planId: entitlements.planId,
        payload: {
          featureKeys: draftKeys,
          expectedConcurrencyStamp: entitlements.concurrencyStamp,
        },
      })
      toast.add({
        title: t('toasts.planEntitlementsUpdated'),
        type: 'success',
      })
    } catch {
      toast.add({ title: t('toasts.error'), type: 'error' })
    }
  }

  return (
    <div className="space-y-4">
      {!fixedPlanId && (
        <div className="flex flex-col gap-3 rounded-2xl border border-border/70 bg-card/80 p-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="w-full sm:max-w-xs space-y-1.5">
            <Label>{t('planEntitlements.selectPlan')}</Label>
            <Select
              value={selectedPlanId ? String(selectedPlanId) : ''}
              onValueChange={(v) => setSelectedPlanId(v ? Number(v) : null)}
              disabled={isPlansLoading}
            >
              <SelectTrigger>
                <SelectValue>
                  {plans.find((p) => p.id === selectedPlanId)?.name ?? ''}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                {plans.map((p) => (
                  <SelectItem key={p.id} value={String(p.id)}>
                    {p.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {canManage && entitlements && (
            <div className="flex flex-wrap items-center gap-2">
              {addedKeys.length > 0 && (
                <Badge variant="success">
                  {t('planEntitlements.addedCount', { count: addedKeys.length })}
                </Badge>
              )}
              {removedKeys.length > 0 && (
                <Badge variant="warning">
                  {t('planEntitlements.removedCount', {
                    count: removedKeys.length,
                  })}
                </Badge>
              )}
              <Button
                onClick={() => void handleSave()}
                disabled={
                  !hasChanges ||
                  missingDependencies.length > 0 ||
                  updateMutation.isPending
                }
              >
                {updateMutation.isPending && (
                  <Spinner className="me-2 size-4" />
                )}
                {t('planEntitlements.save')}
              </Button>
            </div>
          )}
        </div>
      )}

      <div className="flex items-start gap-2.5 rounded-xl border border-primary/25 bg-primary/5 p-3 text-xs text-foreground">
        <InfoIcon className="mt-0.5 size-4 shrink-0 text-primary" />
        <span>{t('planEntitlements.snapshotNotice')}</span>
      </div>

      {missingDependencies.length > 0 && (
        <div className="flex items-start gap-2.5 rounded-xl border border-amber-500/35 bg-amber-500/10 p-3 text-xs text-amber-800 dark:text-amber-300">
          <AlertTriangleIcon className="mt-0.5 size-4 shrink-0" />
          <span>
            {t('planEntitlements.missingDepWarning', {
              deps: missingDependencies.join(', '),
            })}
          </span>
        </div>
      )}

      {isEntLoading ? (
        <div className="flex justify-center py-10">
          <Spinner className="size-6" />
        </div>
      ) : (
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {(entitlements?.features ?? []).map((item) => {
            const isChecked = draftSet.has(item.featureKey)
            const originallyIncluded = originalSet.has(item.featureKey)
            const isLocked =
              item.lifecycleStatus === 'Planned' ||
              item.lifecycleStatus === 'Retired'

            return (
              <div
                key={item.featureKey}
                className="flex items-start justify-between gap-3 rounded-xl border border-border/70 bg-card/85 p-3.5"
              >
                <div className="flex items-start gap-3">
                  <EntitlementControl
                    id={`plan-feat-${item.featureKey}`}
                    featureName={item.featureName}
                    lifecycleStatus={item.lifecycleStatus}
                    checked={isChecked}
                    originallyIncluded={originallyIncluded}
                    canManage={canManage}
                    isSaving={updateMutation.isPending}
                    onCheckedChange={(checked) =>
                      toggleFeature(item.featureKey, checked)
                    }
                    className="mt-0.5"
                  />
                  <div>
                    <label
                      htmlFor={
                        isLocked ? undefined : `plan-feat-${item.featureKey}`
                      }
                      className={
                        isLocked
                          ? 'text-sm font-medium text-foreground'
                          : 'cursor-pointer text-sm font-medium text-foreground'
                      }
                    >
                      {item.featureName}
                    </label>
                    <div className="mt-0.5 text-xs text-muted-foreground">
                      {item.categoryLabel}
                    </div>
                    {item.dependencies.length > 0 && (
                      <div className="mt-1 text-[11px] text-muted-foreground">
                        {t('planEntitlements.dependencies')}:{' '}
                        {item.dependencies
                          .map(
                            (dep) =>
                              entitlements?.features.find(
                                (f) => f.featureKey === dep,
                              )?.featureName ?? dep,
                          )
                          .join(', ')}
                      </div>
                    )}
                    {item.lifecycleStatus === 'Planned' && (
                      <div className="mt-1 text-[11px] text-sky-700 dark:text-sky-300">
                        {t('planEntitlements.plannedBadge')}
                      </div>
                    )}
                  </div>
                </div>
                <FeatureLifecycleBadge status={item.lifecycleStatus} />
              </div>
            )
          })}
        </div>
      )}

      {fixedPlanId && canManage && entitlements && (
        <div className="flex justify-end pt-2">
          <Button
            onClick={() => void handleSave()}
            disabled={
              !hasChanges ||
              missingDependencies.length > 0 ||
              updateMutation.isPending
            }
          >
            {updateMutation.isPending && <Spinner className="me-2 size-4" />}
            {t('planEntitlements.save')}
          </Button>
        </div>
      )}
    </div>
  )
}
