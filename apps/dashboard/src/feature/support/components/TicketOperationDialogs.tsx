import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Spinner } from '#/components/ui/spinner'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Dialog,
  DialogContent,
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
import { toast } from '#/components/ui/toast'
import {
  useAssignTicket,
  useCreateSavedView,
  useEscalateTicket,
  useLinkRelatedTicket,
  useLinkTicketEntity,
  useMergeTickets,
  useRequestTempAccess,
  useSupportAgents,
  useSupportTeams,
} from '../hooks/use-support'
import type {
  SupportTicketDetailDto,
  TicketLinkEntityType,
} from '../types/support-types'

export function AssignTicketDialog({
  ticket,
  open,
  onOpenChange,
}: {
  ticket: SupportTicketDetailDto
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')
  const { data: teams = [] } = useSupportTeams(open)
  const { data: agents = [] } = useSupportAgents(open)
  const assign = useAssignTicket()

  const [teamId, setTeamId] = useState<string>(ticket.assignedTeamId ?? 'none')
  const [agentId, setAgentId] = useState<string>(
    ticket.assignedAgentId ?? 'none',
  )

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    assign.mutate(
      {
        ticketId: ticket.id,
        teamId: teamId === 'none' ? null : teamId,
        agentId: agentId === 'none' ? null : agentId,
        concurrencyStamp: ticket.concurrencyStamp,
      },
      {
        onSuccess: () => {
          toast.add({ title: t('messages.ticketAssigned'), type: 'success' })
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{t('dialogs.assignTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.selectTeam')}</Label>
            <Select value={teamId} onValueChange={(v) => setTeamId(v ?? 'none')}>
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="none">{t('dialogs.unassigned')}</SelectItem>
                {teams.map((tm) => (
                  <SelectItem key={tm.id} value={tm.id}>
                    {isArabic ? tm.nameAr : tm.nameEn}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-1.5">
            <Label>{t('dialogs.selectAgent')}</Label>
            <Select
              value={agentId}
              onValueChange={(v) => setAgentId(v ?? 'none')}
            >
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="none">{t('dialogs.unassigned')}</SelectItem>
                {agents.map((ag) => (
                  <SelectItem key={ag.userId} value={ag.userId}>
                    {ag.fullName} ({t(`presence.${ag.presenceStatus}`)})
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={assign.isPending}>
              {assign.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function EscalateTicketDialog({
  ticket,
  open,
  onOpenChange,
}: {
  ticket: SupportTicketDetailDto
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')
  const { data: teams = [] } = useSupportTeams(open)
  const escalate = useEscalateTicket()
  const [teamId, setTeamId] = useState<string>('')
  const [reason, setReason] = useState('')

  const effectiveTeamId = teamId || teams[0]?.id || ''

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!effectiveTeamId || !reason.trim()) return
    escalate.mutate(
      {
        ticketId: ticket.id,
        targetTeamId: effectiveTeamId,
        reason: reason.trim(),
      },
      {
        onSuccess: () => {
          toast.add({ title: t('messages.ticketEscalated'), type: 'success' })
          setReason('')
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{t('dialogs.escalateTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.selectTeam')}</Label>
            <Select
              value={effectiveTeamId}
              onValueChange={(v) => setTeamId(v ?? '')}
            >
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {teams.map((tm) => (
                  <SelectItem key={tm.id} value={tm.id}>
                    {isArabic ? tm.nameAr : tm.nameEn}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1.5">
            <Label>{t('dialogs.escalateReason')}</Label>
            <Textarea
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              rows={3}
              required
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={escalate.isPending}>
              {escalate.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.escalate')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function MergeTicketDialog({
  ticket,
  open,
  onOpenChange,
}: {
  ticket: SupportTicketDetailDto
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t } = useTranslation('support')
  const merge = useMergeTickets()
  const [secondaryTicketId, setSecondaryTicketId] = useState('')
  const [reason, setReason] = useState('')

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!secondaryTicketId.trim() || !reason.trim()) return
    merge.mutate(
      {
        primaryTicketId: ticket.id,
        secondaryTicketId: secondaryTicketId.trim(),
        reason: reason.trim(),
      },
      {
        onSuccess: () => {
          toast.add({ title: t('messages.ticketMerged'), type: 'success' })
          setSecondaryTicketId('')
          setReason('')
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{t('dialogs.mergeTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.mergeTarget')}</Label>
            <Input
              value={secondaryTicketId}
              onChange={(e) => setSecondaryTicketId(e.target.value)}
              placeholder="Secondary Ticket GUID"
              required
            />
          </div>
          <div className="space-y-1.5">
            <Label>{t('dialogs.mergeReason')}</Label>
            <Textarea
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              rows={3}
              required
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={merge.isPending}>
              {merge.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.merge')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function LinkEntityDialog({
  ticketId,
  open,
  onOpenChange,
}: {
  ticketId: string
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t } = useTranslation('support')
  const link = useLinkTicketEntity()
  const [entityType, setEntityType] = useState<TicketLinkEntityType>('Tenant')
  const [entityId, setEntityId] = useState('')
  const [displayLabel, setDisplayLabel] = useState('')

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!entityId.trim()) return
    link.mutate(
      {
        ticketId,
        entityType,
        entityId: entityId.trim(),
        displayLabel: displayLabel.trim() || entityId.trim(),
      },
      {
        onSuccess: () => {
          toast.add({ title: t('messages.entityLinked'), type: 'success' })
          setEntityId('')
          setDisplayLabel('')
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{t('dialogs.linkEntityTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.entityType')}</Label>
            <Select
              value={entityType}
              onValueChange={(v) => setEntityType(v as TicketLinkEntityType)}
            >
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {(
                  [
                    'Tenant',
                    'User',
                    'Branch',
                    'Subscription',
                    'Plan',
                  ] as TicketLinkEntityType[]
                ).map((et) => (
                  <SelectItem key={et} value={et}>
                    {et}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1.5">
            <Label>{t('dialogs.entityId')}</Label>
            <Input
              value={entityId}
              onChange={(e) => setEntityId(e.target.value)}
              required
            />
          </div>
          <div className="space-y-1.5">
            <Label>{t('dialogs.displayLabel')}</Label>
            <Input
              value={displayLabel}
              onChange={(e) => setDisplayLabel(e.target.value)}
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={link.isPending}>
              {link.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function LinkRelatedDialog({
  ticketId,
  open,
  onOpenChange,
}: {
  ticketId: string
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t } = useTranslation('support')
  const linkRelated = useLinkRelatedTicket()
  const [relatedTicketId, setRelatedTicketId] = useState('')

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!relatedTicketId.trim()) return
    linkRelated.mutate(
      { ticketId, relatedTicketId: relatedTicketId.trim() },
      {
        onSuccess: () => {
          toast.add({ title: t('messages.relatedLinked'), type: 'success' })
          setRelatedTicketId('')
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{t('dialogs.linkRelatedTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.relatedTicketNumber')}</Label>
            <Input
              value={relatedTicketId}
              onChange={(e) => setRelatedTicketId(e.target.value)}
              placeholder="Related Ticket GUID"
              required
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={linkRelated.isPending}>
              {linkRelated.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function RequestTempAccessDialog({
  ticketId,
  open,
  onOpenChange,
}: {
  ticketId: string
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t } = useTranslation('support')
  const reqAccess = useRequestTempAccess()
  const [reason, setReason] = useState('')
  const [requestedScopes, setRequestedScopes] = useState('DiagnosticsReadOnly')
  const [durationMinutes, setDurationMinutes] = useState('60')

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!reason.trim()) return
    reqAccess.mutate(
      {
        ticketId,
        reason: reason.trim(),
        requestedScopes,
        durationMinutes: Number(durationMinutes) || 60,
      },
      {
        onSuccess: () => {
          toast.add({
            title: t('messages.tempAccessRequested'),
            type: 'success',
          })
          setReason('')
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{t('dialogs.tempAccessTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.tempAccessScope')}</Label>
            <Select
              value={requestedScopes}
              onValueChange={(v) =>
                setRequestedScopes(v ?? 'DiagnosticsReadOnly')
              }
            >
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="DiagnosticsReadOnly">
                  Diagnostics (Read Only)
                </SelectItem>
                <SelectItem value="ConfigurationSupport">
                  Configuration Support
                </SelectItem>
                <SelectItem value="FullTroubleshooting">
                  Full Troubleshooting
                </SelectItem>
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1.5">
            <Label>{t('dialogs.tempAccessDuration')}</Label>
            <Input
              type="number"
              min={15}
              max={1440}
              value={durationMinutes}
              onChange={(e) => setDurationMinutes(e.target.value)}
            />
          </div>
          <div className="space-y-1.5">
            <Label>{t('dialogs.tempAccessReason')}</Label>
            <Textarea
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              rows={3}
              required
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={reqAccess.isPending}>
              {reqAccess.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function SaveViewDialog({
  filterJson,
  preferredView,
  open,
  onOpenChange,
}: {
  filterJson: string
  preferredView: 'Inbox' | 'Table'
  open: boolean
  onOpenChange: (open: boolean) => void
}) {
  const { t } = useTranslation('support')
  const createView = useCreateSavedView()
  const [name, setName] = useState('')
  const [isDefault, setIsDefault] = useState(false)

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!name.trim()) return
    createView.mutate(
      {
        name: name.trim(),
        filtersJson: filterJson,
        preferredView,
        isDefault,
      },
      {
        onSuccess: () => {
          toast.add({ title: t('messages.viewSaved'), type: 'success' })
          setName('')
          setIsDefault(false)
          onOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-sm">
        <DialogHeader>
          <DialogTitle>{t('dialogs.saveViewTitle')}</DialogTitle>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label>{t('dialogs.viewName')}</Label>
            <Input
              value={name}
              onChange={(e) => setName(e.target.value)}
              required
            />
          </div>
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              checked={isDefault}
              onCheckedChange={(v) => setIsDefault(Boolean(v))}
            />
            <span>{t('dialogs.sharedView')}</span>
          </label>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button type="submit" disabled={createView.isPending}>
              {createView.isPending && <Spinner className="me-1.5 size-4" />}
              {t('actions.save')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
