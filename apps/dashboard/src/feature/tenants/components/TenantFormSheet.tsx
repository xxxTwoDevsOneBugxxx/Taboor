import * as React from 'react'
import { Controller, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useTranslation } from 'react-i18next'
import type { AxiosError } from 'axios'
import {
  Building2Icon,
  CreditCardIcon,
  InfoIcon,
  LockIcon,
  SparklesIcon,
  UserCheckIcon,
} from 'lucide-react'
import { Button } from '@/components/ui/button'
import {
  Field,
  FieldError,
  FieldGroup,
  FieldLabel,
} from '@/components/ui/field'
import { Input } from '@/components/ui/input'
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
} from '@/components/ui/sheet'
import { Spinner } from '@/components/ui/spinner'
import { cn } from '@/lib/utils'
import { useDirection } from '#/hooks/use-direction'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import type { Plan } from '#/feature/plans/plans-types'
import { useCreateTenant, useUpdateTenant } from '../hooks/use-tenants'
import {
  createTenantFormSchema,
  slugify,
  updateTenantFormSchema
  
  
} from '../tenant-schema'
import type {CreateTenantFormValues, UpdateTenantFormValues} from '../tenant-schema';
import { formatPriceCycleUnit } from './detail/tenant-detail-helpers'

export interface EditableTenant {
  id: string
  name: string
  slug: string
  contactEmail: string
  contactPhone: string
  logoUrl?: string | null
}

interface TenantFormSheetProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  tenant: EditableTenant | null
}

function extractApiError(error: unknown, fallback: string): string {
  const err = error as AxiosError<{
    message?: string
    errors?: string[] | Record<string, string[]>
  }>
  const errs = err.response?.data.errors
  if (Array.isArray(errs) && errs.length > 0) return errs[0]
  if (errs && typeof errs === 'object') {
    const firstList = Object.values(errs)[0]
    if (Array.isArray(firstList) && firstList.length > 0) return firstList[0]
  }
  return err.response?.data.message ?? fallback
}

export function TenantFormSheet({
  open,
  onOpenChange,
  tenant,
}: TenantFormSheetProps) {
  const { t, i18n } = useTranslation('common')
  const direction = useDirection()
  const isArabic = i18n.language.startsWith('ar')
  const isEdit = Boolean(tenant)

  const createTenant = useCreateTenant()
  const updateTenant = useUpdateTenant()
  const { data: plansData, isLoading: isLoadingPlans } = usePlans()

  const activePlans: Plan[] = React.useMemo(() => {
    if (!plansData) return []
    const list = Array.isArray(plansData)
      ? plansData
      : plansData.items
    return list.filter((p) => p.isActive)
  }, [plansData])

  const [errorMessage, setErrorMessage] = React.useState<string | null>(null)
  const [isSlugManuallyEdited, setIsSlugManuallyEdited] = React.useState(false)

  const resolver = React.useMemo(
    () =>
      zodResolver(
        (isEdit ? updateTenantFormSchema(t) : createTenantFormSchema(t)) as any,
      ),
    [isEdit, t],
  )

  const form = useForm<CreateTenantFormValues>({
    resolver,
    defaultValues: {
      name: '',
      slug: '',
      contactEmail: '',
      contactPhone: '',
      logoUrl: '',
      ownerFullName: '',
      ownerEmail: '',
      ownerPhone: '',
      ownerJobTitle: '',
      planId: 0,
      isTrial: true,
      trialDays: 14,
      billingCycle: 'default',
    },
  })

  const watchedName = form.watch('name')
  const watchedIsTrial = form.watch('isTrial')
  const watchedPlanId = form.watch('planId')
  const watchedBillingCycle = form.watch('billingCycle')

  React.useEffect(() => {
    if (open && !isEdit && !isSlugManuallyEdited) {
      form.setValue('slug', slugify(watchedName), {
        shouldValidate: form.formState.isSubmitted,
      })
    }
  }, [open, isEdit, isSlugManuallyEdited, watchedName, form])

  React.useEffect(() => {
    if (!open) return
    setErrorMessage(null)
    setIsSlugManuallyEdited(false)

    if (tenant) {
      form.reset({
        name: tenant.name,
        slug: tenant.slug,
        contactEmail: tenant.contactEmail,
        contactPhone: tenant.contactPhone,
        logoUrl: tenant.logoUrl ?? '',
        ownerFullName: '',
        ownerEmail: '',
        ownerPhone: '',
        ownerJobTitle: '',
        planId: activePlans[0]?.id ?? 0,
        isTrial: true,
        trialDays: 14,
        billingCycle: 'default',
      })
    } else {
      form.reset({
        name: '',
        slug: '',
        contactEmail: '',
        contactPhone: '',
        logoUrl: '',
        ownerFullName: '',
        ownerEmail: '',
        ownerPhone: '',
        ownerJobTitle: '',
        planId: activePlans[0]?.id ?? 0,
        isTrial: true,
        trialDays: 14,
        billingCycle: 'default',
      })
    }
  }, [open, tenant, form])

  // Set default plan once plans load in create mode if planId is still 0
  React.useEffect(() => {
    if (open && !isEdit && form.getValues('planId') === 0 && activePlans.length > 0) {
      form.setValue('planId', activePlans[0].id)
    }
  }, [open, isEdit, activePlans, form])

  const isSubmitting = createTenant.isPending || updateTenant.isPending

  const onSubmit = (values: CreateTenantFormValues | UpdateTenantFormValues) => {
    setErrorMessage(null)

    if (isEdit && tenant) {
      updateTenant.mutate(
        {
          id: tenant.id,
          payload: {
            name: values.name.trim(),
            contactEmail: values.contactEmail.trim(),
            contactPhone: values.contactPhone.trim(),
            logoUrl: values.logoUrl?.trim() || undefined,
          },
        },
        {
          onSuccess: () => onOpenChange(false),
          onError: (error) =>
            setErrorMessage(
              extractApiError(error, t('tenantsTable.toasts.updateError')),
            ),
        },
      )
      return
    }

    const createVals = values as CreateTenantFormValues
    createTenant.mutate(
      {
        name: createVals.name.trim(),
        slug: createVals.slug.trim().toLowerCase(),
        contactEmail: createVals.contactEmail.trim(),
        contactPhone: createVals.contactPhone.trim(),
        logoUrl: createVals.logoUrl?.trim() || undefined,
        ownerFullName: createVals.ownerFullName.trim(),
        ownerEmail: createVals.ownerEmail.trim(),
        ownerPhone: createVals.ownerPhone.trim(),
        ownerJobTitle: createVals.ownerJobTitle?.trim() || undefined,
        planId: Number(createVals.planId),
        isTrial: createVals.isTrial,
        trialDays: createVals.isTrial
          ? Number(createVals.trialDays ?? 14)
          : undefined,
        billingCycle:
          !createVals.isTrial && createVals.billingCycle !== 'default'
            ? createVals.billingCycle
            : undefined,
      },
      {
        onSuccess: () => onOpenChange(false),
        onError: (error) =>
          setErrorMessage(
            extractApiError(error, t('tenantsTable.toasts.createError')),
          ),
      },
    )
  }

  return (
    <Sheet open={open} onOpenChange={(val) => !isSubmitting && onOpenChange(val)}>
      <SheetContent
        side={direction === 'rtl' ? 'left' : 'right'}
        className="w-full data-[side=left]:w-full data-[side=right]:w-full data-[side=left]:sm:max-w-lg data-[side=right]:sm:max-w-lg p-0 flex flex-col h-full bg-card text-card-foreground shadow-2xl"
      >
        <SheetHeader className="p-5 border-b shrink-0 bg-background/50">
          <div className="flex items-center gap-2">
            <Building2Icon className="size-5 text-primary shrink-0" />
            <SheetTitle className="text-base font-semibold">
              {isEdit
                ? t('tenantForm.titleEdit', { name: tenant?.name })
                : t('tenantForm.titleCreate')}
            </SheetTitle>
          </div>
          <SheetDescription className="text-xs text-muted-foreground">
            {isEdit
              ? t('tenantForm.subtitleEdit')
              : t('tenantForm.subtitleCreate')}
          </SheetDescription>
        </SheetHeader>

        <form
          onSubmit={form.handleSubmit(onSubmit)}
          className="flex flex-1 flex-col overflow-hidden"
        >
          <div className="flex-1 overflow-y-auto p-5 space-y-6">
            {errorMessage && (
              <div
                className="rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-xs text-destructive"
                role="alert"
              >
                {errorMessage}
              </div>
            )}

            {/* Section 1: Organization Details */}
            <div className="space-y-4">
              <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-muted-foreground border-b pb-2">
                <Building2Icon className="size-3.5 text-primary" />
                <span>{t('tenantForm.sections.organization')}</span>
              </div>

              <FieldGroup className="space-y-3.5">
                <Controller
                  name="name"
                  control={form.control}
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor={field.name}>
                        {t('tenantForm.fields.name')}{' '}
                        <span className="font-bold text-destructive">*</span>
                      </FieldLabel>
                      <Input
                        {...field}
                        id={field.name}
                        dir="auto"
                        placeholder={t('tenantForm.placeholders.name')}
                        aria-invalid={fieldState.invalid}
                      />
                      {fieldState.invalid && (
                        <FieldError errors={[fieldState.error]} />
                      )}
                    </Field>
                  )}
                />

                {/* Slug */}
                <Controller
                  name="slug"
                  control={form.control}
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor={field.name}>
                        <span className="inline-flex items-center gap-1.5">
                          <span>{t('tenantForm.fields.slug')}</span>
                          {!isEdit && (
                            <span className="font-bold text-destructive">*</span>
                          )}
                          {isEdit && (
                            <LockIcon className="size-3 text-muted-foreground" />
                          )}
                        </span>
                      </FieldLabel>
                      <Input
                        {...field}
                        id={field.name}
                        dir="ltr"
                        disabled={isEdit}
                        className="font-mono text-xs"
                        placeholder={t('tenantForm.placeholders.slug')}
                        aria-invalid={fieldState.invalid}
                        onChange={(e) => {
                          const val = e.target.value.toLowerCase()
                          setIsSlugManuallyEdited(val.trim().length > 0)
                          field.onChange(val)
                        }}
                      />
                      <p className="text-[11px] text-muted-foreground">
                        {isEdit
                          ? t('tenantForm.hints.slugImmutable')
                          : t('tenantForm.hints.slugAuto')}
                      </p>
                      {fieldState.invalid && (
                        <FieldError errors={[fieldState.error]} />
                      )}
                    </Field>
                  )}
                />

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <Controller
                    name="contactEmail"
                    control={form.control}
                    render={({ field, fieldState }) => (
                      <Field data-invalid={fieldState.invalid}>
                        <FieldLabel htmlFor={field.name}>
                          {t('tenantForm.fields.contactEmail')}{' '}
                          <span className="font-bold text-destructive">*</span>
                        </FieldLabel>
                        <Input
                          {...field}
                          id={field.name}
                          type="email"
                          dir="ltr"
                          placeholder={t('tenantForm.placeholders.contactEmail')}
                          aria-invalid={fieldState.invalid}
                        />
                        {fieldState.invalid && (
                          <FieldError errors={[fieldState.error]} />
                        )}
                      </Field>
                    )}
                  />

                  <Controller
                    name="contactPhone"
                    control={form.control}
                    render={({ field, fieldState }) => (
                      <Field data-invalid={fieldState.invalid}>
                        <FieldLabel htmlFor={field.name}>
                          {t('tenantForm.fields.contactPhone')}{' '}
                          <span className="font-bold text-destructive">*</span>
                        </FieldLabel>
                        <Input
                          {...field}
                          id={field.name}
                          dir="ltr"
                          placeholder={t('tenantForm.placeholders.contactPhone')}
                          aria-invalid={fieldState.invalid}
                        />
                        {fieldState.invalid && (
                          <FieldError errors={[fieldState.error]} />
                        )}
                      </Field>
                    )}
                  />
                </div>

                <Controller
                  name="logoUrl"
                  control={form.control}
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor={field.name}>
                        {t('tenantForm.fields.logoUrl')}
                      </FieldLabel>
                      <Input
                        {...field}
                        id={field.name}
                        dir="ltr"
                        placeholder={t('tenantForm.placeholders.logoUrl')}
                        aria-invalid={fieldState.invalid}
                      />
                      {fieldState.invalid && (
                        <FieldError errors={[fieldState.error]} />
                      )}
                    </Field>
                  )}
                />
              </FieldGroup>
            </div>

            {/* Section 2 & 3 only in Create mode */}
            {!isEdit && (
              <>
                {/* Section 2: Primary Owner */}
                <div className="space-y-4">
                  <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-muted-foreground border-b pb-2">
                    <UserCheckIcon className="size-3.5 text-primary" />
                    <span>{t('tenantForm.sections.owner')}</span>
                  </div>

                  <div className="rounded-lg border border-primary/20 bg-primary/5 p-3 text-[11px] text-muted-foreground flex items-start gap-2">
                    <InfoIcon className="size-4 text-primary shrink-0 mt-0.5" />
                    <span>{t('tenantForm.hints.ownerOnboarding')}</span>
                  </div>

                  <FieldGroup className="space-y-3.5">
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                      <Controller
                        name="ownerFullName"
                        control={form.control}
                        render={({ field, fieldState }) => (
                          <Field data-invalid={fieldState.invalid}>
                            <FieldLabel htmlFor={field.name}>
                              {t('tenantForm.fields.ownerFullName')}{' '}
                              <span className="font-bold text-destructive">*</span>
                            </FieldLabel>
                            <Input
                              {...field}
                              id={field.name}
                              dir="auto"
                              placeholder={t('tenantForm.placeholders.ownerFullName')}
                              aria-invalid={fieldState.invalid}
                            />
                            {fieldState.invalid && (
                              <FieldError errors={[fieldState.error]} />
                            )}
                          </Field>
                        )}
                      />

                      <Controller
                        name="ownerJobTitle"
                        control={form.control}
                        render={({ field, fieldState }) => (
                          <Field data-invalid={fieldState.invalid}>
                            <FieldLabel htmlFor={field.name}>
                              {t('tenantForm.fields.ownerJobTitle')}
                            </FieldLabel>
                            <Input
                              {...field}
                              id={field.name}
                              dir="auto"
                              placeholder={t('tenantForm.placeholders.ownerJobTitle')}
                              aria-invalid={fieldState.invalid}
                            />
                            {fieldState.invalid && (
                              <FieldError errors={[fieldState.error]} />
                            )}
                          </Field>
                        )}
                      />
                    </div>

                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                      <Controller
                        name="ownerEmail"
                        control={form.control}
                        render={({ field, fieldState }) => (
                          <Field data-invalid={fieldState.invalid}>
                            <FieldLabel htmlFor={field.name}>
                              {t('tenantForm.fields.ownerEmail')}{' '}
                              <span className="font-bold text-destructive">*</span>
                            </FieldLabel>
                            <Input
                              {...field}
                              id={field.name}
                              type="email"
                              dir="ltr"
                              placeholder={t('tenantForm.placeholders.ownerEmail')}
                              aria-invalid={fieldState.invalid}
                            />
                            {fieldState.invalid && (
                              <FieldError errors={[fieldState.error]} />
                            )}
                          </Field>
                        )}
                      />

                      <Controller
                        name="ownerPhone"
                        control={form.control}
                        render={({ field, fieldState }) => (
                          <Field data-invalid={fieldState.invalid}>
                            <FieldLabel htmlFor={field.name}>
                              {t('tenantForm.fields.ownerPhone')}{' '}
                              <span className="font-bold text-destructive">*</span>
                            </FieldLabel>
                            <Input
                              {...field}
                              id={field.name}
                              dir="ltr"
                              placeholder={t('tenantForm.placeholders.ownerPhone')}
                              aria-invalid={fieldState.invalid}
                            />
                            {fieldState.invalid && (
                              <FieldError errors={[fieldState.error]} />
                            )}
                          </Field>
                        )}
                      />
                    </div>
                  </FieldGroup>
                </div>

                {/* Section 3: Initial Subscription */}
                <div className="space-y-4">
                  <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-muted-foreground border-b pb-2">
                    <CreditCardIcon className="size-3.5 text-primary" />
                    <span>{t('tenantForm.sections.subscription')}</span>
                  </div>

                  {/* Plan Selector */}
                  <div className="space-y-2">
                    <FieldLabel>
                      {t('tenantForm.fields.plan')}{' '}
                      <span className="font-bold text-destructive">*</span>
                    </FieldLabel>
                    {isLoadingPlans ? (
                      <div className="flex items-center gap-2 text-xs text-muted-foreground py-3">
                        <Spinner className="size-4" />
                        <span>{t('tenantForm.hints.loadingPlans')}</span>
                      </div>
                    ) : activePlans.length === 0 ? (
                      <div className="rounded-lg border border-destructive/30 bg-destructive/5 p-3 text-xs text-destructive">
                        {t('tenantForm.hints.noActivePlans')}
                      </div>
                    ) : (
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                        {activePlans.map((plan) => {
                          const selected = Number(watchedPlanId) === plan.id
                          return (
                            <button
                              key={plan.id}
                              type="button"
                              onClick={() =>
                                form.setValue('planId', plan.id, {
                                  shouldValidate: true,
                                })
                              }
                              className={cn(
                                'flex flex-col justify-between p-3 rounded-xl border text-start transition-all cursor-pointer text-xs',
                                selected
                                  ? 'border-primary ring-2 ring-primary/20 bg-primary/5'
                                  : 'border-border/70 hover:border-border hover:bg-muted/30',
                              )}
                            >
                              <span
                                dir="auto"
                                className="font-semibold text-foreground text-sm"
                              >
                                {plan.name}
                              </span>
                              <span className="text-[11px] font-mono text-muted-foreground mt-1">
                                {plan.monthlyPrice !== null
                                  ? `${plan.monthlyPrice.toLocaleString()} ${formatPriceCycleUnit('Monthly', isArabic)}`
                                  : plan.yearlyPrice !== null
                                    ? `${plan.yearlyPrice.toLocaleString()} ${formatPriceCycleUnit('Yearly', isArabic)}`
                                    : isArabic
                                      ? 'مجاني'
                                      : 'Free'}
                              </span>
                            </button>
                          )
                        })}
                      </div>
                    )}
                    {form.formState.errors.planId && (
                      <p className="text-xs text-destructive">
                        {form.formState.errors.planId.message}
                      </p>
                    )}
                  </div>

                  {/* Start Type: Trial vs Active Paid */}
                  <div className="space-y-2">
                    <FieldLabel>{t('tenantForm.fields.startType')}</FieldLabel>
                    <div className="grid grid-cols-2 gap-2">
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        onClick={() => form.setValue('isTrial', true)}
                        className={cn(
                          'h-8 text-xs gap-1.5 cursor-pointer transition-all',
                          watchedIsTrial
                            ? 'bg-primary/10 text-primary border-primary/30 font-semibold'
                            : 'text-muted-foreground',
                        )}
                      >
                        <SparklesIcon className="size-3.5" />
                        <span>{t('tenantForm.fields.trialOption')}</span>
                      </Button>

                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        onClick={() => form.setValue('isTrial', false)}
                        className={cn(
                          'h-8 text-xs gap-1.5 cursor-pointer transition-all',
                          !watchedIsTrial
                            ? 'bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border-emerald-500/30 font-semibold'
                            : 'text-muted-foreground',
                        )}
                      >
                        <CreditCardIcon className="size-3.5" />
                        <span>{t('tenantForm.fields.activePaidOption')}</span>
                      </Button>
                    </div>
                  </div>

                  {/* Conditional Trial Days or Paid Billing Cycle */}
                  {watchedIsTrial ? (
                    <Controller
                      name="trialDays"
                      control={form.control}
                      render={({ field, fieldState }) => (
                        <Field data-invalid={fieldState.invalid}>
                          <FieldLabel htmlFor={field.name}>
                            {t('tenantForm.fields.trialDays')}
                          </FieldLabel>
                          <Input
                            id={field.name}
                            type="number"
                            min={1}
                            max={365}
                            value={field.value ?? 14}
                            onChange={(e) =>
                              field.onChange(
                                e.target.value === ''
                                  ? 14
                                  : Number(e.target.value),
                              )
                            }
                            aria-invalid={fieldState.invalid}
                          />
                          {fieldState.invalid && (
                            <FieldError errors={[fieldState.error]} />
                          )}
                        </Field>
                      )}
                    />
                  ) : (
                    <div className="space-y-2">
                      <FieldLabel>{t('tenantForm.fields.billingCycle')}</FieldLabel>
                      <div className="grid grid-cols-3 gap-2">
                        {(['default', 'Monthly', 'Yearly'] as const).map(
                          (cycle) => (
                            <Button
                              key={cycle}
                              type="button"
                              variant="outline"
                              size="sm"
                              onClick={() => form.setValue('billingCycle', cycle)}
                              className={cn(
                                'h-8 text-xs cursor-pointer transition-all',
                                watchedBillingCycle === cycle
                                  ? 'bg-primary/10 text-primary border-primary/30 font-semibold'
                                  : 'text-muted-foreground',
                              )}
                            >
                              {t(`tenantForm.cycles.${cycle}`)}
                            </Button>
                          ),
                        )}
                      </div>
                    </div>
                  )}
                </div>
              </>
            )}
          </div>

          <SheetFooter className="p-4 border-t shrink-0 bg-background/50 flex flex-row gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="flex-1 text-xs cursor-pointer"
              onClick={() => onOpenChange(false)}
              disabled={isSubmitting}
            >
              {t('tenantDetails.actions.close')}
            </Button>
            <Button
              type="submit"
              size="sm"
              className="flex-1 gap-1.5 text-xs cursor-pointer"
              disabled={isSubmitting || (!isEdit && activePlans.length === 0)}
            >
              {isSubmitting ? (
                <>
                  <Spinner className="size-3.5" />
                  <span>{t('tenantForm.saving')}</span>
                </>
              ) : (
                <span>
                  {isEdit ? t('tenantForm.saveEdit') : t('tenantForm.saveCreate')}
                </span>
              )}
            </Button>
          </SheetFooter>
        </form>
      </SheetContent>
    </Sheet>
  )
}
