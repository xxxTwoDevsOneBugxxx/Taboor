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
import { zodResolver } from '@hookform/resolvers/zod'
import type { AxiosError } from 'axios'
import { useEffect, useMemo, useState } from 'react'
import { Controller, useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import type { ApiResponse } from '#/types/api'
import {
  createBranchFormSchema,
  createDefaultWorkingHours,
} from '../branch-schema'
import type { BranchFormValues } from '../branch-schema'
import { DAYS_OF_WEEK } from '../branches-types'
import type { Branch, BranchPayload, BranchWorkingHour } from '../branches-types'
import { useCreateBranch, useUpdateBranch } from '../hooks/use-branches'
import { BranchLocationPicker } from './BranchLocationPicker'
import type { LocationUpdate } from './BranchLocationPicker'
import { WorkingHoursEditor } from './WorkingHoursEditor'

interface BranchFormSheetProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  branch: Branch | null
}

function normalizeWorkingHoursForForm(
  hours?: BranchWorkingHour[] | null,
): BranchWorkingHour[] {
  const defaults = createDefaultWorkingHours()
  if (!hours || hours.length === 0) return defaults

  const byDay = new Map(hours.map((h) => [h.dayOfWeek, h]))
  return DAYS_OF_WEEK.map((day, idx) => {
    const found = byDay.get(day)
    if (!found) return defaults[idx]
    return {
      dayOfWeek: day,
      isOpen: found.isOpen,
      openTime: found.isOpen ? (found.openTime ?? '09:00') : null,
      closeTime: found.isOpen ? (found.closeTime ?? '21:00') : null,
    }
  })
}

export function BranchFormSheet({
  open,
  onOpenChange,
  branch,
}: BranchFormSheetProps) {
  const { t } = useTranslation('branches')
  const isEdit = Boolean(branch)

  const createBranch = useCreateBranch()
  const updateBranch = useUpdateBranch()
  const [errorMessage, setErrorMessage] = useState<string | null>(null)

  const resolver = useMemo(() => zodResolver(createBranchFormSchema(t)), [t])

  const form = useForm<BranchFormValues>({
    resolver,
    defaultValues: {
      name: '',
      address: '',
      city: '',
      phone: '',
      latitude: null,
      longitude: null,
      googleMapsUrl: '',
      workingHours: createDefaultWorkingHours(),
    },
  })

  const watchedLat = form.watch('latitude')
  const watchedLng = form.watch('longitude')
  const watchedGoogleMapsUrl = form.watch('googleMapsUrl') ?? ''

  useEffect(() => {
    if (!open) return

    setErrorMessage(null)
    if (branch) {
      form.reset({
        name: branch.name,
        address: branch.address,
        city: branch.city ?? '',
        phone: branch.phone,
        latitude: branch.latitude ?? null,
        longitude: branch.longitude ?? null,
        googleMapsUrl: branch.googleMapsUrl ?? '',
        workingHours: normalizeWorkingHoursForForm(branch.workingHours),
      })
    } else {
      form.reset({
        name: '',
        address: '',
        city: '',
        phone: '',
        latitude: null,
        longitude: null,
        googleMapsUrl: '',
        workingHours: createDefaultWorkingHours(),
      })
    }
  }, [open, branch, form])

  const handleLocationChange = (update: LocationUpdate) => {
    form.setValue('latitude', update.latitude, {
      shouldDirty: true,
      shouldValidate: true,
    })
    form.setValue('longitude', update.longitude, {
      shouldDirty: true,
      shouldValidate: true,
    })

    if (update.address) {
      form.setValue('address', update.address, {
        shouldDirty: true,
        shouldValidate: true,
      })
    }

    if (update.city) {
      form.setValue('city', update.city, {
        shouldDirty: true,
        shouldValidate: true,
      })
    }

    if (update.googleMapsUrl !== undefined) {
      form.setValue('googleMapsUrl', update.googleMapsUrl, {
        shouldDirty: true,
        shouldValidate: true,
      })
    }
  }

  const isPending = createBranch.isPending || updateBranch.isPending

  const onSubmit = async (values: BranchFormValues) => {
    setErrorMessage(null)

    const payload: BranchPayload = {
      name: values.name.trim(),
      address: values.address.trim(),
      city: values.city?.trim() || null,
      phone: values.phone.trim(),
      latitude: values.latitude ?? null,
      longitude: values.longitude ?? null,
      googleMapsUrl: values.googleMapsUrl?.trim() || null,
      workingHours: values.workingHours.map((h) => ({
        dayOfWeek: h.dayOfWeek,
        isOpen: h.isOpen,
        openTime: h.isOpen ? (h.openTime ?? '09:00') : null,
        closeTime: h.isOpen ? (h.closeTime ?? '21:00') : null,
      })),
    }

    try {
      if (isEdit && branch) {
        await updateBranch.mutateAsync({ id: branch.id, data: payload })
      } else {
        await createBranch.mutateAsync(payload)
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
      <SheetContent className="flex flex-col w-full sm:max-w-2xl data-[side=right]:sm:max-w-2xl data-[side=left]:sm:max-w-2xl">
        <SheetHeader className="border-b pb-4">
          <SheetTitle className="font-heading text-lg">
            {isEdit ? t('form.editTitle') : t('form.createTitle')}
          </SheetTitle>
          <SheetDescription>
            {isEdit ? t('form.editDescription') : t('form.createDescription')}
          </SheetDescription>
        </SheetHeader>

        <form
          id="branch-form"
          onSubmit={form.handleSubmit(onSubmit)}
          className="flex-1 overflow-y-auto px-4 py-4 space-y-5"
        >
          {errorMessage && (
            <div className="rounded-lg border border-destructive/30 bg-destructive/10 px-3.5 py-2.5 text-xs text-destructive">
              {errorMessage}
            </div>
          )}

          {/* Basic Branch Info */}
          <div className="space-y-3 rounded-xl border bg-muted/20 p-3.5">
            <span className="block text-sm font-medium text-foreground">
              {t('form.basicSection')}
            </span>

            <FieldGroup className="gap-3.5">
              <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2">
                <Controller
                  control={form.control}
                  name="name"
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor="branch-name">
                        {t('form.nameLabel')}
                      </FieldLabel>
                      <Input
                        id="branch-name"
                        dir="auto"
                        placeholder={t('form.namePlaceholder')}
                        {...field}
                      />
                      {fieldState.error && (
                        <FieldError>{fieldState.error.message}</FieldError>
                      )}
                    </Field>
                  )}
                />

                <Controller
                  control={form.control}
                  name="phone"
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor="branch-phone">
                        {t('form.phoneLabel')}
                      </FieldLabel>
                      <Input
                        id="branch-phone"
                        dir="ltr"
                        placeholder={t('form.phonePlaceholder')}
                        {...field}
                      />
                      {fieldState.error && (
                        <FieldError>{fieldState.error.message}</FieldError>
                      )}
                    </Field>
                  )}
                />
              </div>

              <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-3">
                <Controller
                  control={form.control}
                  name="address"
                  render={({ field, fieldState }) => (
                    <Field
                      data-invalid={fieldState.invalid}
                      className="sm:col-span-2"
                    >
                      <FieldLabel htmlFor="branch-address">
                        {t('form.addressLabel')}
                      </FieldLabel>
                      <Input
                        id="branch-address"
                        dir="auto"
                        placeholder={t('form.addressPlaceholder')}
                        {...field}
                      />
                      {fieldState.error && (
                        <FieldError>{fieldState.error.message}</FieldError>
                      )}
                    </Field>
                  )}
                />

                <Controller
                  control={form.control}
                  name="city"
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor="branch-city">
                        {t('form.cityLabel')}
                      </FieldLabel>
                      <Input
                        id="branch-city"
                        dir="auto"
                        placeholder={t('form.cityPlaceholder')}
                        {...field}
                      />
                      {fieldState.error && (
                        <FieldError>{fieldState.error.message}</FieldError>
                      )}
                    </Field>
                  )}
                />
              </div>
            </FieldGroup>
          </div>

          {/* Location & Map Picker */}
          {open && (
            <BranchLocationPicker
              latitude={watchedLat}
              longitude={watchedLng}
              googleMapsUrl={watchedGoogleMapsUrl}
              autoDetectOnMount={!isEdit}
              onLocationChange={handleLocationChange}
              onGoogleMapsUrlChange={(url) =>
                form.setValue('googleMapsUrl', url, {
                  shouldDirty: true,
                  shouldValidate: true,
                })
              }
              googleMapsUrlError={form.formState.errors.googleMapsUrl?.message}
              coordinatesError={
                form.formState.errors.latitude?.message ??
                form.formState.errors.longitude?.message
              }
            />
          )}

          {/* 7-Day Working Hours */}
          <WorkingHoursEditor
            control={form.control}
            watch={form.watch}
            setValue={form.setValue}
            errors={form.formState.errors}
          />
        </form>

        <SheetFooter className="border-t pt-4 sm:flex-row sm:justify-end">
          <Button
            type="button"
            variant="outline"
            onClick={() => onOpenChange(false)}
            disabled={isPending}
          >
            {t('actions.cancel')}
          </Button>
          <Button type="submit" form="branch-form" disabled={isPending}>
            {isEdit ? t('actions.save') : t('actions.create')}
            {isPending && <Spinner className="ms-1.5 size-4" />}
          </Button>
        </SheetFooter>
      </SheetContent>
    </Sheet>
  )
}
