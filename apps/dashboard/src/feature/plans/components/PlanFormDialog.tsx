import * as React from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import type { AxiosError } from 'axios'
import {
  AlertCircleIcon,
  Building2Icon,
  CheckCircle2Icon,
  CreditCardIcon,
  InfoIcon,
  LayersIcon,
  LockIcon,
  SlidersHorizontalIcon,
  SparklesIcon,
  UserCheckIcon,
} from 'lucide-react'
import { Controller, useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
import { Badge } from '#/components/ui/badge'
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
import { Field, FieldError, FieldLabel } from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { useCreatePlan, useUpdatePlan } from '../hooks/use-plans'
import { createPlanFormSchema  } from '../plans-schema'
import type {PlanFormValues} from '../plans-schema';
import { BillingCycle   } from '../plans-types'
import type {Plan, PlanLimits} from '../plans-types';

interface PlanFormDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  plan: Plan | null
}

type LimitKey = keyof PlanLimits

const LIMIT_GROUPS: Array<{
  titleKey: string
  fields: Array<{ key: LimitKey; labelKey: string; hintKey: string }>
}> = [
  {
    titleKey: 'limitsSection.locationsAndTeam',
    fields: [
      {
        key: 'maxBranches',
        labelKey: 'form.maxBranches',
        hintKey: 'limitsHints.maxBranches',
      },
      {
        key: 'maxStaff',
        labelKey: 'form.maxStaff',
        hintKey: 'limitsHints.maxStaff',
      },
      {
        key: 'maxStaffPerBranch',
        labelKey: 'form.maxStaffPerBranch',
        hintKey: 'limitsHints.maxStaffPerBranch',
      },
    ],
  },
  {
    titleKey: 'limitsSection.catalogAndCounters',
    fields: [
      {
        key: 'maxServices',
        labelKey: 'form.maxServices',
        hintKey: 'limitsHints.maxServices',
      },
      {
        key: 'maxServicesPerBranch',
        labelKey: 'form.maxServicesPerBranch',
        hintKey: 'limitsHints.maxServicesPerBranch',
      },
      {
        key: 'maxCounters',
        labelKey: 'form.maxCounters',
        hintKey: 'limitsHints.maxCounters',
      },
      {
        key: 'maxCountersPerBranch',
        labelKey: 'form.maxCountersPerBranch',
        hintKey: 'limitsHints.maxCountersPerBranch',
      },
    ],
  },
  {
    titleKey: 'limitsSection.monthlyVolume',
    fields: [
      {
        key: 'maxMonthlyTickets',
        labelKey: 'form.maxMonthlyTickets',
        hintKey: 'limitsHints.maxMonthlyTickets',
      },
      {
        key: 'maxMonthlyAppointments',
        labelKey: 'form.maxMonthlyAppointments',
        hintKey: 'limitsHints.maxMonthlyAppointments',
      },
    ],
  },
]

function getDefaultValues(
  plan: Plan | null,
  canActivate: boolean,
): PlanFormValues {
  if (!plan) {
    return {
      name: '',
      description: '',
      isActive: canActivate,
      monthlyEnabled: true,
      monthlyPrice: 0,
      yearlyEnabled: false,
      yearlyPrice: 0,
      maxBranches: 1,
      maxStaff: 5,
      maxStaffPerBranch: 5,
      maxServices: 5,
      maxServicesPerBranch: 5,
      maxCounters: 2,
      maxCountersPerBranch: 2,
      maxMonthlyTickets: 500,
      maxMonthlyAppointments: 200,
    }
  }

  const monthly = plan.prices.find(
    (p) =>
      p.billingCycle === BillingCycle.Monthly ||
      String(p.billingCycle).toLowerCase() === 'monthly',
  )
  const yearly = plan.prices.find(
    (p) =>
      p.billingCycle === BillingCycle.Yearly ||
      String(p.billingCycle).toLowerCase() === 'yearly',
  )

  return {
    name: plan.name,
    description: plan.description ?? '',
    isActive: plan.isActive,
    monthlyEnabled: Boolean(monthly?.isActive),
    monthlyPrice: monthly?.amount ?? 0,
    yearlyEnabled: Boolean(yearly?.isActive),
    yearlyPrice: yearly?.amount ?? 0,
    maxBranches: plan.limits.maxBranches,
    maxStaff: plan.limits.maxStaff,
    maxStaffPerBranch: plan.limits.maxStaffPerBranch,
    maxServices: plan.limits.maxServices,
    maxServicesPerBranch: plan.limits.maxServicesPerBranch,
    maxCounters: plan.limits.maxCounters,
    maxCountersPerBranch: plan.limits.maxCountersPerBranch,
    maxMonthlyTickets: plan.limits.maxMonthlyTickets,
    maxMonthlyAppointments: plan.limits.maxMonthlyAppointments,
  }
}

export function PlanFormDialog({
  open,
  onOpenChange,
  plan,
}: PlanFormDialogProps) {
  const { t } = useTranslation('plans')
  const isEdit = Boolean(plan)

  const canActivate = useHasPlatformPermission('Platform.Plans.Activate')
  const canManagePricing = useHasPlatformPermission(
    'Platform.Plans.ManagePricing',
  )
  const canManageLimits = useHasPlatformPermission(
    'Platform.Plans.ManageLimits',
  )

  const createPlan = useCreatePlan()
  const updatePlan = useUpdatePlan()

  const [serverError, setServerError] = React.useState<string | null>(null)
  const [confirmDiscardOpen, setConfirmDiscardOpen] = React.useState(false)

  const lastFiniteLimitsRef = React.useRef<Record<LimitKey, number>>({
    maxBranches: 1,
    maxStaff: 5,
    maxStaffPerBranch: 5,
    maxServices: 5,
    maxServicesPerBranch: 5,
    maxCounters: 2,
    maxCountersPerBranch: 2,
    maxMonthlyTickets: 500,
    maxMonthlyAppointments: 200,
  })

  const resolver = React.useMemo(
    () => zodResolver(createPlanFormSchema(t)),
    [t],
  )

  const form = useForm<PlanFormValues>({
    resolver,
    defaultValues: getDefaultValues(plan, canActivate),
    mode: 'onBlur',
  })

  React.useEffect(() => {
    if (open) {
      setServerError(null)
      setConfirmDiscardOpen(false)
      const defaults = getDefaultValues(plan, canActivate)
      form.reset(defaults)
      for (const group of LIMIT_GROUPS) {
        for (const f of group.fields) {
          const val = defaults[f.key]
          if (typeof val === 'number') {
            lastFiniteLimitsRef.current[f.key] = val
          }
        }
      }
    }
  }, [open, plan, canActivate, form])

  const { isDirty } = form.formState
  const isSubmitting = createPlan.isPending || updatePlan.isPending

  const watchedName = form.watch('name')
  const watchedDescription = form.watch('description')
  const watchedIsActive = form.watch('isActive')
  const watchedMonthlyEnabled = form.watch('monthlyEnabled')
  const watchedMonthlyPrice = form.watch('monthlyPrice')
  const watchedYearlyEnabled = form.watch('yearlyEnabled')
  const watchedYearlyPrice = form.watch('yearlyPrice')
  const watchedMaxBranches = form.watch('maxBranches')
  const watchedMaxStaff = form.watch('maxStaff')
  const watchedMaxServices = form.watch('maxServices')
  const watchedMaxMonthlyTickets = form.watch('maxMonthlyTickets')

  const monthlyEquivalent =
    watchedYearlyEnabled &&
    watchedYearlyPrice !== null &&
    watchedYearlyPrice > 0
      ? (watchedYearlyPrice / 12).toLocaleString(undefined, {
          minimumFractionDigits: 2,
          maximumFractionDigits: 2,
        })
      : null

  const annualSavingsPercent =
    watchedMonthlyEnabled &&
    watchedYearlyEnabled &&
    watchedMonthlyPrice !== null &&
    watchedYearlyPrice !== null &&
    watchedMonthlyPrice > 0
      ? (() => {
          const pct =
            (1 - watchedYearlyPrice / (watchedMonthlyPrice * 12)) * 100
          return pct > 0 ? Math.round(pct) : null
        })()
      : null

  const errors = form.formState.errors
  const hasLimitsErrors = Boolean(
    errors.maxBranches ||
      errors.maxStaff ||
      errors.maxStaffPerBranch ||
      errors.maxServices ||
      errors.maxServicesPerBranch ||
      errors.maxCounters ||
      errors.maxCountersPerBranch ||
      errors.maxMonthlyTickets ||
      errors.maxMonthlyAppointments,
  )

  const handleSubmit = async (values: PlanFormValues) => {
    setServerError(null)

    const pricesPayload = [
      ...(values.monthlyEnabled ||
      (plan?.prices.some(
        (p) =>
          p.billingCycle === BillingCycle.Monthly ||
          String(p.billingCycle).toLowerCase() === 'monthly',
      ) ??
        false)
        ? [
            {
              billingCycle: BillingCycle.Monthly,
              amount: Number(values.monthlyPrice ?? 0),
              currency: plan?.currency ?? 'EGP',
              isActive: values.monthlyEnabled,
            },
          ]
        : []),
      ...(values.yearlyEnabled ||
      (plan?.prices.some(
        (p) =>
          p.billingCycle === BillingCycle.Yearly ||
          String(p.billingCycle).toLowerCase() === 'yearly',
      ) ??
        false)
        ? [
            {
              billingCycle: BillingCycle.Yearly,
              amount: Number(values.yearlyPrice ?? 0),
              currency: plan?.currency ?? 'EGP',
              isActive: values.yearlyEnabled,
            },
          ]
        : []),
    ]

    const limitsPayload: PlanLimits = {
      maxBranches: values.maxBranches,
      maxStaff: values.maxStaff,
      maxStaffPerBranch: values.maxStaffPerBranch,
      maxServices: values.maxServices,
      maxServicesPerBranch: values.maxServicesPerBranch,
      maxCounters: values.maxCounters,
      maxCountersPerBranch: values.maxCountersPerBranch,
      maxMonthlyTickets: values.maxMonthlyTickets,
      maxMonthlyAppointments: values.maxMonthlyAppointments,
    }

    try {
      if (isEdit && plan) {
        await updatePlan.mutateAsync({
          id: plan.id,
          data: {
            name: values.name.trim(),
            description: values.description?.trim() || undefined,
            prices: canManagePricing ? pricesPayload : undefined,
            limits: canManageLimits ? limitsPayload : undefined,
            concurrencyStamp: plan.concurrencyStamp,
          },
        })
      } else {
        await createPlan.mutateAsync({
          name: values.name.trim(),
          description: values.description?.trim() || undefined,
          isActive: canActivate ? values.isActive : false,
          prices: pricesPayload,
          limits: limitsPayload,
        })
      }
      onOpenChange(false)
    } catch (err) {
      const axErr = err as AxiosError<{ message?: string; errors?: string[] }>
      setServerError(
        axErr.response?.data.errors?.[0] ??
          axErr.response?.data.message ??
          t('form.saveError'),
      )
    }
  }

  const handleRequestClose = (nextOpen: boolean) => {
    if (nextOpen) {
      onOpenChange(true)
      return
    }
    if (isSubmitting) return
    if (isDirty) {
      setConfirmDiscardOpen(true)
    } else {
      onOpenChange(false)
    }
  }

  const formatPreviewPrice = (enabled: boolean, price: number | null) => {
    if (!enabled) return '—'
    const numeric = Number(price ?? 0)
    if (numeric === 0) return t('free')
    return `${numeric.toLocaleString()} ${t('egp')}`
  }

  const formatPreviewLimit = (value: number | null) =>
    value === null ? t('unlimited') : value.toLocaleString()

  const previewIsActive = isEdit ? Boolean(plan?.isActive) : canActivate && watchedIsActive
  const hasAnyBilling = watchedMonthlyEnabled || watchedYearlyEnabled
  const hasValidName = Boolean(watchedName.trim())

  return (
    <>
      <Dialog open={open} onOpenChange={handleRequestClose}>
        <DialogContent className="flex h-[min(700px,90vh)] max-w-[calc(100%-2rem)] flex-col gap-0 overflow-hidden p-0 sm:max-w-[980px]">
          <DialogHeader className="shrink-0 border-b border-border px-6 py-4">
            <div className="flex flex-wrap items-center gap-2.5 pe-8">
              <DialogTitle>
                {isEdit && plan
                  ? t('form.titleEdit', { name: plan.name })
                  : t('form.titleCreate')}
              </DialogTitle>
              <Badge variant={previewIsActive ? 'success' : 'muted'}>
                {previewIsActive ? t('active') : t('inactive')}
              </Badge>
            </div>
            <DialogDescription>{t('form.subtitle')}</DialogDescription>
          </DialogHeader>

          <form
            onSubmit={form.handleSubmit(handleSubmit)}
            className="flex min-h-0 flex-1 flex-col"
            noValidate
          >
            <div className="grid min-h-0 flex-1 grid-cols-1 lg:grid-cols-[minmax(0,1fr)_320px]">
              {/* Left / Start: Continuous Scrollable Studio Form */}
              <div className="min-h-0 overflow-y-auto px-6 py-5 space-y-6">
                {serverError && (
                  <div
                    role="alert"
                    className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/10 px-3 py-2.5 text-xs text-destructive"
                  >
                    <AlertCircleIcon className="mt-0.5 size-4 shrink-0" />
                    <span>{serverError}</span>
                  </div>
                )}

                {/* Section 1: Identity & Status */}
                <section aria-label={t('tabs.general')} className="space-y-4">
                  <div className="flex items-center gap-2.5">
                    <div className="flex size-7 items-center justify-center rounded-lg bg-primary/10 text-primary">
                      <SparklesIcon className="size-4" />
                    </div>
                    <h3 className="text-sm font-semibold text-foreground">
                      {t('tabs.general')}
                    </h3>
                  </div>

                  <div className="space-y-4 rounded-xl border border-border bg-card p-4">
                    <Controller
                      control={form.control}
                      name="name"
                      render={({ field, fieldState }) => (
                        <Field data-invalid={fieldState.invalid}>
                          <FieldLabel htmlFor="plan-name">
                            {t('form.name')} *
                          </FieldLabel>
                          <Input
                            id="plan-name"
                            dir="auto"
                            placeholder={t('form.namePlaceholder')}
                            {...field}
                          />
                          <FieldError errors={[fieldState.error]} />
                        </Field>
                      )}
                    />

                    <Controller
                      control={form.control}
                      name="description"
                      render={({ field, fieldState }) => (
                        <Field data-invalid={fieldState.invalid}>
                          <FieldLabel htmlFor="plan-description">
                            {t('form.description')}
                          </FieldLabel>
                          <Textarea
                            id="plan-description"
                            dir="auto"
                            rows={2}
                            placeholder={t('form.descriptionPlaceholder')}
                            {...field}
                            value={field.value ?? ''}
                          />
                          <FieldError errors={[fieldState.error]} />
                        </Field>
                      )}
                    />

                    {!isEdit && (
                      <div className="rounded-lg border border-border/70 bg-muted/25 p-3">
                        <Controller
                          control={form.control}
                          name="isActive"
                          render={({ field }) => (
                            <div className="flex items-start gap-3">
                              <Checkbox
                                id="plan-initial-active"
                                checked={canActivate ? field.value : false}
                                disabled={!canActivate}
                                onCheckedChange={(checked) =>
                                  field.onChange(Boolean(checked))
                                }
                              />
                              <div className="space-y-0.5">
                                <Label
                                  htmlFor="plan-initial-active"
                                  className="text-sm font-medium"
                                >
                                  {t('form.initialActiveLabel')}
                                </Label>
                                <p className="text-xs text-muted-foreground">
                                  {canActivate
                                    ? t('form.initialActiveHint')
                                    : t('form.initialActiveNoPerm')}
                                </p>
                              </div>
                            </div>
                          )}
                        />
                      </div>
                    )}
                  </div>
                </section>

                {/* Section 2: Pricing & Billing Cycles */}
                <section aria-label={t('tabs.pricing')} className="space-y-4">
                  <div className="flex items-center justify-between gap-2">
                    <div className="flex items-center gap-2.5">
                      <div className="flex size-7 items-center justify-center rounded-lg bg-primary/10 text-primary">
                        <CreditCardIcon className="size-4" />
                      </div>
                      <h3 className="text-sm font-semibold text-foreground">
                        {t('tabs.pricing')}
                      </h3>
                    </div>
                    {annualSavingsPercent !== null && (
                      <Badge variant="success" className="tabular-nums">
                        {t('pricing.savePercent', {
                          percent: annualSavingsPercent,
                        })}
                      </Badge>
                    )}
                  </div>

                  {!canManagePricing && (
                    <div className="flex items-center gap-2 rounded-lg border border-border bg-muted/50 px-3 py-2.5 text-xs text-muted-foreground">
                      <LockIcon className="size-4 shrink-0" />
                      <span>{t('form.pricingReadOnlyPermission')}</span>
                    </div>
                  )}

                  {isEdit && (
                    <div className="flex items-start gap-2 rounded-lg border border-primary/20 bg-primary/5 px-3 py-2.5 text-xs text-foreground">
                      <InfoIcon className="mt-0.5 size-4 shrink-0 text-primary" />
                      <span>{t('form.termsChangeNotice')}</span>
                    </div>
                  )}

                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                    {/* Monthly Option */}
                    <div
                      className={`rounded-xl border p-4 space-y-3 transition-colors ${
                        watchedMonthlyEnabled
                          ? 'border-primary/40 bg-card'
                          : 'border-border bg-muted/20'
                      }`}
                    >
                      <div className="flex items-center justify-between gap-2">
                        <Controller
                          control={form.control}
                          name="monthlyEnabled"
                          render={({ field }) => (
                            <div className="flex items-center gap-2.5">
                              <Checkbox
                                id="monthly-enabled"
                                checked={field.value}
                                disabled={!canManagePricing}
                                onCheckedChange={(checked) =>
                                  field.onChange(Boolean(checked))
                                }
                              />
                              <Label
                                htmlFor="monthly-enabled"
                                className="text-sm font-semibold"
                              >
                                {t('monthly')}
                              </Label>
                            </div>
                          )}
                        />
                        <Badge
                          variant={watchedMonthlyEnabled ? 'success' : 'muted'}
                        >
                          {watchedMonthlyEnabled
                            ? t('pricing.enabled')
                            : t('pricing.unavailable')}
                        </Badge>
                      </div>

                      <Controller
                        control={form.control}
                        name="monthlyPrice"
                        render={({ field, fieldState }) => (
                          <Field data-invalid={fieldState.invalid}>
                            <FieldLabel htmlFor="monthly-price">
                              {t('form.price')} ({t('egp')})
                            </FieldLabel>
                            <Input
                              id="monthly-price"
                              type="number"
                              min={0}
                              step="0.01"
                              disabled={
                                !canManagePricing || !watchedMonthlyEnabled
                              }
                              value={field.value ?? ''}
                              onChange={(e) =>
                                field.onChange(
                                  e.target.value === ''
                                    ? null
                                    : Number(e.target.value),
                                )
                              }
                            />
                            <p className="text-[11px] text-muted-foreground">
                              {t('form.monthlyPriceHint')}
                            </p>
                            <FieldError errors={[fieldState.error]} />
                          </Field>
                        )}
                      />
                    </div>

                    {/* Yearly Option */}
                    <div
                      className={`rounded-xl border p-4 space-y-3 transition-colors ${
                        watchedYearlyEnabled
                          ? 'border-primary/40 bg-card'
                          : 'border-border bg-muted/20'
                      }`}
                    >
                      <div className="flex items-center justify-between gap-2">
                        <Controller
                          control={form.control}
                          name="yearlyEnabled"
                          render={({ field }) => (
                            <div className="flex items-center gap-2.5">
                              <Checkbox
                                id="yearly-enabled"
                                checked={field.value}
                                disabled={!canManagePricing}
                                onCheckedChange={(checked) =>
                                  field.onChange(Boolean(checked))
                                }
                              />
                              <Label
                                htmlFor="yearly-enabled"
                                className="text-sm font-semibold"
                              >
                                {t('yearly')}
                              </Label>
                            </div>
                          )}
                        />
                        <Badge
                          variant={watchedYearlyEnabled ? 'success' : 'muted'}
                        >
                          {watchedYearlyEnabled
                            ? t('pricing.enabled')
                            : t('pricing.unavailable')}
                        </Badge>
                      </div>

                      <Controller
                        control={form.control}
                        name="yearlyPrice"
                        render={({ field, fieldState }) => (
                          <Field data-invalid={fieldState.invalid}>
                            <FieldLabel htmlFor="yearly-price">
                              {t('form.price')} ({t('egp')})
                            </FieldLabel>
                            <Input
                              id="yearly-price"
                              type="number"
                              min={0}
                              step="0.01"
                              disabled={
                                !canManagePricing || !watchedYearlyEnabled
                              }
                              value={field.value ?? ''}
                              onChange={(e) =>
                                field.onChange(
                                  e.target.value === ''
                                    ? null
                                    : Number(e.target.value),
                                )
                              }
                            />
                            <p className="text-[11px] text-muted-foreground">
                              {monthlyEquivalent
                                ? t('monthlyEquivalent', {
                                    amount: monthlyEquivalent,
                                    currency: t('egp'),
                                  })
                                : t('form.yearlyPriceHint')}
                            </p>
                            <FieldError errors={[fieldState.error]} />
                          </Field>
                        )}
                      />
                    </div>
                  </div>

                  {errors.monthlyEnabled?.message && (
                    <p className="text-xs font-medium text-destructive">
                      {errors.monthlyEnabled.message}
                    </p>
                  )}
                </section>

                {/* Section 3: Resource Quotas & Limits */}
                <section aria-label={t('tabs.limits')} className="space-y-4">
                  <div className="flex items-center gap-2.5">
                    <div className="flex size-7 items-center justify-center rounded-lg bg-primary/10 text-primary">
                      <SlidersHorizontalIcon className="size-4" />
                    </div>
                    <h3 className="text-sm font-semibold text-foreground">
                      {t('tabs.limits')}
                    </h3>
                  </div>

                  {!canManageLimits && (
                    <div className="flex items-center gap-2 rounded-lg border border-border bg-muted/50 px-3 py-2.5 text-xs text-muted-foreground">
                      <LockIcon className="size-4 shrink-0" />
                      <span>{t('form.limitsReadOnlyPermission')}</span>
                    </div>
                  )}

                  {LIMIT_GROUPS.map((group) => (
                    <div key={group.titleKey} className="space-y-2.5">
                      <h4 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
                        {t(group.titleKey)}
                      </h4>
                      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                        {group.fields.map(({ key, labelKey, hintKey }) => (
                          <Controller
                            key={key}
                            control={form.control}
                            name={key}
                            render={({ field, fieldState }) => {
                              const isUnlimited = field.value === null
                              return (
                                <Field
                                  data-invalid={fieldState.invalid}
                                  className="rounded-xl border border-border bg-card p-3 space-y-2"
                                >
                                  <div className="flex items-center justify-between gap-2">
                                    <div className="flex items-center gap-1.5 min-w-0">
                                      <FieldLabel
                                        htmlFor={`limit-${key}`}
                                        className="truncate text-xs font-semibold"
                                      >
                                        {t(labelKey)}
                                      </FieldLabel>
                                      <Tooltip>
                                        <TooltipTrigger
                                          render={
                                            <button
                                              type="button"
                                              className="text-muted-foreground hover:text-foreground shrink-0"
                                              aria-label={t(hintKey)}
                                            />
                                          }
                                        >
                                          <InfoIcon className="size-3.5" />
                                        </TooltipTrigger>
                                        <TooltipContent>
                                          {t(hintKey)}
                                        </TooltipContent>
                                      </Tooltip>
                                    </div>

                                    <label className="inline-flex items-center gap-1.5 text-[11px] font-medium text-muted-foreground cursor-pointer select-none shrink-0">
                                      <Checkbox
                                        checked={isUnlimited}
                                        disabled={!canManageLimits}
                                        onCheckedChange={(checked) => {
                                          if (checked) {
                                            if (
                                              typeof field.value === 'number'
                                            ) {
                                              lastFiniteLimitsRef.current[key] =
                                                field.value
                                            }
                                            field.onChange(null)
                                          } else {
                                            field.onChange(
                                              lastFiniteLimitsRef.current[key],
                                            )
                                          }
                                        }}
                                      />
                                      <span>{t('unlimited')}</span>
                                    </label>
                                  </div>

                                  <Input
                                    id={`limit-${key}`}
                                    type="number"
                                    min={0}
                                    step={1}
                                    disabled={!canManageLimits || isUnlimited}
                                    placeholder={
                                      isUnlimited ? t('unlimited') : '0'
                                    }
                                    value={
                                      isUnlimited ? '' : (field.value ?? '')
                                    }
                                    onChange={(e) => {
                                      if (e.target.value === '') {
                                        field.onChange(0)
                                        return
                                      }
                                      const parsed = Number(e.target.value)
                                      if (!Number.isNaN(parsed)) {
                                        lastFiniteLimitsRef.current[key] =
                                          parsed
                                      }
                                      field.onChange(parsed)
                                    }}
                                  />
                                  <FieldError errors={[fieldState.error]} />
                                </Field>
                              )
                            }}
                          />
                        ))}
                      </div>
                    </div>
                  ))}
                </section>
              </div>

              {/* Right / End: Live Plan Card Preview Studio */}
              <aside className="hidden lg:flex min-h-0 flex-col justify-between gap-4 overflow-y-auto border-s border-border bg-muted/20 p-5">
                <div className="space-y-4">
                  <div className="flex items-center justify-between">
                    <span className="inline-flex items-center gap-1.5 text-xs font-semibold uppercase tracking-wider text-muted-foreground">
                      <SparklesIcon className="size-3.5 text-primary" />
                      {t('form.livePreview')}
                    </span>
                    <Badge variant={previewIsActive ? 'success' : 'muted'}>
                      {previewIsActive ? t('active') : t('inactive')}
                    </Badge>
                  </div>

                  {/* Live Card */}
                  <div className="rounded-xl border border-border bg-card p-4 shadow-xs space-y-4">
                    <div className="space-y-1">
                      <h4
                        dir="auto"
                        className="truncate text-base font-bold text-foreground"
                      >
                        {watchedName.trim() || t('form.previewEmptyName')}
                      </h4>
                      <p
                        dir="auto"
                        className="line-clamp-2 min-h-[2.25rem] text-xs text-muted-foreground"
                      >
                        {watchedDescription?.trim() ||
                          t('details.noDescription')}
                      </p>
                    </div>

                    <div className="grid grid-cols-2 gap-2.5 rounded-lg border border-border/70 bg-muted/30 p-3">
                      <div>
                        <span className="block text-[11px] text-muted-foreground">
                          {t('monthly')}
                        </span>
                        <span className="text-sm font-bold tabular-nums text-foreground">
                          {formatPreviewPrice(
                            watchedMonthlyEnabled,
                            watchedMonthlyPrice,
                          )}
                        </span>
                      </div>
                      <div className="border-s border-border/70 ps-2.5">
                        <div className="flex items-center justify-between gap-1">
                          <span className="block text-[11px] text-muted-foreground">
                            {t('yearly')}
                          </span>
                          {annualSavingsPercent !== null && (
                            <Badge
                              variant="success"
                              className="px-1.5 py-0 text-[10px] tabular-nums"
                            >
                              -{annualSavingsPercent}%
                            </Badge>
                          )}
                        </div>
                        <span className="text-sm font-bold tabular-nums text-foreground">
                          {formatPreviewPrice(
                            watchedYearlyEnabled,
                            watchedYearlyPrice,
                          )}
                        </span>
                      </div>
                    </div>

                    <div className="space-y-2 text-xs">
                      <div className="flex items-center justify-between">
                        <span className="flex items-center gap-1.5 text-muted-foreground">
                          <Building2Icon className="size-3.5 text-primary" />
                          {t('branchesLimit')}
                        </span>
                        <span className="font-semibold tabular-nums text-foreground">
                          {formatPreviewLimit(watchedMaxBranches)}
                        </span>
                      </div>
                      <div className="flex items-center justify-between">
                        <span className="flex items-center gap-1.5 text-muted-foreground">
                          <UserCheckIcon className="size-3.5 text-primary" />
                          {t('staffLimit')}
                        </span>
                        <span className="font-semibold tabular-nums text-foreground">
                          {formatPreviewLimit(watchedMaxStaff)}
                        </span>
                      </div>
                      <div className="flex items-center justify-between">
                        <span className="flex items-center gap-1.5 text-muted-foreground">
                          <LayersIcon className="size-3.5 text-primary" />
                          {t('servicesLimit')}
                        </span>
                        <span className="font-semibold tabular-nums text-foreground">
                          {formatPreviewLimit(watchedMaxServices)}
                        </span>
                      </div>
                      <div className="flex items-center justify-between border-t border-border/60 pt-2">
                        <span className="text-muted-foreground">
                          {t('form.maxMonthlyTickets')}
                        </span>
                        <span className="font-semibold tabular-nums text-foreground">
                          {formatPreviewLimit(watchedMaxMonthlyTickets)}
                        </span>
                      </div>
                    </div>
                  </div>
                </div>

                {/* Readiness Checklist */}
                <div className="rounded-xl border border-border bg-card p-3.5 space-y-2">
                  <p className="text-xs font-semibold text-foreground">
                    {t('form.readinessTitle')}
                  </p>
                  <div className="space-y-1.5 text-xs">
                    <div className="flex items-center gap-2">
                      <CheckCircle2Icon
                        className={`size-3.5 shrink-0 ${
                          hasValidName
                            ? 'text-emerald-600 dark:text-emerald-400'
                            : 'text-muted-foreground/50'
                        }`}
                      />
                      <span
                        className={
                          hasValidName
                            ? 'text-foreground'
                            : 'text-muted-foreground'
                        }
                      >
                        {t('form.name')}
                      </span>
                    </div>
                    <div className="flex items-center gap-2">
                      <CheckCircle2Icon
                        className={`size-3.5 shrink-0 ${
                          hasAnyBilling
                            ? 'text-emerald-600 dark:text-emerald-400'
                            : 'text-destructive'
                        }`}
                      />
                      <span
                        className={
                          hasAnyBilling
                            ? 'text-foreground'
                            : 'text-destructive'
                        }
                      >
                        {t('form.readinessBilling')}
                      </span>
                    </div>
                    <div className="flex items-center gap-2">
                      <CheckCircle2Icon
                        className={`size-3.5 shrink-0 ${
                          !hasLimitsErrors
                            ? 'text-emerald-600 dark:text-emerald-400'
                            : 'text-destructive'
                        }`}
                      />
                      <span
                        className={
                          !hasLimitsErrors
                            ? 'text-foreground'
                            : 'text-destructive'
                        }
                      >
                        {t('form.readinessLimits')}
                      </span>
                    </div>
                  </div>
                </div>
              </aside>
            </div>

            <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
              <Button
                type="button"
                variant="outline"
                disabled={isSubmitting}
                onClick={() => handleRequestClose(false)}
              >
                {t('form.cancel')}
              </Button>
              <Button type="submit" disabled={isSubmitting}>
                {isSubmitting && <Spinner className="me-1.5 size-4" />}
                {isEdit ? t('form.saveChanges') : t('createPlan')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={confirmDiscardOpen}
        onOpenChange={setConfirmDiscardOpen}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t('form.discardTitle')}</AlertDialogTitle>
            <AlertDialogDescription>
              {t('form.discardDescription')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t('form.keepEditing')}</AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => {
                setConfirmDiscardOpen(false)
                onOpenChange(false)
              }}
            >
              {t('form.discardAction')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
