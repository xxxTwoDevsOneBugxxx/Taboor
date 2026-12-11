import * as React from 'react'
import { AlertTriangleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  useFeaturesRegistry,
  useGlobalFeatureImpact,
  useUpdateGlobalFeatureFlag,
} from '../hooks/use-features'
import type {
  FeatureRegistryItem,
  FeatureRestrictionMode,
} from '../types/feature-types'
import {
  getMinFutureCustomDateTime,
  isCustomDateAfterToday,
} from '../utils/feature-date'

type GlobalActionMode = 'restore' | 'restrict' | 'fullDisable'
type DurationPreset = '7' | '14' | '30' | 'custom' | 'none'

interface GlobalFeatureFlagDialogProps {
  feature: FeatureRegistryItem | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function GlobalFeatureFlagDialog({
  feature,
  open,
  onOpenChange,
}: GlobalFeatureFlagDialogProps) {
  const { t } = useTranslation('features')
  const canViewImpact = useHasPlatformPermission(
    'Platform.Features.ViewAffectedTenants',
  )
  const updateMutation = useUpdateGlobalFeatureFlag()

  const [lastFeature, setLastFeature] =
    React.useState<FeatureRegistryItem | null>(feature)
  if (open && feature && feature.key !== lastFeature?.key) {
    setLastFeature(feature)
  }
  const activeFeature = open ? feature : lastFeature

  const [actionMode, setActionMode] =
    React.useState<GlobalActionMode>('restrict')
  const [durationPreset, setDurationPreset] =
    React.useState<DurationPreset>('7')
  const [customExpiresAt, setCustomExpiresAt] = React.useState('')
  const [reason, setReason] = React.useState('')

  React.useEffect(() => {
    if (open && feature) {
      if (feature.globalRestrictionMode === 'FullDisable') {
        setActionMode('restore')
      } else if (feature.globalRestrictionMode === 'Restricted') {
        setActionMode('restore')
      } else {
        setActionMode(
          feature.supportsRestrictedMode ? 'restrict' : 'fullDisable',
        )
      }
      setDurationPreset('7')
      setCustomExpiresAt('')
      setReason('')
    }
  }, [open, feature?.key])

  const { data: impact, isLoading: isImpactLoading } = useGlobalFeatureImpact(
    activeFeature?.key ?? null,
    open && canViewImpact,
  )
  const { data: allFeatures = [] } = useFeaturesRegistry({}, open && canViewImpact)
  const featureNameMap = React.useMemo(
    () => new Map(allFeatures.map((f) => [f.key, f.name])),
    [allFeatures],
  )

  const requiresReason = actionMode !== 'restore'
  const minCustomDateTime = getMinFutureCustomDateTime()
  const isCustomValid =
    durationPreset !== 'custom' || isCustomDateAfterToday(customExpiresAt)
  const canSubmit =
    Boolean(activeFeature) &&
    (!requiresReason || reason.trim().length > 0) &&
    isCustomValid &&
    !updateMutation.isPending

  const computeExpiresAt = (): string | null => {
    if (actionMode === 'restore' || durationPreset === 'none') return null
    if (durationPreset === 'custom') {
      return customExpiresAt ? new Date(customExpiresAt).toISOString() : null
    }
    const days = Number(durationPreset)
    return new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString()
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!activeFeature || !canSubmit) return

    const isEnabled = actionMode === 'restore'
    const restrictionMode: FeatureRestrictionMode =
      actionMode === 'restore'
        ? 'None'
        : actionMode === 'restrict'
          ? 'Restricted'
          : 'FullDisable'

    try {
      await updateMutation.mutateAsync({
        featureKey: activeFeature.key,
        payload: {
          isEnabled,
          restrictionMode,
          reason: reason.trim() || undefined,
          expiresAt: computeExpiresAt(),
          expectedConcurrencyStamp: activeFeature.globalConcurrencyStamp,
        },
      })
      toast.add({ title: t('toasts.globalUpdated'), type: 'success' })
      onOpenChange(false)
    } catch {
      toast.add({ title: t('toasts.error'), type: 'error' })
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next && updateMutation.isPending) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(nextOpen) => {
        if (!nextOpen) setLastFeature(null)
      }}
    >
      <DialogContent className="w-[min(95vw,560px)] max-w-[min(95vw,560px)] sm:max-w-[min(95vw,560px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('globalDialog.title')}</DialogTitle>
          <DialogDescription>
            {activeFeature ? `${activeFeature.name} — ` : ''}
            {t('globalDialog.subtitle')}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('globalDialog.actionLabel')}</Label>
            <Select
              value={actionMode}
              onValueChange={(v) => setActionMode(v as GlobalActionMode)}
            >
              <SelectTrigger>
                <SelectValue>
                  {t(`globalDialog.${actionMode}`)}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="restore">
                  {t('globalDialog.restore')}
                </SelectItem>
                {activeFeature?.supportsRestrictedMode && (
                  <SelectItem value="restrict">
                    {t('globalDialog.restrict')}
                  </SelectItem>
                )}
                <SelectItem value="fullDisable">
                  {t('globalDialog.fullDisable')}
                </SelectItem>
              </SelectContent>
            </Select>
          </div>

          {actionMode !== 'restore' && (
            <div className="space-y-2">
              <Label>{t('globalDialog.duration')}</Label>
              <div className="flex flex-wrap gap-2">
                {(['7', '14', '30', 'custom', 'none'] as DurationPreset[]).map(
                  (preset) => (
                    <Button
                      key={preset}
                      type="button"
                      size="sm"
                      variant={
                        durationPreset === preset ? 'default' : 'outline'
                      }
                      onClick={() => setDurationPreset(preset)}
                    >
                      {preset === '7'
                        ? t('globalDialog.duration7')
                        : preset === '14'
                          ? t('globalDialog.duration14')
                          : preset === '30'
                            ? t('globalDialog.duration30')
                            : preset === 'custom'
                              ? t('globalDialog.durationCustom')
                              : t('globalDialog.durationNone')}
                    </Button>
                  ),
                )}
              </div>
              {durationPreset === 'custom' && (
                <div className="pt-1">
                  <Label htmlFor="global-expires-at">
                    {t('globalDialog.expiresAt')}
                  </Label>
                  <Input
                    id="global-expires-at"
                    type="datetime-local"
                    min={minCustomDateTime}
                    value={customExpiresAt}
                    onChange={(e) => setCustomExpiresAt(e.target.value)}
                    className="mt-1"
                  />
                  {customExpiresAt && !isCustomValid && (
                    <p className="mt-1 text-xs text-destructive">
                      {t('overrideDialog.customDateAfterToday')}
                    </p>
                  )}
                </div>
              )}
            </div>
          )}

          {canViewImpact && (
            <div className="rounded-xl border border-amber-500/30 bg-amber-500/5 p-3 text-sm">
              <div className="mb-2 flex items-center gap-2 font-medium text-amber-800 dark:text-amber-300">
                <AlertTriangleIcon className="size-4 shrink-0" />
                <span>{t('globalDialog.impactTitle')}</span>
              </div>
              {isImpactLoading ? (
                <div className="flex items-center gap-2 text-muted-foreground">
                  <Spinner className="size-4" />
                </div>
              ) : impact ? (
                <div className="grid grid-cols-1 gap-1.5 text-xs sm:grid-cols-3">
                  <div>
                    <span className="text-muted-foreground">
                      {t('globalDialog.contractualSubs')}:{' '}
                    </span>
                    <span className="font-semibold">
                      {impact.contractualSubscriptionCount}
                    </span>
                  </div>
                  <div>
                    <span className="text-muted-foreground">
                      {t('globalDialog.affectedTenants')}:{' '}
                    </span>
                    <span className="font-semibold">
                      {impact.affectedActiveTenantCount}
                    </span>
                  </div>
                  <div>
                    <span className="text-muted-foreground">
                      {t('globalDialog.affectedBranches')}:{' '}
                    </span>
                    <span className="font-semibold">
                      {impact.affectedBranchOverrideCount}
                    </span>
                  </div>
                  {impact.dependentFeatureKeys.length > 0 && (
                    <div className="sm:col-span-3">
                      <span className="text-muted-foreground">
                        {t('globalDialog.dependentFeatures')}:{' '}
                      </span>
                      <span className="font-medium">
                        {impact.dependentFeatureKeys
                          .map((k) => featureNameMap.get(k) ?? k)
                          .join(', ')}
                      </span>
                    </div>
                  )}
                </div>
              ) : null}
            </div>
          )}

          <div className="space-y-1.5">
            <Label htmlFor="global-reason">{t('globalDialog.reason')}</Label>
            <Textarea
              id="global-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t('globalDialog.reasonPlaceholder')}
              rows={3}
              required={requiresReason}
            />
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={updateMutation.isPending}
            >
              {t('globalDialog.cancel')}
            </Button>
            <Button type="submit" disabled={!canSubmit}>
              {updateMutation.isPending && <Spinner className="me-2 size-4" />}
              {t('globalDialog.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
