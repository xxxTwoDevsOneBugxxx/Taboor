import * as React from 'react'
import { AlertTriangleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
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
import { useFeaturesRegistry } from '#/feature/features/hooks/use-features'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { extractTenantErrorMessage } from '#/feature/tenants/hooks/use-tenants'
import type { BillingCycle } from '#/feature/tenants/types/tenant-types'
import { normalizeBillingCycle } from '#/feature/tenants/types/tenant-types'
import { formatLocalDate } from '#/lib/date-format'
import {
  useChangeSubscriptionPlan,
  usePlanChangeEligibility,
} from '../../hooks/use-subscriptions'
import type { SubscriptionActionTarget } from './SubscriptionActionTarget'

interface ChangeSubscriptionPlanDialogProps {
  subscription: SubscriptionActionTarget | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function ChangeSubscriptionPlanDialog({
  subscription,
  open,
  onOpenChange,
}: ChangeSubscriptionPlanDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const canViewFeatures = useHasPlatformPermission('Platform.Features.View')
  const { data: registryFeatures = [] } = useFeaturesRegistry({}, open && canViewFeatures)
  const featureNameByKey = React.useMemo(
    () => new Map(registryFeatures.map((f) => [f.key, f.name])),
    [registryFeatures],
  )
  const [lastSub, setLastSub] = React.useState<SubscriptionActionTarget | null>(null)
  React.useEffect(() => {
    if (subscription) setLastSub(subscription)
  }, [subscription])
  const target = subscription ?? lastSub

  const changeMutation = useChangeSubscriptionPlan()
  const { data: plansData } = usePlans({ onlyActivated: true, pageSize: 50 })
  const plans = plansData?.items ?? []

  const [newPlanId, setNewPlanId] = React.useState('')
  const [billingCycle, setBillingCycle] = React.useState<BillingCycle>('Monthly')

  React.useEffect(() => {
    if (open && target) {
      setNewPlanId(String(target.planId))
      setBillingCycle(normalizeBillingCycle(target.billingCycle) ?? 'Monthly')
    }
  }, [open, target?.id])

  const selectedPlan = React.useMemo(
    () => plans.find((p) => String(p.id) === newPlanId) ?? null,
    [plans, newPlanId],
  )

  const activePrices = React.useMemo(
    () => (selectedPlan?.prices ?? []).filter((p) => p.isActive),
    [selectedPlan],
  )

  const monthlyPrice = activePrices.find(
    (p) => normalizeBillingCycle(p.billingCycle) === 'Monthly',
  )
  const yearlyPrice = activePrices.find(
    (p) => normalizeBillingCycle(p.billingCycle) === 'Yearly',
  )

  React.useEffect(() => {
    if (!selectedPlan) return
    if (billingCycle === 'Monthly' && !monthlyPrice && yearlyPrice) {
      setBillingCycle('Yearly')
    } else if (billingCycle === 'Yearly' && !yearlyPrice && monthlyPrice) {
      setBillingCycle('Monthly')
    }
  }, [selectedPlan, billingCycle, monthlyPrice, yearlyPrice])

  const selectedPrice =
    billingCycle === 'Monthly'
      ? (monthlyPrice ?? yearlyPrice)
      : (yearlyPrice ?? monthlyPrice)

  const isSameExactSelection =
    Boolean(target) &&
    Boolean(selectedPlan) &&
    Boolean(selectedPrice) &&
    target!.planId === selectedPlan!.id &&
    target!.planPriceId === selectedPrice!.id

  const eligibilityQuery = usePlanChangeEligibility(
    target?.id ?? null,
    selectedPlan?.id ?? null,
    selectedPrice?.id,
    billingCycle,
    open && Boolean(target) && Boolean(selectedPlan) && Boolean(selectedPrice) && !isSameExactSelection,
  )

  const eligibility = eligibilityQuery.data

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!target || !selectedPlan || !selectedPrice || !eligibility?.isEligible) {
      return
    }

    changeMutation.mutate(
      {
        id: target.id,
        payload: {
          newPlanId: selectedPlan.id,
          billingCycle: selectedPrice.billingCycle as BillingCycle,
          planPriceId: selectedPrice.id,
        },
      },
      {
        onSuccess: () => {
          toast.add({ title: t('toasts.planChanged'), type: 'success' })
          onOpenChange(false)
        },
        onError: (err) => {
          toast.add({ title: extractTenantErrorMessage(err), type: 'error' })
        },
      },
    )
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (changeMutation.isPending && !next) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(next) => {
        if (!next) setLastSub(null)
      }}
    >
      <DialogContent className="sm:max-w-[580px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.changePlan.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.changePlan.description', {
              company: target?.tenantName ?? '',
            })}
          </DialogDescription>
        </DialogHeader>

        {target ? (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label>{t('dialogs.changePlan.targetPlanLabel')}</Label>
                <Select value={newPlanId} onValueChange={(v) => v && setNewPlanId(v)}>
                  <SelectTrigger>
                    <SelectValue>{selectedPlan?.name || undefined}</SelectValue>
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
                <Label>{t('dialogs.changePlan.cycleLabel')}</Label>
                <Select
                  value={billingCycle}
                  onValueChange={(v) => v && setBillingCycle(v)}
                >
                  <SelectTrigger>
                    <SelectValue>{t(`cycles.${billingCycle}`)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Monthly" disabled={Boolean(selectedPlan && !monthlyPrice)}>
                      {t('cycles.Monthly')}
                    </SelectItem>
                    <SelectItem value="Yearly" disabled={Boolean(selectedPlan && !yearlyPrice)}>
                      {t('cycles.Yearly')}
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>

            {eligibilityQuery.isFetching ? (
              <div className="flex items-center gap-2 rounded-lg border border-border/70 p-3 text-sm text-muted-foreground">
                <Spinner className="size-4" />
                <span>{t('dialogs.changePlan.checkingEligibility')}</span>
              </div>
            ) : eligibility ? (
              <div className="space-y-3">
                <div className="rounded-lg border border-border/70 bg-muted/30 p-3 text-sm">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-medium">
                      {t('dialogs.changePlan.comparisonTitle')}
                    </span>
                    <Badge
                      variant={
                        eligibility.direction === 'Upgrade'
                          ? 'success'
                          : eligibility.direction === 'Downgrade'
                            ? 'warning'
                            : 'info'
                      }
                    >
                      {t(`dialogs.changePlan.direction.${eligibility.direction}`)}
                    </Badge>
                  </div>

                  <div className="mt-2 grid grid-cols-2 gap-3">
                    <div>
                      <div className="text-xs text-muted-foreground">
                        {t('dialogs.changePlan.current')}
                      </div>
                      <div className="font-medium">{target.planName}</div>
                      <div className="text-xs tabular-nums text-muted-foreground">
                        {new Intl.NumberFormat(i18n.language).format(target.agreedPrice)}{' '}
                        {target.currency} / {t(`cycles.${normalizeBillingCycle(target.billingCycle) ?? 'Monthly'}`)}
                      </div>
                    </div>
                    <div>
                      <div className="text-xs text-muted-foreground">
                        {t('dialogs.changePlan.target')}
                      </div>
                      <div className="font-medium">{eligibility.targetPlanName}</div>
                      <div className="text-xs tabular-nums text-muted-foreground">
                        {new Intl.NumberFormat(i18n.language).format(eligibility.targetPrice)}{' '}
                        {eligibility.targetCurrency} / {t(`cycles.${normalizeBillingCycle(eligibility.targetBillingCycle) ?? billingCycle}`)}
                      </div>
                    </div>
                  </div>

                  <p className="mt-2 text-xs text-muted-foreground">
                    {t('dialogs.changePlan.effectivePeriodNote', {
                      date: formatLocalDate(eligibility.currentEndDate, i18n.language),
                    })}
                  </p>
                  {((eligibility.addedFeatureKeys?.length ?? 0) > 0 ||
                    (eligibility.removedFeatureKeys?.length ?? 0) > 0) && (
                    <div className="mt-2 flex flex-wrap gap-1.5">
                      {eligibility.addedFeatureKeys?.map((fk) => (
                        <Badge key={`add-${fk}`} variant="success" className="text-[11px]">
                          +{featureNameByKey.get(fk) ?? fk}
                        </Badge>
                      ))}
                      {eligibility.removedFeatureKeys?.map((fk) => (
                        <Badge key={`rem-${fk}`} variant="warning" className="text-[11px]">
                          -{featureNameByKey.get(fk) ?? fk}
                        </Badge>
                      ))}
                    </div>
                  )}
                </div>

                {!eligibility.isEligible ? (
                  <div className="rounded-lg border border-destructive/40 bg-destructive/10 p-3 text-sm text-destructive">
                    <div className="flex items-center gap-2 font-medium">
                      <AlertTriangleIcon className="size-4 shrink-0" />
                      <span>{t('dialogs.changePlan.blockedTitle')}</span>
                    </div>
                    <ul className="mt-2 list-disc space-y-1 ps-5 text-xs">
                      {eligibility.violations.map((v, idx) => (
                        <li key={`${v.resourceKey}-${v.branchId ?? idx}`}>
                          {v.branchName
                            ? t('dialogs.changePlan.violationBranchLine', {
                                resource: t(`details.limits.keys.${v.resourceKey}`),
                                branch: v.branchName,
                                used: v.currentUsage,
                                limit: v.targetLimit,
                                excess: v.excessUsage,
                              })
                            : t('dialogs.changePlan.violationLine', {
                                resource: t(`details.limits.keys.${v.resourceKey}`),
                                used: v.currentUsage,
                                limit: v.targetLimit,
                                excess: v.excessUsage,
                              })}
                        </li>
                      ))}
                    </ul>
                  </div>
                ) : null}

                {eligibility.unavailableResources.length > 0 ? (
                  <p className="text-xs text-muted-foreground">
                    {t('dialogs.changePlan.unavailableNote')}
                  </p>
                ) : null}
              </div>
            ) : null}

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={changeMutation.isPending}
                onClick={() => onOpenChange(false)}
              >
                {t('dialogs.cancelButton')}
              </Button>
              <Button
                type="submit"
                disabled={
                  changeMutation.isPending ||
                  isSameExactSelection ||
                  eligibilityQuery.isFetching ||
                  !eligibility?.isEligible
                }
              >
                {changeMutation.isPending ? <Spinner /> : null}
                {t('dialogs.changePlan.submit')}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}
