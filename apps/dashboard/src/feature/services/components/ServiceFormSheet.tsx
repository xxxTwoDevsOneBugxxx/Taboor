import { Button } from '#/components/ui/button'
import {
  Field,
  FieldError,
  FieldGroup,
  FieldLabel,
} from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
} from '#/components/ui/sheet'
import { Spinner } from '#/components/ui/spinner'
import type { Branch } from '#/feature/branches/branches-types'
import type { ApiResponse } from '#/types/api'
import { zodResolver } from '@hookform/resolvers/zod'
import type { AxiosError } from 'axios'
import { Link } from '@tanstack/react-router'
import { Check } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { Controller, useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import { createServiceFormSchema } from '../service-schema'
import type { ServiceFormValues } from '../service-schema'
import type { Service, ServicePayload } from '../services-types'
import { useCreateService, useUpdateService } from '../hooks/use-services'

interface ServiceFormSheetProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  service: Service | null
  branches: Branch[]
  maxServicesPerBranch: number
}

export function ServiceFormSheet({
  open,
  onOpenChange,
  service,
  branches,
  maxServicesPerBranch,
}: ServiceFormSheetProps) {
  const { t } = useTranslation('services')
  const isEdit = Boolean(service)

  const createService = useCreateService()
  const updateService = useUpdateService()
  const [errorMessage, setErrorMessage] = useState<string | null>(null)

  const resolver = useMemo(() => zodResolver(createServiceFormSchema(t)), [t])

  const form = useForm<ServiceFormValues>({
    resolver,
    defaultValues: {
      name: '',
      description: '',
      ticketPrefix: '',
      estimatedDurationMinutes: 15,
      price: '',
      branchIds: [],
    },
  })

  useEffect(() => {
    if (!open) return

    setErrorMessage(null)
    if (service) {
      form.reset({
        name: service.name,
        description: service.description ?? '',
        ticketPrefix: service.ticketPrefix,
        estimatedDurationMinutes: service.estimatedDurationMinutes,
        price: typeof service.price === 'number' ? String(service.price) : '',
        branchIds: service.branches
          .filter((b) => b.isActive)
          .map((b) => b.branchId),
      })
    } else {
      form.reset({
        name: '',
        description: '',
        ticketPrefix: '',
        estimatedDurationMinutes: 15,
        price: '',
        branchIds: [],
      })
    }
  }, [open, service, form])

  const watchedPrefix = (form.watch('ticketPrefix') ?? '').trim().toUpperCase()
  const watchedBranchIds = form.watch('branchIds') ?? []

  const initiallyAssignedBranchIds = useMemo(
    () =>
      new Set(
        service?.branches.filter((b) => b.isActive).map((b) => b.branchId) ?? [],
      ),
    [service],
  )

  const isSubmitting = createService.isPending || updateService.isPending

  const onSubmit = async (values: ServiceFormValues) => {
    setErrorMessage(null)

    const trimmedPrice = values.price?.trim() ?? ''
    const payload: ServicePayload = {
      name: values.name.trim(),
      description: values.description?.trim() || null,
      ticketPrefix: values.ticketPrefix.trim().toUpperCase(),
      estimatedDurationMinutes: Number(values.estimatedDurationMinutes),
      price: trimmedPrice === '' ? null : Number(trimmedPrice),
      branchIds: values.branchIds,
    }

    try {
      if (isEdit && service) {
        await updateService.mutateAsync({ id: service.id, data: payload })
      } else {
        await createService.mutateAsync(payload)
      }
      onOpenChange(false)
    } catch (error) {
      const err = error as AxiosError<ApiResponse<unknown>>
      const msg =
        err.response?.data?.errors?.[0] ??
        err.response?.data?.message ??
        t('toasts.saveError')
      setErrorMessage(msg)
    }
  }

  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetContent
        className="w-full sm:max-w-lg overflow-y-auto"
        side="right"
      >
        <SheetHeader>
          <SheetTitle>
            {isEdit ? t('editService') : t('addService')}
          </SheetTitle>
          <SheetDescription>{t('subtitle')}</SheetDescription>
        </SheetHeader>

        <form
          onSubmit={form.handleSubmit(onSubmit)}
          className="flex flex-1 flex-col justify-between gap-6 px-4 py-2"
        >
          <div className="space-y-5">
            {errorMessage && (
              <div
                className="rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-xs text-destructive"
                role="alert"
              >
                {errorMessage}
              </div>
            )}

            <FieldGroup className="space-y-4">
              {/* Name */}
              <Controller
                name="name"
                control={form.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <FieldLabel htmlFor={field.name}>
                      {t('form.nameLabel')}
                    </FieldLabel>
                    <Input
                      {...field}
                      id={field.name}
                      dir="auto"
                      placeholder={t('form.namePlaceholder')}
                      aria-invalid={fieldState.invalid}
                    />
                    {fieldState.invalid && (
                      <FieldError errors={[fieldState.error]} />
                    )}
                  </Field>
                )}
              />

              {/* Ticket Prefix + Live Preview */}
              <Controller
                name="ticketPrefix"
                control={form.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <div className="flex items-center justify-between gap-2">
                      <FieldLabel htmlFor={field.name}>
                        {t('form.ticketPrefixLabel')}
                      </FieldLabel>
                      {watchedPrefix && (
                        <span
                          dir="ltr"
                          className="rounded-md bg-primary/10 px-2 py-0.5 font-mono text-[11px] font-semibold text-primary"
                        >
                          {t('form.ticketPreview', {
                            sample: `${watchedPrefix}-001`,
                          })}
                        </span>
                      )}
                    </div>
                    <Input
                      {...field}
                      id={field.name}
                      dir="ltr"
                      maxLength={4}
                      value={field.value}
                      onChange={(e) =>
                        field.onChange(
                          e.target.value.replace(/[^A-Za-z]/g, '').toUpperCase(),
                        )
                      }
                      placeholder={t('form.ticketPrefixPlaceholder')}
                      aria-invalid={fieldState.invalid}
                      className="font-mono uppercase tracking-wider"
                    />
                    <p className="text-[11px] text-muted-foreground">
                      {t('form.ticketPrefixHint')}
                    </p>
                    {fieldState.invalid && (
                      <FieldError errors={[fieldState.error]} />
                    )}
                  </Field>
                )}
              />

              {/* Duration & Price */}
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <Controller
                  name="estimatedDurationMinutes"
                  control={form.control}
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor={field.name}>
                        {t('form.durationLabel')}
                      </FieldLabel>
                      <Input
                        id={field.name}
                        type="number"
                        min={1}
                        max={480}
                        dir="ltr"
                        value={field.value ?? ''}
                        onChange={(e) =>
                          field.onChange(
                            e.target.value === ''
                              ? undefined
                              : Number(e.target.value),
                          )
                        }
                        placeholder={t('form.durationPlaceholder')}
                        aria-invalid={fieldState.invalid}
                      />
                      {fieldState.invalid && (
                        <FieldError errors={[fieldState.error]} />
                      )}
                    </Field>
                  )}
                />

                <Controller
                  name="price"
                  control={form.control}
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor={field.name}>
                        {t('form.priceLabel')}
                      </FieldLabel>
                      <Input
                        {...field}
                        id={field.name}
                        type="number"
                        min={0}
                        step="0.01"
                        dir="ltr"
                        value={field.value ?? ''}
                        placeholder={t('form.pricePlaceholder')}
                        aria-invalid={fieldState.invalid}
                      />
                      {fieldState.invalid && (
                        <FieldError errors={[fieldState.error]} />
                      )}
                    </Field>
                  )}
                />
              </div>

              {/* Description */}
              <Controller
                name="description"
                control={form.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <FieldLabel htmlFor={field.name}>
                      {t('form.descriptionLabel')}
                    </FieldLabel>
                    <textarea
                      {...field}
                      id={field.name}
                      rows={3}
                      dir="auto"
                      value={field.value ?? ''}
                      placeholder={t('form.descriptionPlaceholder')}
                      aria-invalid={fieldState.invalid}
                      className="flex w-full rounded-md border border-input bg-transparent px-3 py-2 text-sm shadow-2xs transition-[color,box-shadow] outline-none placeholder:text-muted-foreground focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50"
                    />
                    {fieldState.invalid && (
                      <FieldError errors={[fieldState.error]} />
                    )}
                  </Field>
                )}
              />

              {/* Optional Assign to Branches Checklist */}
              <Field>
                <FieldLabel>{t('form.branchesLabel')}</FieldLabel>
                <p className="text-[11px] text-muted-foreground">
                  {t('form.branchesHint')}
                </p>

                {branches.length === 0 ? (
                  <p className="mt-1.5 rounded-lg border border-dashed p-3 text-xs text-muted-foreground">
                    {t('branches.noBranches')}{' '}
                    <Link
                      to="/dashboard/businesses"
                      onClick={() => onOpenChange(false)}
                      className="font-medium text-primary hover:underline"
                    >
                      {t('branches.addBranchLink')}
                    </Link>
                  </p>
                ) : (
                  <div className="mt-2 space-y-2">
                    {branches.map((branch) => {
                      const isChecked = watchedBranchIds.includes(branch.id)
                      const wasInitiallyAssigned =
                        initiallyAssignedBranchIds.has(branch.id)
                      const serviceIsActive = service ? service.isActive : true
                      const isBranchFull =
                        serviceIsActive &&
                        !wasInitiallyAssigned &&
                        !isChecked &&
                        maxServicesPerBranch > 0 &&
                        branch.activeServicesCount >= maxServicesPerBranch

                      return (
                        <button
                          key={branch.id}
                          type="button"
                          disabled={isBranchFull}
                          onClick={() => {
                            const next = isChecked
                              ? watchedBranchIds.filter((id) => id !== branch.id)
                              : [...watchedBranchIds, branch.id]
                            form.setValue('branchIds', next, { shouldDirty: true })
                          }}
                          className={`flex w-full items-center justify-between gap-2 rounded-lg border px-3 py-2 text-start text-xs transition-colors ${
                            isChecked
                              ? 'border-primary/50 bg-primary/10 text-foreground'
                              : 'border-border bg-background/60 text-muted-foreground hover:bg-muted/40'
                          } ${isBranchFull ? 'cursor-not-allowed opacity-60' : ''}`}
                        >
                          <div className="flex min-w-0 items-center gap-2.5">
                            <span
                              className={`flex size-4 shrink-0 items-center justify-center rounded border ${
                                isChecked
                                  ? 'border-primary bg-primary text-primary-foreground'
                                  : 'border-input bg-background'
                              }`}
                            >
                              {isChecked && <Check className="size-3" />}
                            </span>
                            <span
                              dir="auto"
                              className="truncate font-medium text-foreground"
                            >
                              {branch.name}
                            </span>
                            {!branch.isActive && (
                              <span className="rounded bg-muted px-1.5 py-0.5 text-[10px] text-muted-foreground">
                                {t('branches.branchInactiveTag')}
                              </span>
                            )}
                          </div>

                          <div className="flex shrink-0 items-center gap-1.5">
                            {isBranchFull && (
                              <span className="rounded-full bg-amber-500/15 px-1.5 py-0.5 text-[10px] font-medium text-amber-700 dark:text-amber-400">
                                {t('branches.fullBadge')}
                              </span>
                            )}
                            {maxServicesPerBranch > 0 && (
                              <span className="font-mono text-[11px] tabular-nums text-muted-foreground">
                                {t('branches.quotaCount', {
                                  used: branch.activeServicesCount,
                                  limit: maxServicesPerBranch,
                                })}
                              </span>
                            )}
                          </div>
                        </button>
                      )
                    })}
                  </div>
                )}
              </Field>
            </FieldGroup>
          </div>

          <SheetFooter className="border-t pt-4">
            <Button
              type="button"
              variant="outline"
              disabled={isSubmitting}
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={isSubmitting}>
              {isSubmitting && <Spinner className="me-1.5 size-4" />}
              {isEdit ? t('actions.save') : t('actions.create')}
            </Button>
          </SheetFooter>
        </form>
      </SheetContent>
    </Sheet>
  )
}
