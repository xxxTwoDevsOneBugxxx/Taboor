import * as React from 'react'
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
import { extractTenantErrorMessage } from '#/feature/tenants/hooks/use-tenants'
import type { BillingCycle } from '#/feature/tenants/types/tenant-types'
import { normalizeBillingCycle } from '#/feature/tenants/types/tenant-types'
import { useConvertTrial } from '../../hooks/use-subscriptions'
import type { SubscriptionActionTarget } from './SubscriptionActionTarget'

interface ConvertTrialDialogProps {
  subscription: SubscriptionActionTarget | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function ConvertTrialDialog({
  subscription,
  open,
  onOpenChange,
}: ConvertTrialDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const [lastSub, setLastSub] = React.useState<SubscriptionActionTarget | null>(null)
  React.useEffect(() => {
    if (subscription) setLastSub(subscription)
  }, [subscription])
  const target = subscription ?? lastSub

  const convertMutation = useConvertTrial()
  const { data: plansData } = usePlans({ onlyActivated: true, pageSize: 50 })
  const plans = plansData?.items ?? []

  const [planId, setPlanId] = React.useState('')
  const [billingCycle, setBillingCycle] = React.useState<BillingCycle>('Monthly')
  const [autoRenew, setAutoRenew] = React.useState(true)

  React.useEffect(() => {
    if (open && target) {
      setPlanId(String(target.planId))
      setBillingCycle(normalizeBillingCycle(target.billingCycle) ?? 'Monthly')
      setAutoRenew(true)
    }
  }, [open, target?.id])

  const selectedPlan = React.useMemo(
    () => plans.find((p) => String(p.id) === planId) ?? null,
    [plans, planId],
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

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!target || !selectedPlan || !selectedPrice) return

    convertMutation.mutate(
      {
        id: target.id,
        payload: {
          planId: selectedPlan.id,
          planPriceId: selectedPrice.id,
          billingCycle: selectedPrice.billingCycle as BillingCycle,
          autoRenew,
        },
      },
      {
        onSuccess: () => {
          toast.add({ title: t('toasts.trialConverted'), type: 'success' })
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
        if (convertMutation.isPending && !next) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(next) => {
        if (!next) setLastSub(null)
      }}
    >
      <DialogContent className="sm:max-w-[520px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.convertTrial.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.convertTrial.description', {
              company: target?.tenantName ?? '',
            })}
          </DialogDescription>
        </DialogHeader>

        {target ? (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label>{t('dialogs.convertTrial.planLabel')}</Label>
                <Select value={planId} onValueChange={(v) => v && setPlanId(v)}>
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
                <Label>{t('dialogs.convertTrial.cycleLabel')}</Label>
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

            {selectedPrice ? (
              <div className="rounded-lg border border-border/70 bg-muted/30 p-3 text-sm">
                <div className="flex items-center justify-between">
                  <span className="text-muted-foreground">
                    {t('dialogs.create.agreedPricePreview')}
                  </span>
                  <span className="font-semibold tabular-nums">
                    {new Intl.NumberFormat(i18n.language).format(
                      selectedPrice.amount,
                    )}{' '}
                    {selectedPrice.currency} / {t(`cycles.${billingCycle}`)}
                  </span>
                </div>
                <p className="mt-1 text-xs text-muted-foreground">
                  {t('dialogs.convertTrial.periodNote')}
                </p>
              </div>
            ) : null}

            <div className="flex items-start gap-2.5 rounded-lg border border-border/70 p-3">
              <Checkbox
                id="convert-trial-autorenew"
                checked={autoRenew}
                onCheckedChange={(checked) => setAutoRenew(checked === true)}
              />
              <div className="space-y-0.5">
                <Label
                  htmlFor="convert-trial-autorenew"
                  className="cursor-pointer font-medium"
                >
                  {t('dialogs.convertTrial.autoRenewLabel')}
                </Label>
                <p className="text-xs text-muted-foreground">
                  {t('dialogs.convertTrial.autoRenewHint')}
                </p>
              </div>
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={convertMutation.isPending}
                onClick={() => onOpenChange(false)}
              >
                {t('dialogs.cancelButton')}
              </Button>
              <Button
                type="submit"
                disabled={
                  convertMutation.isPending || !selectedPlan || !selectedPrice
                }
              >
                {convertMutation.isPending ? <Spinner /> : null}
                {t('dialogs.convertTrial.submit')}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}
