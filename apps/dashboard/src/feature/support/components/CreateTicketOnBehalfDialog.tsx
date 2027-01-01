import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { toast } from '#/components/ui/toast'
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
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Textarea } from '#/components/ui/textarea'
import { Spinner } from '#/components/ui/spinner'
import { ExistingUserCombobox } from '#/feature/tenants/components/ExistingUserCombobox'
import { useTenants } from '#/feature/tenants/hooks/use-tenants'
import {
  useCreateSupportTicket,
  useSupportCategories,
} from '../hooks/use-support'
import type { TicketPriority } from '../types/support-types'

interface CreateTicketOnBehalfDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  onCreated?: (ticketId: string) => void
}

export function CreateTicketOnBehalfDialog({
  open,
  onOpenChange,
  onCreated,
}: CreateTicketOnBehalfDialogProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')
  const { data: categories = [] } = useSupportCategories(false, open)
  const { data: tenantsData } = useTenants({ pageSize: 50 }, open)
  const tenants = tenantsData?.items ?? []
  const createTicket = useCreateSupportTicket()

  const [ownerUserId, setOwnerUserId] = useState('')
  const [subject, setSubject] = useState('')
  const [description, setDescription] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [priority, setPriority] = useState<TicketPriority>('Medium')
  const [tenantId, setTenantId] = useState('')
  const [overrideAbuseLimits, setOverrideAbuseLimits] = useState(false)
  const [overrideReason, setOverrideReason] = useState('')

  const effectiveCategoryId = categoryId || categories[0]?.id || ''

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!ownerUserId.trim() || !subject.trim() || !description.trim() || !effectiveCategoryId) {
      return
    }
    createTicket.mutate(
      {
        ownerUserId: ownerUserId.trim(),
        subject: subject.trim(),
        description: description.trim(),
        categoryId: effectiveCategoryId,
        priority,
        source: 'PlatformAdmin',
        tenantId: tenantId.trim() ? tenantId.trim() : null,
        overrideAbuseLimits,
        overrideReason: overrideAbuseLimits ? overrideReason.trim() : null,
      },
      {
        onSuccess: (created) => {
          toast.add({ title: t('messages.ticketCreated'), type: 'success' })
          setOwnerUserId('')
          setSubject('')
          setDescription('')
          setTenantId('')
          setOverrideAbuseLimits(false)
          setOverrideReason('')
          onOpenChange(false)
          onCreated?.(created.id)
        },
        onError: (err: unknown) => {
          const msg =
            (err as { response?: { data?: { message?: string } } }).response
              ?.data?.message ?? 'Failed to create ticket.'
          toast.add({ title: msg, type: 'error' })
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{t('dialogs.createTitle')}</DialogTitle>
          <DialogDescription>{t('dialogs.createSubtitle')}</DialogDescription>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="ticket-owner">{t('dialogs.ownerUser')}</Label>
            <ExistingUserCombobox
              id="ticket-owner"
              value={ownerUserId}
              onValueChange={setOwnerUserId}
              enabled={open}
              placeholder={t('dialogs.ownerUserPlaceholder')}
            />
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label>{t('dialogs.category')}</Label>
              <Select
                value={effectiveCategoryId}
                onValueChange={(v) => setCategoryId(v ?? '')}
              >
                <SelectTrigger className="w-full">
                  <SelectValue>
                    {(() => {
                      const selected = categories.find(
                        (c) => c.id === effectiveCategoryId,
                      )
                      return selected
                        ? isArabic
                          ? selected.nameAr
                          : selected.nameEn
                        : t('dialogs.category')
                    })()}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {categories.map((c) => (
                    <SelectItem key={c.id} value={c.id}>
                      {isArabic ? c.nameAr : c.nameEn}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label>{t('dialogs.priority')}</Label>
              <Select
                value={priority}
                onValueChange={(v) => setPriority(v as TicketPriority)}
              >
                <SelectTrigger className="w-full">
                  <SelectValue>{t(`priority.${priority}`)}</SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {(['Low', 'Medium', 'High', 'Urgent'] as TicketPriority[]).map(
                    (p) => (
                      <SelectItem key={p} value={p}>
                        {t(`priority.${p}`)}
                      </SelectItem>
                    ),
                  )}
                </SelectContent>
              </Select>
            </div>
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="ticket-subject">{t('dialogs.subject')}</Label>
            <Input
              id="ticket-subject"
              value={subject}
              onChange={(e) => setSubject(e.target.value)}
              required
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="ticket-description">
              {t('dialogs.description')}
            </Label>
            <Textarea
              id="ticket-description"
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              rows={4}
              required
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="ticket-tenant">{t('dialogs.tenant')}</Label>
            <Select
              value={tenantId || 'none'}
              onValueChange={(v) => setTenantId(v && v !== 'none' ? v : '')}
            >
              <SelectTrigger id="ticket-tenant" className="w-full">
                <SelectValue>
                  {tenantId
                    ? (tenants.find((tn) => tn.id === tenantId)?.name ??
                      tenantId)
                    : '—'}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="none">—</SelectItem>
                {tenants.map((tn) => (
                  <SelectItem key={tn.id} value={tn.id}>
                    {tn.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-2 rounded-lg border p-3">
            <label className="flex items-center gap-2 text-sm">
              <Checkbox
                checked={overrideAbuseLimits}
                onCheckedChange={(checked) =>
                  setOverrideAbuseLimits(Boolean(checked))
                }
              />
              <span>{t('dialogs.overrideAbuseLimits')}</span>
            </label>
            {overrideAbuseLimits && (
              <Input
                value={overrideReason}
                onChange={(e) => setOverrideReason(e.target.value)}
                placeholder={t('dialogs.overrideReason')}
                required
              />
            )}
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={createTicket.isPending}
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="submit"
              disabled={createTicket.isPending || !ownerUserId.trim()}
            >
              {createTicket.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.newTicket')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
