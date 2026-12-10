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
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import {
  extractTenantErrorMessage,
  useTenants,
} from '#/feature/tenants/hooks/use-tenants'
import type { BillingCycle } from '#/feature/tenants/types/tenant-types'
import { normalizeBillingCycle } from '#/feature/tenants/types/tenant-types'
import { useCreateSubscription } from '../../hooks/use-subscriptions'

interface CreateSubscriptionDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  initialTenantId?: string | null
  initialTenantName?: string | null
}

export function CreateSubscriptionDialog({
  open,
  onOpenChange,
  initialTenantId,
  initialTenantName,
}: CreateSubscriptionDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const createMutation = useCreateSubscription()
  const { data: plansData } = usePlans({ onlyActivated: true, pageSize: 50 })
  const { data: tenantsData } = useTenants(
    { pageSize: 100 },
    open && !initialTenantId,
  )

  const plans = plansData?.items ?? []
  const tenants = (tenantsData?.items ?? []).filter((x) => !x.isDeleted)

  const [tenantId, setTenantId] = React.useState(initialTenantId ?? '')
  const [planId, setPlanId] = React.useState('')
  const [isTrial, setIsTrial] = React.useState(true)
  const [billingCycle, setBillingCycle] = React.useState<BillingCycle>('Monthly')
  const [trialPreset, setTrialPreset] = React.useState<'7' | '14' | '30' | 'custom'>('14')
  const [customTrialDays, setCustomTrialDays] = React.useState('14')

  React.useEffect(() => {
    if (open) {
      setTenantId(initialTenantId ?? '')
      setPlanId('')
      setIsTrial(true)
      setBillingCycle('Monthly')
      setTrialPreset('14')
      setCustomTrialDays('14')
    }
  }, [open, initialTenantId])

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

  const effectiveTrialDays =
    trialPreset === 'custom'
      ? Number.parseInt(customTrialDays, 10) || 14
      : Number.parseInt(trialPreset, 10)

  const selectedTenantName =
    initialTenantName ??
    tenants.find((x) => x.id === tenantId)?.name ??
    ''

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!tenantId || !selectedPlan || !selectedPrice) return

    createMutation.mutate(
      {
        tenantId,
        planId: selectedPlan.id,
        isTrial,
        trialDays: isTrial ? effectiveTrialDays : undefined,
        billingCycle: selectedPrice.billingCycle as BillingCycle,
        planPriceId: selectedPrice.id,
      },
      {
        onSuccess: () => {
          toast.add({ title: t('toasts.created'), type: 'success' })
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
        if (createMutation.isPending && !next) return
        onOpenChange(next)
      }}
    >
      <DialogContent className="sm:max-w-[540px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.create.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.create.description')}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="sub-create-tenant">
              {t('dialogs.create.companyLabel')}
            </Label>
            {initialTenantId ? (
              <Input
                id="sub-create-tenant"
                value={initialTenantName ?? initialTenantId}
                readOnly
                disabled
              />
            ) : (
              <Select value={tenantId} onValueChange={(v) => v && setTenantId(v)}>
                <SelectTrigger id="sub-create-tenant">
                  <SelectValue
                    placeholder={t('dialogs.create.companyPlaceholder')}
                  >
                    {selectedTenantName || undefined}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {tenants.map((item) => (
                    <SelectItem key={item.id} value={item.id}>
                      {item.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </div>

          <div className="space-y-1.5">
            <Label>{t('dialogs.create.typeLabel')}</Label>
            <SegmentedControl
              value={isTrial ? 'trial' : 'active'}
              onValueChange={(v) => setIsTrial(v === 'trial')}
              ariaLabel={t('dialogs.create.typeLabel')}
              className="w-full"
              options={[
                { value: 'trial', label: t('dialogs.create.typeTrial') },
                { value: 'active', label: t('dialogs.create.typeActive') },
              ]}
            />
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="sub-create-plan">
                {t('dialogs.create.planLabel')}
              </Label>
              <Select value={planId} onValueChange={(v) => v && setPlanId(v)}>
                <SelectTrigger id="sub-create-plan">
                  <SelectValue
                    placeholder={t('dialogs.create.planPlaceholder')}
                  >
                    {selectedPlan?.name || undefined}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {plans.map((plan) => (
                    <SelectItem key={plan.id} value={String(plan.id)}>
                      {plan.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="sub-create-cycle">
                {t('dialogs.create.cycleLabel')}
              </Label>
              <Select
                value={billingCycle}
                onValueChange={(v) => v && setBillingCycle(v)}
              >
                <SelectTrigger id="sub-create-cycle">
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

          {isTrial ? (
            <div className="space-y-2">
              <Label>{t('dialogs.create.trialPresetLabel')}</Label>
              <SegmentedControl
                value={trialPreset}
                onValueChange={(v) =>
                  setTrialPreset(v)
                }
                ariaLabel={t('dialogs.create.trialPresetLabel')}
                className="w-full"
                options={[
                  { value: '7', label: t('dialogs.create.trialDays7') },
                  { value: '14', label: t('dialogs.create.trialDays14') },
                  { value: '30', label: t('dialogs.create.trialDays30') },
                  { value: 'custom', label: t('dialogs.create.trialDaysCustom') },
                ]}
              />
              {trialPreset === 'custom' ? (
                <div className="space-y-1.5 pt-1">
                  <Label htmlFor="sub-create-trial-days">
                    {t('dialogs.create.customDaysLabel')}
                  </Label>
                  <Input
                    id="sub-create-trial-days"
                    type="number"
                    min={1}
                    max={365}
                    value={customTrialDays}
                    onChange={(e) => setCustomTrialDays(e.target.value)}
                  />
                </div>
              ) : null}
            </div>
          ) : null}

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
                  {selectedPrice.currency} /{' '}
                  {t(`cycles.${normalizeBillingCycle(selectedPrice.billingCycle) ?? billingCycle}`)}
                </span>
              </div>
              <p className="mt-1 text-xs text-muted-foreground">
                {t('dialogs.create.noPaymentNotice')}
              </p>
            </div>
          ) : null}

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={createMutation.isPending}
              onClick={() => onOpenChange(false)}
            >
              {t('dialogs.cancelButton')}
            </Button>
            <Button
              type="submit"
              disabled={
                !tenantId ||
                !selectedPlan ||
                !selectedPrice ||
                createMutation.isPending
              }
            >
              {createMutation.isPending ? <Spinner /> : null}
              {t('dialogs.create.submit')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
