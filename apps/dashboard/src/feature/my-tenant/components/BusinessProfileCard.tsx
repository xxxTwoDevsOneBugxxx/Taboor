import * as React from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { Building2Icon, LockIcon, SaveIcon } from 'lucide-react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback, AvatarImage } from '#/components/ui/avatar'
import { Button } from '#/components/ui/button'
import {
  Field,
  FieldError,
  FieldGroup,
  FieldLabel,
} from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import { Spinner } from '#/components/ui/spinner'
import {
  createBusinessSettingsSchema
  
} from '../settings-schema'
import type {BusinessSettingsFormValues} from '../settings-schema';
import type { MyTenant } from '../types'
import { useUpdateMyTenant } from '../use-current-tenant'

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'CO'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[1][0]}`.toUpperCase()
}

interface BusinessProfileCardProps {
  tenant: MyTenant
  canEdit: boolean
  readOnlyReason: 'notOwner' | 'notOperational' | null
}

function isValidHttpUrl(val?: string): boolean {
  if (!val?.trim()) return false
  try {
    const uri = new URL(val.trim())
    return uri.protocol === 'http:' || uri.protocol === 'https:'
  } catch {
    return false
  }
}

export function BusinessProfileCard({
  tenant,
  canEdit,
  readOnlyReason,
}: BusinessProfileCardProps) {
  const { t } = useTranslation('common')
  const updateMyTenant = useUpdateMyTenant()

  const resolver = React.useMemo(
    () => zodResolver(createBusinessSettingsSchema(t)),
    [t],
  )

  const form = useForm<BusinessSettingsFormValues>({
    resolver,
    defaultValues: {
      name: tenant.name,
      contactEmail: tenant.contactEmail,
      contactPhone: tenant.contactPhone,
      logoUrl: tenant.logoUrl ?? '',
    },
  })

  React.useEffect(() => {
    form.reset({
      name: tenant.name,
      contactEmail: tenant.contactEmail,
      contactPhone: tenant.contactPhone,
      logoUrl: tenant.logoUrl ?? '',
    })
  }, [
    form,
    tenant.id,
    tenant.name,
    tenant.contactEmail,
    tenant.contactPhone,
    tenant.logoUrl,
  ])

  const watchedLogoUrl = useWatch({
    control: form.control,
    name: 'logoUrl',
  })

  const watchedName = useWatch({
    control: form.control,
    name: 'name',
  })

  const previewLogoUrl = isValidHttpUrl(watchedLogoUrl)
    ? watchedLogoUrl?.trim()
    : undefined

  const onSubmit = (values: BusinessSettingsFormValues) => {
    if (!canEdit) return

    updateMyTenant.mutate({
      name: values.name.trim(),
      contactEmail: values.contactEmail.trim(),
      contactPhone: values.contactPhone.trim(),
      logoUrl: values.logoUrl?.trim() ? values.logoUrl.trim() : null,
    })
  }

  return (
    <section className="rounded-xl border bg-card p-5 shadow-2xs space-y-5">
      <div className="flex flex-wrap items-start justify-between gap-4 border-b pb-4">
        <div className="flex items-start gap-3">
          <div className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
            <Building2Icon className="size-4" />
          </div>
          <div>
            <h2 className="text-base font-semibold text-foreground">
              {t('workspace.settings.profileTitle')}
            </h2>
            <p className="text-xs text-muted-foreground">
              {t('workspace.settings.profileSubtitle')}
            </p>
          </div>
        </div>

        <div className="flex items-center gap-2.5 rounded-lg border bg-background/70 px-3 py-1.5">
          <Avatar size="default" className="rounded-md after:rounded-md">
            {previewLogoUrl && (
              <AvatarImage
                src={previewLogoUrl}
                alt={watchedName || tenant.name}
                className="rounded-md"
              />
            )}
            <AvatarFallback className="rounded-md bg-primary/15 text-primary font-semibold text-xs">
              {getInitials(watchedName || tenant.name)}
            </AvatarFallback>
          </Avatar>
          <span className="text-[11px] text-muted-foreground">
            {t('workspace.settings.logoPreviewHint')}
          </span>
        </div>
      </div>

      {!canEdit && readOnlyReason && (
        <div className="flex items-start gap-2.5 rounded-lg border border-border bg-muted/50 px-3.5 py-2.5 text-xs text-muted-foreground">
          <LockIcon className="mt-0.5 size-3.5 shrink-0" />
          <span>
            {readOnlyReason === 'notOperational'
              ? t('workspace.settings.readOnlyInactive')
              : t('workspace.settings.readOnlyNotOwner')}
          </span>
        </div>
      )}

      <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-5">
        <FieldGroup>
          <Controller
            name="name"
            control={form.control}
            render={({ field, fieldState }) => (
              <Field data-invalid={fieldState.invalid}>
                <FieldLabel htmlFor={field.name}>
                  {t('tenantForm.fields.name')}
                </FieldLabel>
                <Input
                  {...field}
                  id={field.name}
                  placeholder={t('tenantForm.placeholders.name')}
                  disabled={!canEdit || updateMyTenant.isPending}
                  aria-invalid={fieldState.invalid}
                />
                {fieldState.invalid && <FieldError errors={[fieldState.error]} />}
              </Field>
            )}
          />

          <div className="grid gap-4 sm:grid-cols-2">
            <Controller
              name="contactEmail"
              control={form.control}
              render={({ field, fieldState }) => (
                <Field data-invalid={fieldState.invalid}>
                  <FieldLabel htmlFor={field.name}>
                    {t('tenantForm.fields.contactEmail')}
                  </FieldLabel>
                  <Input
                    {...field}
                    id={field.name}
                    type="email"
                    dir="ltr"
                    placeholder={t('tenantForm.placeholders.contactEmail')}
                    disabled={!canEdit || updateMyTenant.isPending}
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
                    {t('tenantForm.fields.contactPhone')}
                  </FieldLabel>
                  <Input
                    {...field}
                    id={field.name}
                    type="tel"
                    dir="ltr"
                    placeholder={t('tenantForm.placeholders.contactPhone')}
                    disabled={!canEdit || updateMyTenant.isPending}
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
                  value={field.value ?? ''}
                  id={field.name}
                  type="url"
                  dir="ltr"
                  placeholder={t('tenantForm.placeholders.logoUrl')}
                  disabled={!canEdit || updateMyTenant.isPending}
                  aria-invalid={fieldState.invalid}
                />
                {fieldState.invalid && <FieldError errors={[fieldState.error]} />}
              </Field>
            )}
          />
        </FieldGroup>

        {canEdit && (
          <div className="flex justify-end border-t pt-4">
            <Button
              type="submit"
              disabled={updateMyTenant.isPending || !form.formState.isDirty}
            >
              {updateMyTenant.isPending ? (
                <>
                  <Spinner />
                  <span>{t('workspace.settings.saving')}</span>
                </>
              ) : (
                <>
                  <SaveIcon />
                  <span>{t('workspace.settings.saveChanges')}</span>
                </>
              )}
            </Button>
          </div>
        )}
      </form>
    </section>
  )
}
