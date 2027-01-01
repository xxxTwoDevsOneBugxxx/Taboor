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
import { toast } from '#/components/ui/toast'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import { extractTenantErrorMessage } from '#/feature/tenants/hooks/use-tenants'
import type { BillingCycle, RenewalMode } from '#/feature/tenants/types/tenant-types'
import { normalizeBillingCycle } from '#/feature/tenants/types/tenant-types'
import { useRenewSubscription } from '../../hooks/use-subscriptions'
import type { SubscriptionActionTarget } from './SubscriptionActionTarget'

interface RenewSubscriptionDialogProps {
  subscription: SubscriptionActionTarget | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function RenewSubscriptionDialog({
  subscription,
  open,
  onOpenChange,
}: RenewSubscriptionDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const [lastSub, setLastSub] = React.useState<SubscriptionActionTarget | null>(null)
  React.useEffect(() => {
    if (subscription) setLastSub(subscription)
  }, [subscription])
  const target = subscription ?? lastSub

  const renewMutation = useRenewSubscription()
  const { data: plansData } = usePlans({ pageSize: 50 })

  const [renewalMode, setRenewalMode] = React.useState<RenewalMode>('KeepExistingTerms')
  const [billingCycle, setBillingCycle] = React.useState<BillingCycle>('Monthly')
  const [externalPaymentId, setExternalPaymentId] = React.useState('')

  React.useEffect(() => {
    if (open && target) {
      setRenewalMode('KeepExistingTerms')
      setBillingCycle(normalizeBillingCycle(target.billingCycle) ?? 'Monthly')
      setExternalPaymentId('')
    }
  }, [open, target?.id])

  const currentPlan = React.useMemo(
    () => (plansData?.items ?? []).find((p) => p.id === target?.planId) ?? null,
    [plansData, target?.planId],
  )

  const activePrices = React.useMemo(
    () => (currentPlan?.prices ?? []).filter((p) => p.isActive),
    [currentPlan],
  )

  const selectedCurrentPrice = activePrices.find(
    (p) => normalizeBillingCycle(p.billingCycle) === billingCycle,
  )

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!target) return

    renewMutation.mutate(
      {
        id: target.id,
        payload: {
          renewalMode,
          billingCycle:
            renewalMode === 'ApplyCurrentPlanTerms'
              ? billingCycle
              : target.billingCycle,
          planPriceId:
            renewalMode === 'ApplyCurrentPlanTerms'
              ? selectedCurrentPrice?.id
              : undefined,
          externalPaymentId: externalPaymentId.trim() || undefined,
          expectedConcurrencyStamp: target.concurrencyStamp,
        },
      },
      {
        onSuccess: () => {
          toast.add({ title: t('toasts.renewed'), type: 'success' })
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
        if (renewMutation.isPending && !next) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(next) => {
        if (!next) setLastSub(null)
      }}
    >
      <DialogContent className="sm:max-w-[540px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.renew.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.renew.description', {
              company: target?.tenantName ?? '',
            })}
          </DialogDescription>
        </DialogHeader>

        {target ? (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="space-y-1.5">
              <Label>{t('dialogs.renew.modeLabel')}</Label>
              <Select
                value={renewalMode}
                onValueChange={(v) => v && setRenewalMode(v)}
              >
                <SelectTrigger>
                  <SelectValue>
                    {renewalMode === 'KeepExistingTerms'
                      ? t('dialogs.renew.keepTerms')
                      : t('dialogs.renew.applyCurrentTerms')}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="KeepExistingTerms">
                    {t('dialogs.renew.keepTerms')}
                  </SelectItem>
                  <SelectItem value="ApplyCurrentPlanTerms">
                    {t('dialogs.renew.applyCurrentTerms')}
                  </SelectItem>
                </SelectContent>
              </Select>
              <p className="text-xs text-muted-foreground">
                {renewalMode === 'KeepExistingTerms'
                  ? t('dialogs.renew.keepTermsDesc')
                  : t('dialogs.renew.applyCurrentTermsDesc')}
              </p>
            </div>

            {renewalMode === 'ApplyCurrentPlanTerms' ? (
              <div className="space-y-1.5">
                <Label>{t('dialogs.renew.cycleLabel')}</Label>
                <Select
                  value={billingCycle}
                  onValueChange={(v) => v && setBillingCycle(v)}
                >
                  <SelectTrigger>
                    <SelectValue>{t(`cycles.${billingCycle}`)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem
                      value="Monthly"
                      disabled={!activePrices.some((p) => normalizeBillingCycle(p.billingCycle) === 'Monthly')}
                    >
                      {t('cycles.Monthly')}
                    </SelectItem>
                    <SelectItem
                      value="Yearly"
                      disabled={!activePrices.some((p) => normalizeBillingCycle(p.billingCycle) === 'Yearly')}
                    >
                      {t('cycles.Yearly')}
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>
            ) : (
              <p className="text-xs text-muted-foreground">
                {t('dialogs.renew.cycleLockedNote')}
              </p>
            )}

            <div className="grid grid-cols-2 gap-3 rounded-lg border border-border/70 bg-muted/30 p-3 text-sm">
              <div>
                <div className="text-xs font-medium text-muted-foreground">
                  {t('dialogs.renew.currentTerms')}
                </div>
                <div className="mt-1 font-semibold tabular-nums">
                  {new Intl.NumberFormat(i18n.language).format(target.agreedPrice)}{' '}
                  {target.currency} / {t(`cycles.${normalizeBillingCycle(target.billingCycle) ?? 'Monthly'}`)}
                </div>
              </div>
              <div>
                <div className="text-xs font-medium text-muted-foreground">
                  {t('dialogs.renew.proposedTerms')}
                </div>
                <div className="mt-1 font-semibold tabular-nums">
                  {renewalMode === 'KeepExistingTerms' ? (
                    <>
                      {new Intl.NumberFormat(i18n.language).format(target.agreedPrice)}{' '}
                      {target.currency} / {t(`cycles.${normalizeBillingCycle(target.billingCycle) ?? 'Monthly'}`)}
                    </>
                  ) : selectedCurrentPrice ? (
                    <>
                      {new Intl.NumberFormat(i18n.language).format(selectedCurrentPrice.amount)}{' '}
                      {selectedCurrentPrice.currency} / {t(`cycles.${billingCycle}`)}
                    </>
                  ) : (
                    '—'
                  )}
                </div>
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="renew-ext-ref">
                {t('dialogs.renew.externalRefLabel')}
              </Label>
              <Input
                id="renew-ext-ref"
                value={externalPaymentId}
                onChange={(e) => setExternalPaymentId(e.target.value)}
                placeholder={t('dialogs.renew.externalRefPlaceholder')}
              />
            </div>

            <p className="text-xs text-muted-foreground">
              {t('dialogs.renew.noAutoChargeNotice')}
            </p>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={renewMutation.isPending}
                onClick={() => onOpenChange(false)}
              >
                {t('dialogs.cancelButton')}
              </Button>
              <Button
                type="submit"
                disabled={
                  renewMutation.isPending ||
                  (renewalMode === 'ApplyCurrentPlanTerms' && !selectedCurrentPrice)
                }
              >
                {renewMutation.isPending ? <Spinner /> : null}
                {t('dialogs.renew.submit')}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}
