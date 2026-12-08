import * as React from 'react'
import { useTranslation } from 'react-i18next'
import {
  AlertTriangleIcon,
  ArrowUpDownIcon,
  CalendarIcon,
  CheckIcon,
  CreditCardIcon,
  Loader2Icon,
  RefreshCwIcon,
  SparklesIcon,
  XCircleIcon,
} from 'lucide-react'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { cn } from '@/lib/utils'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import type { Plan } from '#/feature/plans/plans-types'
import {
  useCancelTenantSubscription,
  useChangeTenantPlan,
  useRenewTenantSubscription,
} from '../../hooks/use-tenants'
import type {
  BillingCycle,
  TenantSubscription,
} from '../../types/tenant-types'
import { formatDate, formatPriceCycleUnit } from './tenant-detail-helpers'

type ActionTab = 'change-plan' | 'renew' | 'cancel'

export interface ManageSubscriptionDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  tenant: {
    id: string
    name: string
  } | null
  currentSubscription?: TenantSubscription | null
  initialTab?: ActionTab
}

export function ManageSubscriptionDialog({
  open,
  onOpenChange,
  tenant,
  currentSubscription,
  initialTab = 'change-plan',
}: ManageSubscriptionDialogProps) {
  const { t, i18n } = useTranslation('common')
  const isArabic = i18n.language === 'ar'
  const dateLocale = isArabic ? 'ar-EG' : 'en-US'

  const [activeTab, setActiveTab] = React.useState<ActionTab>(initialTab)

  // Reset tab when dialog opens
  React.useEffect(() => {
    if (open) {
      setActiveTab(initialTab)
    }
  }, [open, initialTab])

  // Plans data
  const { data: plansData, isLoading: isLoadingPlans } = usePlans()
  const activePlans: Plan[] = React.useMemo(() => {
    if (!plansData) return []
    return plansData.items.filter((p) => p.isActive)
  }, [plansData])

  // Form states: Change Plan
  const [selectedPlanId, setSelectedPlanId] = React.useState<number | null>(null)
  const [changeCycle, setChangeCycle] = React.useState<'default' | 'Monthly' | 'Yearly' | 'custom'>('default')
  const [changeCustomDays] = React.useState<number>(30)

  // Form states: Renew
  const [renewCycle, setRenewCycle] = React.useState<'default' | 'Monthly' | 'Yearly' | 'custom'>('default')
  const [renewCustomDays] = React.useState<number>(30)

  // Form states: Cancel
  const [cancelReason, setCancelReason] = React.useState('')

  // Sync initial selected plan when dialog opens
  React.useEffect(() => {
    if (open) {
      if (currentSubscription?.planId) {
        setSelectedPlanId(currentSubscription.planId)
      } else if (activePlans.length > 0) {
        setSelectedPlanId(activePlans[0].id)
      } else {
        setSelectedPlanId(null)
      }
    }
  }, [open, currentSubscription?.planId])

  // If plans finished loading after dialog was already opened
  React.useEffect(() => {
    if (open && selectedPlanId === null && activePlans.length > 0) {
      setSelectedPlanId(currentSubscription?.planId ?? activePlans[0].id)
    }
  }, [open, selectedPlanId, activePlans, currentSubscription?.planId])

  // Mutations
  const changePlanMutation = useChangeTenantPlan()
  const renewMutation = useRenewTenantSubscription()
  const cancelMutation = useCancelTenantSubscription()

  const isSubmitting =
    changePlanMutation.isPending ||
    renewMutation.isPending ||
    cancelMutation.isPending

  if (!tenant) return null

  const getRenewPreviewDate = (): string | null => {
    if (!currentSubscription?.endDate) return null
    const now = new Date()
    const currentEnd = new Date(currentSubscription.endDate)
    const baseDate = currentEnd > now ? currentEnd : now
    const result = new Date(baseDate.getTime())

    const isDefaultYearly =
      currentSubscription.billingCycle === 'Yearly' ||
      currentSubscription.billingCycle === 'Annually' ||
      currentSubscription.billingCycle === 2

    if (
      renewCycle === 'Yearly' ||
      (renewCycle === 'default' && isDefaultYearly)
    ) {
      result.setFullYear(result.getFullYear() + 1)
    } else if (renewCycle === 'custom') {
      result.setDate(result.getDate() + (renewCustomDays || 30))
    } else {
      result.setMonth(result.getMonth() + 1)
    }
    return result.toISOString()
  }

  const renewPreviewDate =
    activeTab === 'renew' ? getRenewPreviewDate() : null

  // Submit Handlers
  const handleChangePlan = () => {
    if (!selectedPlanId) return

    let cycleValue: BillingCycle | undefined
    let daysValue: number | undefined

    if (changeCycle === 'Monthly') cycleValue = 'Monthly'
    else if (changeCycle === 'Yearly') cycleValue = 'Yearly'
    else if (changeCycle === 'custom') daysValue = changeCustomDays

    changePlanMutation.mutate(
      {
        id: tenant.id,
        payload: {
          newPlanId: selectedPlanId,
          billingCycle: cycleValue,
          customDays: daysValue,
        },
      },
      {
        onSuccess: () => onOpenChange(false),
      },
    )
  }

  const handleRenew = () => {
    let cycleValue: BillingCycle | undefined
    let daysValue: number | undefined

    if (renewCycle === 'Monthly') cycleValue = 'Monthly'
    else if (renewCycle === 'Yearly') cycleValue = 'Yearly'
    else if (renewCycle === 'custom') daysValue = renewCustomDays

    renewMutation.mutate(
      {
        id: tenant.id,
        payload: {
          billingCycle: cycleValue,
          customDays: daysValue,
        },
      },
      {
        onSuccess: () => onOpenChange(false),
      },
    )
  }

  const handleCancel = () => {
    cancelMutation.mutate(
      {
        id: tenant.id,
        payload: {
          reason: cancelReason.trim() || undefined,
        },
      },
      {
        onSuccess: () => onOpenChange(false),
      },
    )
  }

  const isSamePlan = currentSubscription?.planId === selectedPlanId

  return (
    <Dialog open={open} onOpenChange={(val) => !isSubmitting && onOpenChange(val)}>
      <DialogContent className="sm:max-w-xl max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <div className="flex items-center gap-2">
            <CreditCardIcon className="size-5 text-primary shrink-0" />
            <DialogTitle className="text-base font-semibold">
              {isArabic ? `إدارة اشتراك ${tenant.name}` : `Manage Subscription: ${tenant.name}`}
            </DialogTitle>
          </div>
          <DialogDescription className="text-xs text-muted-foreground">
            {isArabic
              ? 'تغيير الباقة، تجديد الاشتراك، أو إدارة دورة الفوترة.'
              : 'Upgrade or downgrade plan, renew subscription, or manage contract status.'}
          </DialogDescription>
        </DialogHeader>

        {/* Subtle Underline Tabs Navigation */}
        <div
          role="tablist"
          aria-label={isArabic ? 'خيارات إدارة الاشتراك' : 'Subscription management actions'}
          className="flex items-center gap-6 border-b border-border/60 text-xs font-medium px-1 -mt-1"
        >
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'change-plan'}
            onClick={() => setActiveTab('change-plan')}
            disabled={isSubmitting}
            className={cn(
              'group flex items-center gap-1.5 pb-2.5 pt-1 transition-all cursor-pointer relative text-xs',
              activeTab === 'change-plan'
                ? 'text-primary font-semibold after:absolute after:bottom-0 after:inset-x-0 after:h-0.5 after:bg-primary after:rounded-full'
                : 'text-muted-foreground hover:text-foreground',
            )}
          >
            <ArrowUpDownIcon
              className={cn(
                'size-3.5 transition-colors',
                activeTab === 'change-plan'
                  ? 'text-primary'
                  : 'text-muted-foreground group-hover:text-foreground',
              )}
            />
            <span>{isArabic ? 'تغيير الباقة' : 'Change Plan'}</span>
          </button>

          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'renew'}
            onClick={() => setActiveTab('renew')}
            disabled={isSubmitting}
            className={cn(
              'group flex items-center gap-1.5 pb-2.5 pt-1 transition-all cursor-pointer relative text-xs',
              activeTab === 'renew'
                ? 'text-emerald-600 dark:text-emerald-400 font-semibold after:absolute after:bottom-0 after:inset-x-0 after:h-0.5 after:bg-emerald-600 after:rounded-full'
                : 'text-muted-foreground hover:text-foreground',
            )}
          >
            <RefreshCwIcon
              className={cn(
                'size-3.5 transition-colors',
                activeTab === 'renew'
                  ? 'text-emerald-600 dark:text-emerald-400'
                  : 'text-muted-foreground group-hover:text-foreground',
              )}
            />
            <span>{isArabic ? 'تجديد الاشتراك' : 'Renew'}</span>
          </button>

          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'cancel'}
            onClick={() => setActiveTab('cancel')}
            disabled={isSubmitting}
            className={cn(
              'group flex items-center gap-1.5 pb-2.5 pt-1 transition-all cursor-pointer relative text-xs',
              activeTab === 'cancel'
                ? 'text-rose-600 dark:text-rose-400 font-semibold after:absolute after:bottom-0 after:inset-x-0 after:h-0.5 after:bg-rose-600 after:rounded-full'
                : 'text-muted-foreground hover:text-rose-600',
            )}
          >
            <XCircleIcon
              className={cn(
                'size-3.5 transition-colors',
                activeTab === 'cancel'
                  ? 'text-rose-600 dark:text-rose-400'
                  : 'text-muted-foreground group-hover:text-rose-600',
              )}
            />
            <span>{isArabic ? 'إلغاء الاشتراك' : 'Cancel'}</span>
          </button>
        </div>

        {/* Current Subscription Quick Summary Banner */}
        {currentSubscription && (
          <div className="flex items-center justify-between p-3 rounded-lg bg-muted/40 border text-xs">
            <div className="space-y-0.5">
              <span className="text-muted-foreground text-[11px] block">
                {isArabic ? 'الاشتراك الحالي:' : 'Current Plan:'}
              </span>
              <span className="font-semibold text-foreground">
                {currentSubscription.planName}
              </span>
            </div>
            <div className="text-end">
              <span className="text-muted-foreground text-[11px] block">
                {isArabic ? 'تاريخ الانتهاء:' : 'Expires:'}
              </span>
              <span className="font-mono text-foreground font-medium">
                {formatDate(currentSubscription.endDate, dateLocale)}
              </span>
            </div>
          </div>
        )}

        {/* TAB 1: Change Plan */}
        {activeTab === 'change-plan' && (
          <div className="space-y-4 pt-1">
            <div className="space-y-2">
              <Label className="text-xs font-medium">
                {isArabic ? 'اختر الباقة الجديدة' : 'Select Target Plan'}
              </Label>
              {isLoadingPlans ? (
                <div className="flex items-center justify-center p-6 text-muted-foreground text-xs gap-2">
                  <Loader2Icon className="size-4 animate-spin" />
                  <span>{isArabic ? 'جاري تحميل الباقات...' : 'Loading plans...'}</span>
                </div>
              ) : activePlans.length === 0 ? (
                <div className="p-4 text-center text-xs text-muted-foreground border rounded-xl bg-muted/20">
                  {isArabic ? 'لا توجد باقات مفعلة حالياً.' : 'No active plans available.'}
                </div>
              ) : (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5 max-h-56 overflow-y-auto p-0.5">
                  {activePlans.map((plan) => {
                    const isSelected = selectedPlanId === plan.id
                    const isCurrent = currentSubscription?.planId === plan.id

                    return (
                      <div
                        key={plan.id}
                        role="button"
                        tabIndex={0}
                        onClick={() => setSelectedPlanId(plan.id)}
                        onKeyDown={(e) => {
                          if (e.key === 'Enter' || e.key === ' ') {
                            e.preventDefault()
                            setSelectedPlanId(plan.id)
                          }
                        }}
                        className={cn(
                          'relative flex flex-col justify-between p-3 rounded-xl border transition-all cursor-pointer text-xs select-none outline-none focus-visible:ring-2 focus-visible:ring-primary',
                          isSelected
                            ? 'border-primary ring-2 ring-primary/20 bg-primary/5'
                            : 'border-border/70 hover:border-border hover:bg-muted/30',
                        )}
                      >
                        <div className="flex items-start justify-between gap-1 mb-1.5">
                          <span
                            dir="auto"
                            className="font-semibold text-foreground text-sm"
                          >
                            {plan.name}
                          </span>
                          <div className="flex items-center gap-1 shrink-0">
                            {isCurrent && (
                              <span className="text-[10px] px-1.5 py-0.5 rounded-sm bg-muted text-muted-foreground border">
                                {isArabic ? 'الحالية' : 'Current'}
                              </span>
                            )}
                            {isSelected && (
                              <div className="flex size-4 items-center justify-center rounded-full bg-primary text-primary-foreground">
                                <CheckIcon className="size-2.5" />
                              </div>
                            )}
                          </div>
                        </div>

                        {plan.description && (
                          <p
                            dir="auto"
                            className="text-[11px] text-muted-foreground line-clamp-2 mb-2"
                          >
                            {plan.description}
                          </p>
                        )}

                        <div className="flex items-baseline justify-between pt-1 border-t text-[11px] gap-2">
                          <span className="text-muted-foreground">
                            {(() => {
                              const maxB = plan.limits.maxBranches
                              const maxS = plan.limits.maxServices
                              const bLabel =
                                maxB === null
                                  ? isArabic
                                    ? 'فروع غير محدودة'
                                    : 'Unlimited branches'
                                  : isArabic
                                    ? `${maxB} فروع`
                                    : `${maxB} ${maxB === 1 ? 'branch' : 'branches'}`
                              const sLabel =
                                maxS === null
                                  ? isArabic
                                    ? 'خدمات غير محدودة'
                                    : 'Unlimited services'
                                  : isArabic
                                    ? `${maxS} خدمات`
                                    : `${maxS} ${maxS === 1 ? 'service' : 'services'}`
                              return `${bLabel} • ${sLabel}`
                            })()}
                          </span>
                          <span className="font-bold text-foreground tabular-nums shrink-0">
                            {plan.monthlyPrice !== null
                              ? `${plan.monthlyPrice.toLocaleString()} ${formatPriceCycleUnit('Monthly', isArabic)}`
                              : plan.yearlyPrice !== null
                                ? `${plan.yearlyPrice.toLocaleString()} ${formatPriceCycleUnit('Yearly', isArabic)}`
                                : isArabic
                                  ? 'مجاني'
                                  : 'Free'}
                          </span>
                        </div>
                      </div>
                    )
                  })}
                </div>
              )}
            </div>

            {/* Billing Cycle Selection */}
            <div className="space-y-2">
              <Label className="text-xs font-medium">
                {isArabic ? 'دورة الفوترة للباقة الجديدة' : 'Billing Cycle'}
              </Label>
              <div className="grid grid-cols-3 gap-2 text-xs">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setChangeCycle('default')}
                  className={cn(
                    'text-xs h-8 cursor-pointer transition-all',
                    changeCycle === 'default'
                      ? 'bg-primary/10 text-primary border-primary/30 font-semibold shadow-2xs'
                      : 'text-muted-foreground hover:text-foreground',
                  )}
                >
                  {isArabic ? 'حسب الباقة' : 'Plan Default'}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setChangeCycle('Monthly')}
                  className={cn(
                    'text-xs h-8 cursor-pointer transition-all',
                    changeCycle === 'Monthly'
                      ? 'bg-primary/10 text-primary border-primary/30 font-semibold shadow-2xs'
                      : 'text-muted-foreground hover:text-foreground',
                  )}
                >
                  {isArabic ? 'شهري' : 'Monthly'}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setChangeCycle('Yearly')}
                  className={cn(
                    'text-xs h-8 cursor-pointer transition-all',
                    changeCycle === 'Yearly'
                      ? 'bg-primary/10 text-primary border-primary/30 font-semibold shadow-2xs'
                      : 'text-muted-foreground hover:text-foreground',
                  )}
                >
                  {isArabic ? 'سنوي' : 'Yearly'}
                </Button>
              </div>
            </div>

            <DialogFooter className="pt-2">
              <Button
                variant="outline"
                size="sm"
                onClick={() => onOpenChange(false)}
                disabled={isSubmitting}
                className="text-xs cursor-pointer"
              >
                {t('tenantDetails.actions.close')}
              </Button>
              <Button
                variant="default"
                size="sm"
                onClick={handleChangePlan}
                disabled={isSubmitting || !selectedPlanId || isSamePlan}
                className="text-xs gap-1.5 cursor-pointer"
              >
                {changePlanMutation.isPending && (
                  <Loader2Icon className="size-3.5 animate-spin" />
                )}
                <span>
                  {isSamePlan
                    ? isArabic
                      ? 'الباقة محددة حالياً'
                      : 'Already on this plan'
                    : isArabic
                    ? 'تأكيد تغيير الباقة'
                    : 'Confirm Plan Change'}
                </span>
              </Button>
            </DialogFooter>
          </div>
        )}

        {/* TAB 2: Renew Subscription */}
        {activeTab === 'renew' && (
          <div className="space-y-4 pt-1">
            <div className="rounded-lg bg-emerald-50 dark:bg-emerald-950/30 p-3 border border-emerald-200/60 text-emerald-800 dark:text-emerald-300 text-xs space-y-1">
              <div className="flex items-center gap-1.5 font-semibold">
                <SparklesIcon className="size-4 text-emerald-600 dark:text-emerald-400 shrink-0" />
                <span>{isArabic ? 'تمديد عادل للاشتراك' : 'Fair Renewal Policy'}</span>
              </div>
              <p className="text-[11px] leading-relaxed text-emerald-700/90 dark:text-emerald-400/90">
                {isArabic
                  ? 'إذا كان الاشتراك لا يزال سارياً، سيتم احتساب التجديد انطلاقاً من تاريخ الانتهاء الحالي دون فقدان أي يوم مدفوع.'
                  : 'If the subscription is still active, the new period extends from the current expiration date without losing remaining days.'}
              </p>
            </div>

            {/* Renewal Period Selection */}
            <div className="space-y-2">
              <Label className="text-xs font-medium">
                {isArabic ? 'مدة التجديد' : 'Renewal Duration'}
              </Label>
              <div className="grid grid-cols-3 gap-2 text-xs">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setRenewCycle('default')}
                  className={cn(
                    'text-xs h-8 cursor-pointer transition-all',
                    renewCycle === 'default'
                      ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border-emerald-500/30 font-semibold shadow-2xs'
                      : 'text-muted-foreground hover:text-foreground',
                  )}
                >
                  {isArabic ? 'دورة الباقة' : 'Plan Cycle'}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setRenewCycle('Monthly')}
                  className={cn(
                    'text-xs h-8 cursor-pointer transition-all',
                    renewCycle === 'Monthly'
                      ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border-emerald-500/30 font-semibold shadow-2xs'
                      : 'text-muted-foreground hover:text-foreground',
                  )}
                >
                  {isArabic ? '+ شهر' : '+ 1 Month'}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setRenewCycle('Yearly')}
                  className={cn(
                    'text-xs h-8 cursor-pointer transition-all',
                    renewCycle === 'Yearly'
                      ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border-emerald-500/30 font-semibold shadow-2xs'
                      : 'text-muted-foreground hover:text-foreground',
                  )}
                >
                  {isArabic ? '+ سنة' : '+ 1 Year'}
                </Button>
              </div>
            </div>

            {/* Live New Expiration Preview */}
            {renewPreviewDate && (
              <div className="flex items-center justify-between rounded-lg bg-muted/40 border border-border/60 px-3 py-2 text-xs">
                <span className="inline-flex items-center gap-1.5 text-muted-foreground">
                  <CalendarIcon className="size-3.5 text-emerald-600 dark:text-emerald-400" />
                  <span>
                    {isArabic ? 'تاريخ الانتهاء الجديد المتوقع:' : 'New Expiration Date:'}
                  </span>
                </span>
                <span className="font-mono font-semibold text-emerald-700 dark:text-emerald-400">
                  {formatDate(renewPreviewDate, dateLocale)}
                </span>
              </div>
            )}

            <DialogFooter className="pt-2">
              <Button
                variant="outline"
                size="sm"
                onClick={() => onOpenChange(false)}
                disabled={isSubmitting}
                className="text-xs cursor-pointer"
              >
                {t('tenantDetails.actions.close')}
              </Button>
              <Button
                variant="default"
                size="sm"
                onClick={handleRenew}
                disabled={isSubmitting}
                className="text-xs gap-1.5 cursor-pointer bg-emerald-600 hover:bg-emerald-700 text-white"
              >
                {renewMutation.isPending ? (
                  <Loader2Icon className="size-3.5 animate-spin" />
                ) : (
                  <RefreshCwIcon className="size-3.5" />
                )}
                <span>{isArabic ? 'تأكيد تجديد الاشتراك' : 'Confirm Renewal'}</span>
              </Button>
            </DialogFooter>
          </div>
        )}

        {/* TAB 3: Cancel Subscription */}
        {activeTab === 'cancel' && (
          <div className="space-y-4 pt-1">
            <div className="rounded-lg bg-rose-50 dark:bg-rose-950/30 p-3.5 border border-rose-200/60 text-rose-800 dark:text-rose-300 text-xs space-y-1.5">
              <div className="flex items-center gap-1.5 font-semibold text-rose-700 dark:text-rose-400">
                <AlertTriangleIcon className="size-4 shrink-0" />
                <span>{isArabic ? 'تحذير بشأن إلغاء الاشتراك' : 'Subscription Cancellation Warning'}</span>
              </div>
              <p className="text-[11px] leading-relaxed text-rose-700/90 dark:text-rose-400/90">
                {isArabic
                  ? 'سيتم إلغاء الاشتراك الحالي فوراً وإيقاف التجديد التلقائي. لن تتمكن المنشأة من حجز مواعيد جديدة إذا لم يتم تفعيل باقة بديلة.'
                  : 'The current subscription will be canceled immediately and auto-renewal disabled. The organization will lose active operational status unless reactivated.'}
              </p>
            </div>

            {/* Optional Reason Input */}
            <div className="space-y-1.5">
              <Label htmlFor="cancel-reason" className="text-xs font-medium">
                {isArabic ? 'سبب الإلغاء (اختياري)' : 'Reason for Cancellation (Optional)'}
              </Label>
              <Input
                id="cancel-reason"
                dir="auto"
                placeholder={isArabic ? 'مثال: طلب العميل إنهاء التعاقد...' : 'e.g. Customer requested contract termination...'}
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
                className="text-xs h-8"
              />
            </div>

            <DialogFooter className="pt-2">
              <Button
                variant="outline"
                size="sm"
                onClick={() => onOpenChange(false)}
                disabled={isSubmitting}
                className="text-xs cursor-pointer"
              >
                {t('tenantDetails.actions.close')}
              </Button>
              <Button
                variant="destructive"
                size="sm"
                onClick={handleCancel}
                disabled={isSubmitting}
                className="text-xs gap-1.5 cursor-pointer"
              >
                {cancelMutation.isPending ? (
                  <Loader2Icon className="size-3.5 animate-spin" />
                ) : (
                  <XCircleIcon className="size-3.5" />
                )}
                <span>{isArabic ? 'تأكيد إلغاء الاشتراك' : 'Confirm Cancellation'}</span>
              </Button>
            </DialogFooter>
          </div>
        )}
      </DialogContent>
    </Dialog>
  )
}
