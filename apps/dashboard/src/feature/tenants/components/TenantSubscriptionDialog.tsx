import * as React from 'react'
import { AlertTriangleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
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
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import {
  useAssignTenantSubscription,
  useCancelTenantSubscription,
  useChangeTenantPlan,
  useRenewTenantSubscription,
} from '../hooks/use-tenants'
import { normalizeBillingCycle } from '../types/tenant-types'
import type {
  BillingCycle,
  RenewalMode,
  TenantListItem,
} from '../types/tenant-types'

type SubTab = 'assign' | 'change' | 'renew' | 'cancel'

interface TenantSubscriptionDialogProps {
  tenant: TenantListItem | null
  open: boolean
  onOpenChange: (open: boolean) => void
  canCreate: boolean
  canChangePlan: boolean
  canRenew: boolean
  canCancel: boolean
}

export function TenantSubscriptionDialog({
  tenant,
  open,
  onOpenChange,
  canCreate,
  canChangePlan,
  canRenew,
  canCancel,
}: TenantSubscriptionDialogProps) {
  const { t } = useTranslation('tenants')
  const [lastTenant, setLastTenant] = React.useState<TenantListItem | null>(
    tenant,
  )
  if (open && tenant && tenant.id !== lastTenant?.id) {
    setLastTenant(tenant)
  }
  const activeTenant = open ? tenant : lastTenant

  const tenantId = activeTenant?.id ?? ''
  const hasExistingSub = Boolean(activeTenant?.subscriptionStatus)
  const hasActiveOrTrial =
    activeTenant?.subscriptionStatus === 'Active' ||
    activeTenant?.subscriptionStatus === 'Trialing'

  const assignMutation = useAssignTenantSubscription(tenantId)
  const changePlanMutation = useChangeTenantPlan(tenantId)
  const renewMutation = useRenewTenantSubscription(tenantId)
  const cancelMutation = useCancelTenantSubscription(tenantId)

  const { data: plansData } = usePlans({ onlyActivated: true, pageSize: 50 })
  const plans = plansData?.items ?? []

  const availableTabs = [
    ...(!hasActiveOrTrial && canCreate
      ? [{ value: 'assign', label: t('subscriptionDialog.tabs.assign') }]
      : []),
    ...(hasExistingSub && canChangePlan
      ? [{ value: 'change', label: t('subscriptionDialog.tabs.changePlan') }]
      : []),
    ...(hasExistingSub && canRenew
      ? [{ value: 'renew', label: t('subscriptionDialog.tabs.renew') }]
      : []),
    ...(hasExistingSub &&
    canCancel &&
    tenant?.subscriptionStatus !== 'Canceled' &&
    tenant?.subscriptionStatus !== 'Expired'
      ? [{ value: 'cancel', label: t('subscriptionDialog.tabs.cancel') }]
      : []),
  ]

  const [tab, setTab] = React.useState<SubTab>('assign')
  const [planId, setPlanId] = React.useState('')
  const [billingCycle, setBillingCycle] = React.useState<BillingCycle>('Monthly')
  const [isTrial, setIsTrial] = React.useState(true)
  const [trialDays, setTrialDays] = React.useState('14')
  const [renewalMode, setRenewalMode] = React.useState<RenewalMode>(
    'KeepExistingTerms',
  )
  const [cancelReason, setCancelReason] = React.useState('')

  React.useEffect(() => {
    if (!open || !tenant) return
    const defaultTab = (availableTabs[0]?.value ?? 'assign') as SubTab
    setTab(defaultTab)
    setPlanId(tenant.planId ? String(tenant.planId) : '')
    setBillingCycle(tenant.billingCycle ?? 'Monthly')
    setIsTrial(true)
    setTrialDays('14')
    setRenewalMode('KeepExistingTerms')
    setCancelReason('')
  }, [open, tenant?.id])

  const selectedPlan = plans.find((p) => String(p.id) === planId)
  const monthlySupported =
    !selectedPlan ||
    selectedPlan.prices.some(
      (pr) => pr.isActive && normalizeBillingCycle(pr.billingCycle) === 'Monthly',
    )
  const yearlySupported =
    !selectedPlan ||
    selectedPlan.prices.some(
      (pr) => pr.isActive && normalizeBillingCycle(pr.billingCycle) === 'Yearly',
    )
  const selectedPrice = selectedPlan?.prices.find(
    (pr) => pr.isActive && normalizeBillingCycle(pr.billingCycle) === billingCycle,
  )

  const isBusy =
    assignMutation.isPending ||
    changePlanMutation.isPending ||
    renewMutation.isPending ||
    cancelMutation.isPending

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!tenant || isBusy) return

    try {
      if (tab === 'assign') {
        await assignMutation.mutateAsync({
          planId: Number(planId),
          isTrial,
          trialDays: isTrial ? Number(trialDays) || 14 : undefined,
          billingCycle,
          planPriceId: selectedPrice?.id,
        })
      } else if (tab === 'change') {
        await changePlanMutation.mutateAsync({
          newPlanId: Number(planId),
          billingCycle,
          planPriceId: selectedPrice?.id,
        })
      } else if (tab === 'renew') {
        if (!activeTenant?.subscriptionConcurrencyStamp) return
        await renewMutation.mutateAsync({
          billingCycle,
          renewalMode,
          planPriceId:
            renewalMode === 'ApplyCurrentPlanTerms'
              ? selectedPrice?.id
              : undefined,
          expectedConcurrencyStamp: activeTenant.subscriptionConcurrencyStamp,
        })
      } else {
        await cancelMutation.mutateAsync({ reason: cancelReason.trim() })
      }
      onOpenChange(false)
    } catch {
      // Handled by hook toast
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next && isBusy) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(nextOpen) => {
        if (!nextOpen) setLastTenant(null)
      }}
    >
      <DialogContent className="w-[min(95vw,580px)] max-w-[min(95vw,580px)] sm:max-w-[min(95vw,580px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('subscriptionDialog.title')}</DialogTitle>
          <DialogDescription>
            {activeTenant ? `${activeTenant.name} — ` : ''}
            {t('subscriptionDialog.subtitle')}
          </DialogDescription>
          {availableTabs.length > 0 && (
            <div className="pt-2">
              <SegmentedControl
                asTabs
                ariaLabel={t('subscriptionDialog.title')}
                value={tab}
                onValueChange={(v) => setTab(v as SubTab)}
                options={availableTabs}
              />
            </div>
          )}
        </DialogHeader>

        <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
          {(tab === 'assign' || tab === 'change') && (
            <>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div className="space-y-1.5">
                  <Label>{t('subscriptionDialog.plan')}</Label>
                  <Select
                    value={planId}
                    onValueChange={(v) => {
                      const nextPlanId = v ?? ''
                      setPlanId(nextPlanId)
                      const nextPlan = plans.find(
                        (p) => String(p.id) === nextPlanId,
                      )
                      const activeCycles = (nextPlan?.prices ?? [])
                        .filter((pr) => pr.isActive)
                        .map((pr) => normalizeBillingCycle(pr.billingCycle))
                        .filter((c): c is BillingCycle => c !== null)
                      if (
                        activeCycles.length > 0 &&
                        !activeCycles.includes(billingCycle)
                      ) {
                        setBillingCycle(activeCycles[0])
                      }
                    }}
                  >
                    <SelectTrigger>
                      <SelectValue placeholder={t('wizard.fields.selectPlan')}>
                        {selectedPlan
                          ? selectedPlan.name
                          : t('wizard.fields.selectPlan')}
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

                <div className="space-y-1.5">
                  <Label>{t('subscriptionDialog.billingCycle')}</Label>
                  <Select
                    value={billingCycle}
                    onValueChange={(v) =>
                      setBillingCycle((v ?? 'Monthly'))
                    }
                  >
                    <SelectTrigger>
                      <SelectValue>{t(`cycles.${billingCycle}`)}</SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="Monthly" disabled={!monthlySupported}>
                        {t('cycles.Monthly')}
                        {!monthlySupported
                          ? ` (${t('wizard.fields.cycleUnavailable')})`
                          : ''}
                      </SelectItem>
                      <SelectItem value="Yearly" disabled={!yearlySupported}>
                        {t('cycles.Yearly')}
                        {!yearlySupported
                          ? ` (${t('wizard.fields.cycleUnavailable')})`
                          : ''}
                      </SelectItem>
                    </SelectContent>
                  </Select>
                </div>
              </div>

              {tab === 'assign' && (
                <div className="space-y-3">
                  <div className="flex items-center gap-2.5">
                    <Checkbox
                      id="sub-is-trial"
                      checked={isTrial}
                      onCheckedChange={(checked) => setIsTrial(Boolean(checked))}
                    />
                    <Label htmlFor="sub-is-trial" className="cursor-pointer">
                      {t('subscriptionDialog.isTrial')}
                    </Label>
                  </div>
                  {isTrial && (
                    <div className="max-w-xs space-y-1.5">
                      <Label htmlFor="sub-trial-days">
                        {t('subscriptionDialog.trialDays')}
                      </Label>
                      <Input
                        id="sub-trial-days"
                        type="number"
                        min={1}
                        max={365}
                        value={trialDays}
                        onChange={(e) => setTrialDays(e.target.value)}
                      />
                    </div>
                  )}
                </div>
              )}
            </>
          )}

          {tab === 'renew' && (
            <div className="space-y-4">
              <div className="space-y-1.5">
                <Label>{t('subscriptionDialog.renewalMode')}</Label>
                <Select
                  value={renewalMode}
                  onValueChange={(v) =>
                    setRenewalMode((v ?? 'KeepExistingTerms'))
                  }
                >
                  <SelectTrigger>
                    <SelectValue>
                      {renewalMode === 'KeepExistingTerms'
                        ? t('subscriptionDialog.keepTerms')
                        : t('subscriptionDialog.applyTerms')}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="KeepExistingTerms">
                      {t('subscriptionDialog.keepTerms')}
                    </SelectItem>
                    <SelectItem value="ApplyCurrentPlanTerms">
                      {t('subscriptionDialog.applyTerms')}
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>

              <div className="space-y-1.5">
                <Label>{t('subscriptionDialog.billingCycle')}</Label>
                <Select
                  value={billingCycle}
                  onValueChange={(v) =>
                    setBillingCycle((v ?? 'Monthly'))
                  }
                >
                  <SelectTrigger>
                    <SelectValue>{t(`cycles.${billingCycle}`)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Monthly">
                      {t('cycles.Monthly')}
                    </SelectItem>
                    <SelectItem value="Yearly">
                      {t('cycles.Yearly')}
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>
          )}

          {tab === 'cancel' && (
            <div className="space-y-3">
              <div className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-xs text-foreground">
                <AlertTriangleIcon className="mt-0.5 size-4 shrink-0 text-destructive" />
                <span>{t('subscriptionDialog.cancelWarning')}</span>
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="sub-cancel-reason">
                  {t('subscriptionDialog.cancelReason')}
                </Label>
                <Textarea
                  id="sub-cancel-reason"
                  rows={3}
                  value={cancelReason}
                  onChange={(e) => setCancelReason(e.target.value)}
                  placeholder={t('subscriptionDialog.cancelReasonPlaceholder')}
                />
              </div>
            </div>
          )}

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={isBusy}
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="submit"
              variant={tab === 'cancel' ? 'destructive' : 'default'}
              disabled={
                isBusy ||
                ((tab === 'assign' || tab === 'change') && !planId) ||
                (tab === 'cancel' && cancelReason.trim().length < 3)
              }
            >
              {isBusy && <Spinner className="me-1.5 size-4" />}
              {t('actions.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
