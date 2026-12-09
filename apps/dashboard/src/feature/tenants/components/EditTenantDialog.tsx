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
import { Textarea } from '#/components/ui/textarea'
import type { AxiosError } from 'axios'
import { extractTenantErrorMessage, useTenant, useUpdateTenant } from '../hooks/use-tenants'
import type { BusinessCategory, TenantListItem } from '../types/tenant-types'
import { TenantLogoField } from './TenantLogoField'

interface EditTenantDialogProps {
  tenant: TenantListItem | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

const CATEGORIES: BusinessCategory[] = [
  'Healthcare',
  'Banking',
  'Telecommunications',
  'Government',
  'Retail',
  'Restaurants',
  'Other',
]

export function EditTenantDialog({
  tenant,
  open,
  onOpenChange,
}: EditTenantDialogProps) {
  const { t } = useTranslation('tenants')
  const [lastTenant, setLastTenant] = React.useState<TenantListItem | null>(
    tenant,
  )
  if (open && tenant && tenant.id !== lastTenant?.id) {
    setLastTenant(tenant)
  }
  const activeTenant = open ? tenant : lastTenant

  const tenantId = activeTenant?.id ?? ''
  const { data: detail } = useTenant(activeTenant?.id ?? null, open)
  const updateMutation = useUpdateTenant(tenantId)

  const [logoUrl, setLogoUrl] = React.useState<string | null>(null)
  const [name, setName] = React.useState('')
  const [category, setCategory] = React.useState<BusinessCategory>('Other')
  const [contactEmail, setContactEmail] = React.useState('')
  const [contactPhone, setContactPhone] = React.useState('')
  const [description, setDescription] = React.useState('')
  const [headquartersAddress, setHeadquartersAddress] = React.useState('')
  const [websiteUrl, setWebsiteUrl] = React.useState('')
  const [concurrencyStamp, setConcurrencyStamp] = React.useState<string | null>(null)
  const [errorMsg, setErrorMsg] = React.useState<string | null>(null)

  React.useEffect(() => {
    const src = detail ?? tenant
    if (!open || !src) return

    setLogoUrl(src.logoUrl ?? null)
    setName(src.name)
    setCategory(src.category === 'Unspecified' ? 'Other' : src.category)
    setContactEmail(src.contactEmail ?? '')
    setContactPhone(src.contactPhone ?? '')
    setConcurrencyStamp(src.concurrencyStamp)
    setErrorMsg(null)

    if (detail) {
      setDescription(detail.description ?? '')
      setHeadquartersAddress(detail.headquartersAddress ?? '')
      setWebsiteUrl(detail.websiteUrl ?? '')
    }
  }, [detail, open, tenant])

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!tenant || updateMutation.isPending) return

    if (!name.trim()) {
      setErrorMsg(t('validation.nameRequired'))
      return
    }
    if (!contactEmail.trim() || !contactEmail.includes('@')) {
      setErrorMsg(t('validation.emailInvalid'))
      return
    }
    if (!contactPhone.trim()) {
      setErrorMsg(t('validation.phoneRequired'))
      return
    }
    setErrorMsg(null)

    try {
      await updateMutation.mutateAsync({
        name: name.trim(),
        category,
        contactEmail: contactEmail.trim(),
        contactPhone: contactPhone.trim(),
        logoUrl,
        description: description.trim() || null,
        headquartersAddress: headquartersAddress.trim() || null,
        websiteUrl: websiteUrl.trim() || null,
        concurrencyStamp,
      })
      onOpenChange(false)
    } catch (error) {
      const status = (error as AxiosError | undefined)?.response?.status
      setErrorMsg(
        status === 409
          ? t('edit.concurrencyConflict')
          : extractTenantErrorMessage(error),
      )
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next && updateMutation.isPending) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(nextOpen) => {
        if (!nextOpen) setLastTenant(null)
      }}
    >
      <DialogContent className="flex max-h-[88dvh] w-[min(95vw,640px)] max-w-[min(95vw,640px)] flex-col gap-0 overflow-hidden border-border p-0 sm:max-w-[min(95vw,640px)]">
        <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
          <DialogTitle>{t('edit.title')}</DialogTitle>
          <DialogDescription>{t('edit.subtitle')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={(e) => void handleSubmit(e)} className="flex min-h-0 flex-1 flex-col">
          <div className="min-h-0 flex-1 space-y-4 overflow-y-auto px-6 py-5">
            {errorMsg && (
              <div className="rounded-lg border border-destructive/40 bg-destructive/10 px-3 py-2 text-xs font-medium text-destructive">
                {errorMsg}
              </div>
            )}

            <TenantLogoField
              companyName={name}
              logoUrl={logoUrl}
              onChange={setLogoUrl}
            />

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="edit-name">{t('wizard.fields.name')}</Label>
                <Input
                  id="edit-name"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                />
              </div>

              <div className="space-y-1.5">
                <Label>{t('wizard.fields.category')}</Label>
                <Select
                  value={category}
                  onValueChange={(v) => setCategory((v ?? 'Other'))}
                >
                  <SelectTrigger>
                    <SelectValue>{t(`categories.${category}`)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    {CATEGORIES.map((cat) => (
                      <SelectItem key={cat} value={cat}>
                        {t(`categories.${cat}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="edit-email">{t('wizard.fields.contactEmail')}</Label>
                <Input
                  id="edit-email"
                  type="email"
                  value={contactEmail}
                  onChange={(e) => setContactEmail(e.target.value)}
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="edit-phone">{t('wizard.fields.contactPhone')}</Label>
                <Input
                  id="edit-phone"
                  value={contactPhone}
                  onChange={(e) => setContactPhone(e.target.value)}
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="edit-address">{t('wizard.fields.headquartersAddress')}</Label>
                <Input
                  id="edit-address"
                  value={headquartersAddress}
                  onChange={(e) => setHeadquartersAddress(e.target.value)}
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="edit-website">{t('wizard.fields.websiteUrl')}</Label>
                <Input
                  id="edit-website"
                  value={websiteUrl}
                  onChange={(e) => setWebsiteUrl(e.target.value)}
                />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="edit-description">{t('wizard.fields.description')}</Label>
              <Textarea
                id="edit-description"
                rows={3}
                value={description}
                onChange={(e) => setDescription(e.target.value)}
              />
            </div>
          </div>

          <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
            <Button
              type="button"
              variant="outline"
              disabled={updateMutation.isPending}
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={updateMutation.isPending}>
              {updateMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('actions.saveChanges')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
