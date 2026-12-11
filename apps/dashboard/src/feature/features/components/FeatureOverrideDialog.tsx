import * as React from 'react'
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
import { useTenants } from '#/feature/tenants/hooks/use-tenants'
import {
  useFeatureBranchesLookup,
  useFeaturesRegistry,
  useTenantEffectiveFeatures,
  useUpsertFeatureOverride,
} from '../hooks/use-features'
import type {
  FeatureOverrideItem,
  FeatureOverrideScope,
  FeatureOverrideState,
  FeatureRestrictionMode,
} from '../types/feature-types'
import {
  getMinFutureCustomDateTime,
  isCustomDateAfterToday,
  toLocalDateTimeInputValue,
} from '../utils/feature-date'

type DurationPreset = '7' | '14' | '30' | 'custom' | 'none'

interface FeatureOverrideDialogProps {
  scope: FeatureOverrideScope
  editingOverride?: FeatureOverrideItem | null
  initialTenantId?: string | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function FeatureOverrideDialog({
  scope,
  editingOverride = null,
  initialTenantId = null,
  open,
  onOpenChange,
}: FeatureOverrideDialogProps) {
  const { t } = useTranslation('features')
  const upsertMutation = useUpsertFeatureOverride()
  const isBranchCreate = scope === 'Branch' && !editingOverride
  const {
    data: tenantsData,
    isLoading: isTenantsLoading,
    isError: isTenantsError,
  } = useTenants({
    pageSize: 50,
    hasBranchesOnly: isBranchCreate ? true : undefined,
  })
  const tenants = React.useMemo(() => {
    const all = tenantsData?.items ?? []
    if (isBranchCreate) {
      return all.filter(
        (ten) =>
          ten.branchesCount === null ||
          ten.branchesCount === undefined ||
          ten.branchesCount > 0,
      )
    }
    return all
  }, [tenantsData?.items, isBranchCreate])

  const {
    data: registry = [],
    isLoading: isRegistryLoading,
    isError: isRegistryError,
  } = useFeaturesRegistry({}, open)

  const [tenantId, setTenantId] = React.useState('')
  const [branchId, setBranchId] = React.useState('')
  const [featureKey, setFeatureKey] = React.useState('')
  const [state, setState] = React.useState<FeatureOverrideState>('Enabled')
  const [restrictionMode, setRestrictionMode] =
    React.useState<FeatureRestrictionMode>('Restricted')
  const [durationPreset, setDurationPreset] =
    React.useState<DurationPreset>('14')
  const [customExpiresAt, setCustomExpiresAt] = React.useState('')
  const [reason, setReason] = React.useState('')

  const { data: tenantEffective } = useTenantEffectiveFeatures(
    tenantId || null,
    null,
    open && scope === 'Branch' && !editingOverride && Boolean(tenantId),
  )

  const tenantRestrictionByKey = React.useMemo(() => {
    const map = new Map<string, string>()
    for (const item of tenantEffective?.features ?? []) {
      map.set(item.featureKey, item.reasonCode)
    }
    return map
  }, [tenantEffective])

  const eligibleFeatures = React.useMemo(
    () =>
      registry.filter((f) => {
        const usable =
          f.lifecycleStatus === 'Available' ||
          f.lifecycleStatus === 'Deprecated'
        if (!usable) return false

        const supportsScope =
          scope === 'Branch'
            ? f.supportsBranchOverride
            : f.supportsTenantOverride
        if (!supportsScope) return false

        if (editingOverride) return true

        if (state === 'Enabled') {
          if (!f.globalIsEnabled || f.globalRestrictionMode !== 'None') {
            return false
          }

          if (scope === 'Branch') {
            const tenantReason = tenantRestrictionByKey.get(f.key)
            if (
              tenantReason === 'TENANT_FULL_DISABLED' ||
              tenantReason === 'TENANT_RESTRICTED'
            ) {
              return false
            }
          }
        }

        return true
      }),
    [registry, scope, editingOverride, state, tenantRestrictionByKey],
  )

  React.useEffect(() => {
    if (!open) return
    if (editingOverride) {
      setTenantId(editingOverride.tenantId)
      setBranchId(editingOverride.branchId ?? '')
      setFeatureKey(editingOverride.featureKey)
      setState(editingOverride.state)
      setRestrictionMode(
        editingOverride.restrictionMode === 'None'
          ? 'Restricted'
          : editingOverride.restrictionMode,
      )
      setDurationPreset(editingOverride.expiresAt ? 'custom' : 'none')
      setCustomExpiresAt(toLocalDateTimeInputValue(editingOverride.expiresAt))
      setReason(editingOverride.reason)
    } else {
      setTenantId(initialTenantId ?? (tenants.length > 0 ? tenants[0].id : ''))
      setBranchId('')
      setFeatureKey('')
      setState('Enabled')
      setRestrictionMode('Restricted')
      setDurationPreset('14')
      setCustomExpiresAt('')
      setReason('')
    }
  }, [open, editingOverride?.id, initialTenantId])

  const {
    data: branches = [],
    isLoading: isBranchesLoading,
    isError: isBranchesError,
  } = useFeatureBranchesLookup(
    scope === 'Branch' ? tenantId || null : null,
    open && scope === 'Branch' && Boolean(tenantId),
  )

  React.useEffect(() => {
    if (open && !editingOverride && !tenantId && tenants.length > 0) {
      setTenantId(initialTenantId ?? tenants[0].id)
    }
  }, [open, editingOverride, tenantId, tenants, initialTenantId])

  React.useEffect(() => {
    if (!open || editingOverride) return
    if (eligibleFeatures.length === 0) {
      if (featureKey) setFeatureKey('')
      return
    }
    if (!featureKey || !eligibleFeatures.some((f) => f.key === featureKey)) {
      setFeatureKey(eligibleFeatures[0].key)
    }
  }, [open, editingOverride, featureKey, eligibleFeatures])

  React.useEffect(() => {
    if (!open || scope !== 'Branch' || editingOverride) return
    if (branches.length === 0) {
      if (branchId) setBranchId('')
      return
    }
    if (!branchId || !branches.some((b) => b.id === branchId)) {
      setBranchId(branches[0].id)
    }
  }, [open, scope, editingOverride, branchId, branches])

  const computeExpiresAt = (): string | null => {
    if (durationPreset === 'none') return null
    if (durationPreset === 'custom') {
      return customExpiresAt ? new Date(customExpiresAt).toISOString() : null
    }
    const days = Number(durationPreset)
    return new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString()
  }

  const minCustomDateTime = getMinFutureCustomDateTime()

  const isCustomValid =
    durationPreset !== 'custom' || isCustomDateAfterToday(customExpiresAt)

  const canSubmit =
    Boolean(tenantId) &&
    (scope === 'Tenant' || Boolean(branchId)) &&
    Boolean(featureKey) &&
    reason.trim().length > 0 &&
    isCustomValid &&
    !upsertMutation.isPending

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!canSubmit) return

    try {
      await upsertMutation.mutateAsync({
        id: editingOverride?.id ?? null,
        payload: {
          featureKey,
          scope,
          tenantId,
          branchId: scope === 'Branch' ? branchId : null,
          state,
          restrictionMode: state === 'Disabled' ? restrictionMode : 'None',
          reason: reason.trim(),
          expiresAt: computeExpiresAt(),
          expectedConcurrencyStamp: editingOverride?.concurrencyStamp,
        },
      })
      toast.add({ title: t('toasts.overrideSaved'), type: 'success' })
      onOpenChange(false)
    } catch {
      toast.add({ title: t('toasts.error'), type: 'error' })
    }
  }

  const title = editingOverride
    ? t('overrideDialog.editTitle')
    : scope === 'Branch'
      ? t('overrideDialog.createBranchTitle')
      : t('overrideDialog.createTenantTitle')

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next && upsertMutation.isPending) return
        onOpenChange(next)
      }}
    >
      <DialogContent className="w-[min(95vw,560px)] max-w-[min(95vw,560px)] sm:max-w-[min(95vw,560px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{t('overrideDialog.subtitle')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label>{t('overrideDialog.tenant')}</Label>
              <Select
                value={tenantId}
                onValueChange={(v) => {
                  setTenantId(v ?? '')
                  setBranchId('')
                  setFeatureKey('')
                }}
                disabled={Boolean(editingOverride)}
              >
                <SelectTrigger>
                  <SelectValue placeholder={t('overrideDialog.selectTenant')}>
                    {tenants.find((ten) => ten.id === tenantId)?.name ??
                      editingOverride?.tenantName ??
                      t('overrideDialog.selectTenant')}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {isTenantsLoading ? (
                    <div className="px-2 py-2 text-xs text-muted-foreground">
                      {t('overrideDialog.loadingTenants')}
                    </div>
                  ) : isTenantsError ? (
                    <div className="px-2 py-2 text-xs text-destructive">
                      {t('overrideDialog.errorTenants')}
                    </div>
                  ) : tenants.length === 0 ? (
                    <div className="px-2 py-2 text-xs text-muted-foreground">
                      {scope === 'Branch'
                        ? t('overrideDialog.emptyTenantsWithBranches')
                        : t('overrideDialog.selectTenant')}
                    </div>
                  ) : (
                    tenants.map((ten) => (
                      <SelectItem key={ten.id} value={ten.id}>
                        {ten.name}
                      </SelectItem>
                    ))
                  )}
                </SelectContent>
              </Select>
            </div>

            {scope === 'Branch' && (
              <div className="space-y-1.5">
                <Label>{t('overrideDialog.branch')}</Label>
                <Select
                  value={branchId}
                  onValueChange={(v) => {
                    setBranchId(v ?? '')
                    setFeatureKey('')
                  }}
                  disabled={Boolean(editingOverride)}
                >
                  <SelectTrigger>
                    <SelectValue
                      placeholder={t('overrideDialog.selectBranch')}
                    >
                      {branches.find((b) => b.id === branchId)?.name ??
                        editingOverride?.branchName ??
                        t('overrideDialog.selectBranch')}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    {isBranchesLoading ? (
                      <div className="px-2 py-2 text-xs text-muted-foreground">
                        {t('overrideDialog.loadingBranches')}
                      </div>
                    ) : isBranchesError ? (
                      <div className="px-2 py-2 text-xs text-destructive">
                        {t('overrideDialog.errorBranches')}
                      </div>
                    ) : branches.length === 0 ? (
                      <div className="px-2 py-2 text-xs text-muted-foreground">
                        {t('overrideDialog.emptyBranches')}
                      </div>
                    ) : (
                      branches.map((b) => (
                        <SelectItem key={b.id} value={b.id}>
                          {b.name}
                        </SelectItem>
                      ))
                    )}
                  </SelectContent>
                </Select>
              </div>
            )}

            <div className="space-y-1.5 sm:col-span-2">
              <Label>{t('overrideDialog.feature')}</Label>
              <Select
                value={featureKey}
                onValueChange={(v) => setFeatureKey(v ?? '')}
                disabled={Boolean(editingOverride)}
              >
                <SelectTrigger>
                  <SelectValue
                    placeholder={t('overrideDialog.selectFeature')}
                  >
                    {eligibleFeatures.find((f) => f.key === featureKey)?.name ??
                      editingOverride?.featureName ??
                      t('overrideDialog.selectFeature')}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {isRegistryLoading ? (
                    <div className="px-2 py-2 text-xs text-muted-foreground">
                      {t('overrideDialog.loadingFeatures')}
                    </div>
                  ) : isRegistryError ? (
                    <div className="px-2 py-2 text-xs text-destructive">
                      {t('overrideDialog.errorFeatures')}
                    </div>
                  ) : eligibleFeatures.length === 0 ? (
                    <div className="px-2 py-2 text-xs text-muted-foreground">
                      {t('overrideDialog.emptyFeatures')}
                    </div>
                  ) : (
                    eligibleFeatures.map((f) => (
                      <SelectItem key={f.key} value={f.key}>
                        {f.name}
                      </SelectItem>
                    ))
                  )}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label>{t('overrideDialog.state')}</Label>
              <Select
                value={state}
                onValueChange={(v) =>
                  setState((v ?? 'Enabled'))
                }
              >
                <SelectTrigger>
                  <SelectValue>{t(`overrideState.${state}`)}</SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="Enabled">
                    {t('overrideState.Enabled')}
                  </SelectItem>
                  <SelectItem value="Disabled">
                    {t('overrideState.Disabled')}
                  </SelectItem>
                </SelectContent>
              </Select>
            </div>

            {state === 'Disabled' && (
              <div className="space-y-1.5">
                <Label>{t('overrideDialog.restrictionMode')}</Label>
                <Select
                  value={restrictionMode}
                  onValueChange={(v) =>
                    setRestrictionMode(
                      (v ?? 'Restricted'),
                    )
                  }
                >
                  <SelectTrigger>
                    <SelectValue>
                      {t(`restrictionMode.${restrictionMode}`)}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Restricted">
                      {t('restrictionMode.Restricted')}
                    </SelectItem>
                    <SelectItem value="FullDisable">
                      {t('restrictionMode.FullDisable')}
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>
            )}
          </div>

          <div className="space-y-2">
            <Label>{t('overrideDialog.duration')}</Label>
            <div className="flex flex-wrap gap-2">
              {(['7', '14', '30', 'custom', 'none'] as DurationPreset[]).map(
                (preset) => (
                  <Button
                    key={preset}
                    type="button"
                    size="sm"
                    variant={durationPreset === preset ? 'default' : 'outline'}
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
              <div className="space-y-1">
                <Input
                  type="datetime-local"
                  min={minCustomDateTime}
                  value={customExpiresAt}
                  onChange={(e) => setCustomExpiresAt(e.target.value)}
                />
                {customExpiresAt && !isCustomValid && (
                  <p className="text-xs text-destructive">
                    {t('overrideDialog.customDateAfterToday')}
                  </p>
                )}
              </div>
            )}
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="override-reason">{t('overrideDialog.reason')}</Label>
            <Textarea
              id="override-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t('overrideDialog.reasonPlaceholder')}
              rows={3}
              required
            />
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={upsertMutation.isPending}
            >
              {t('overrideDialog.cancel')}
            </Button>
            <Button type="submit" disabled={!canSubmit}>
              {upsertMutation.isPending && <Spinner className="me-2 size-4" />}
              {t('overrideDialog.save')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
