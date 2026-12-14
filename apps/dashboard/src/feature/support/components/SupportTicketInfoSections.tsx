import { useEffect, useState } from 'react'
import { Link } from '@tanstack/react-router'
import {
  Building2Icon,
  CheckCircle2Icon,
  CheckIcon,
  ChevronDownIcon,
  ClockIcon,
  CopyIcon,
  ExternalLinkIcon,
  GitBranchIcon,
  HistoryIcon,
  KeyRoundIcon,
  Link2Icon,
  MailIcon,
  PauseCircleIcon,
  PhoneIcon,
  SearchIcon,
  ShieldAlertIcon,
  StarIcon,
  TagIcon,
  UserIcon,
  UsersIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { formatLocalDateTime, parseUtcDate } from '#/lib/date-format'
import { cn } from '#/lib/utils'
import {
  useAssignTicket,
  useChangeTicketPriority,
  useChangeTicketStatus,
  useRevokeTempAccess,
  useSupportAgents,
  useSupportTeams,
} from '../hooks/use-support'
import type {
  SupportTicketDetailDto,
  TicketPriority,
  TicketStatus,
} from '../types/support-types'
import { resolveSupportTimelineSummary } from '../utils/timeline-localization'

interface SupportTicketInfoSectionsProps {
  ticket: SupportTicketDetailDto
  canChangeStatus: boolean
  canChangePriority: boolean
  canAssign: boolean
  onSelectRelatedTicket?: (ticketId: string) => void
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'U'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

function computeElapsedPercent(
  startIso: string,
  dueIso: string | null,
): number | null {
  if (!dueIso) return null
  const start = parseUtcDate(startIso).getTime()
  const due = parseUtcDate(dueIso).getTime()
  const total = due - start
  if (total <= 0) return null
  const elapsed = Date.now() - start
  return Math.max(0, Math.min(100, Math.round((elapsed / total) * 100)))
}

function InfoSection({
  icon,
  title,
  defaultOpen = true,
  children,
}: {
  icon: React.ReactNode
  title: string
  defaultOpen?: boolean
  children: React.ReactNode
}) {
  const [open, setOpen] = useState(defaultOpen)
  return (
    <div className="border-b border-border py-4.5 last:border-b-0">
      <button
        type="button"
        onClick={() => setOpen((v) => !v)}
        className="flex w-full items-center justify-between gap-2 text-start text-[15px] font-semibold text-foreground"
      >
        <span className="flex items-center gap-2.5">
          <span className="text-foreground/75">{icon}</span>
          <span>{title}</span>
        </span>
        <ChevronDownIcon
          className={cn(
            'size-4 shrink-0 text-foreground/70 transition-transform',
            open ? 'rotate-180' : '',
          )}
        />
      </button>
      {open && <div className="mt-3.5 space-y-3.5 text-sm">{children}</div>}
    </div>
  )
}

export function SupportTicketInfoSections({
  ticket,
  canChangeStatus,
  canChangePriority,
  canAssign,
  onSelectRelatedTicket,
}: SupportTicketInfoSectionsProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')

  const changeStatus = useChangeTicketStatus()
  const changePriority = useChangeTicketPriority()
  const assignTicket = useAssignTicket()
  const revokeTempAccess = useRevokeTempAccess()

  const { data: teams = [], isLoading: teamsLoading } =
    useSupportTeams(canAssign)
  const { data: agents = [], isLoading: agentsLoading } =
    useSupportAgents(canAssign)

  const [draftTeamId, setDraftTeamId] = useState<string | null>(
    ticket.assignedTeamId,
  )
  const [draftAgentId, setDraftAgentId] = useState<string | null>(
    ticket.assignedAgentId,
  )
  const [teamOpen, setTeamOpen] = useState(false)
  const [agentOpen, setAgentOpen] = useState(false)
  const [teamSearch, setTeamSearch] = useState('')
  const [agentSearch, setAgentSearch] = useState('')
  const [copiedField, setCopiedField] = useState<'email' | 'phone' | null>(null)

  useEffect(() => {
    setDraftTeamId(ticket.assignedTeamId)
    setDraftAgentId(ticket.assignedAgentId)
  }, [ticket.id, ticket.assignedTeamId, ticket.assignedAgentId])

  const assignmentDirty =
    draftTeamId !== ticket.assignedTeamId ||
    draftAgentId !== ticket.assignedAgentId

  const handleCopy = (field: 'email' | 'phone', value: string) => {
    void navigator.clipboard.writeText(value)
    setCopiedField(field)
    toast.add({ title: t('details.copiedValue'), type: 'success' })
    setTimeout(() => setCopiedField(null), 1600)
  }

  const handleApplyAssignment = () => {
    assignTicket.mutate(
      {
        ticketId: ticket.id,
        teamId: draftTeamId,
        agentId: draftAgentId,
        concurrencyStamp: ticket.concurrencyStamp,
      },
      {
        onSuccess: () =>
          toast.add({ title: t('messages.ticketAssigned'), type: 'success' }),
      },
    )
  }

  const userProfileLink = ticket.links.find(
    (l) => l.entityType === 'User' && l.canNavigate && l.route,
  )

  const selectedTeam = teams.find((tm) => tm.id === draftTeamId)
  const selectedAgent = agents.find((ag) => ag.userId === draftAgentId)

  const teamLabel = selectedTeam
    ? isArabic
      ? selectedTeam.nameAr
      : selectedTeam.nameEn
    : ticket.assignedTeamId === draftTeamId && ticket.assignedTeamNameEn
      ? isArabic
        ? ticket.assignedTeamNameAr
        : ticket.assignedTeamNameEn
      : t('dialogs.unassigned')

  const agentLabel = selectedAgent
    ? selectedAgent.fullName
    : ticket.assignedAgentId === draftAgentId && ticket.assignedAgentName
      ? ticket.assignedAgentName
      : t('dialogs.unassigned')

  const filteredTeams = teams.filter((tm) => {
    const q = teamSearch.trim().toLowerCase()
    if (!q) return true
    return (
      tm.nameEn.toLowerCase().includes(q) ||
      tm.nameAr.toLowerCase().includes(q)
    )
  })

  const filteredAgents = agents.filter((ag) => {
    const q = agentSearch.trim().toLowerCase()
    if (!q) return true
    return (
      ag.fullName.toLowerCase().includes(q) ||
      ag.email.toLowerCase().includes(q)
    )
  })

  const firstRespCompleted = Boolean(ticket.firstResponseAtUtc)
  const firstRespPercent = !firstRespCompleted
    ? computeElapsedPercent(ticket.createdAtUtc, ticket.firstResponseDueAtUtc)
    : null

  const resolutionCompleted = Boolean(ticket.resolvedAtUtc || ticket.closedAtUtc)
  const resolutionPaused = Boolean(ticket.resolutionPausedAtUtc)
  const resolutionPercent =
    !resolutionCompleted && !resolutionPaused
      ? computeElapsedPercent(ticket.createdAtUtc, ticket.resolutionDueAtUtc)
      : null

  return (
    <div className="divide-y divide-border">
      {/* 1. Customer Information */}
      <InfoSection
        icon={<UserIcon className="size-4" />}
        title={t('details.customerInfo')}
        defaultOpen
      >
        <div className="flex items-center gap-3.5">
          <div className="bg-primary/10 text-primary flex size-12 shrink-0 items-center justify-center rounded-full text-base font-semibold">
            {getInitials(ticket.ownerName)}
          </div>
          <div className="min-w-0 flex-1 space-y-0.5">
            <div className="flex items-center justify-between gap-2">
              <span className="truncate text-[17px] font-semibold text-foreground">
                {ticket.ownerName}
              </span>
              {userProfileLink?.route && (
                <Link
                  to={userProfileLink.route as never}
                  className="text-primary hover:underline shrink-0"
                  title={userProfileLink.displayLabel}
                >
                  <ExternalLinkIcon className="size-4" />
                </Link>
              )}
            </div>
            {ticket.tenantName && (
              <div className="flex items-center gap-1.5 text-[13px] font-medium text-foreground/75">
                <Building2Icon className="size-4 shrink-0 text-foreground/65" />
                <span className="truncate">{ticket.tenantName}</span>
              </div>
            )}
          </div>
        </div>

        <div className="space-y-2 pt-1 text-[13.5px]">
          <div className="flex items-center justify-between gap-2">
            <div className="flex min-w-0 items-center gap-2.5 text-foreground/75">
              <MailIcon className="size-4 shrink-0" />
              <span dir="ltr" className="truncate font-medium text-foreground">
                {ticket.ownerEmail}
              </span>
            </div>
            <button
              type="button"
              onClick={() => handleCopy('email', ticket.ownerEmail)}
              className="flex size-8 shrink-0 items-center justify-center rounded-md text-foreground/70 transition-colors hover:bg-muted hover:text-foreground"
              title={t('details.copyEmail')}
              aria-label={t('details.copyEmail')}
            >
              {copiedField === 'email' ? (
                <CheckIcon className="size-4 text-emerald-600" />
              ) : (
                <CopyIcon className="size-4" />
              )}
            </button>
          </div>

          {ticket.ownerPhone && (
            <div className="flex items-center justify-between gap-2">
              <div className="flex min-w-0 items-center gap-2.5 text-foreground/75">
                <PhoneIcon className="size-4 shrink-0" />
                <span dir="ltr" className="font-medium text-foreground tabular-nums">
                  {ticket.ownerPhone}
                </span>
              </div>
              <button
                type="button"
                onClick={() => handleCopy('phone', ticket.ownerPhone!)}
                className="flex size-8 shrink-0 items-center justify-center rounded-md text-foreground/70 transition-colors hover:bg-muted hover:text-foreground"
                title={t('details.copyPhone')}
                aria-label={t('details.copyPhone')}
              >
                {copiedField === 'phone' ? (
                  <CheckIcon className="size-4 text-emerald-600" />
                ) : (
                  <CopyIcon className="size-4" />
                )}
              </button>
            </div>
          )}
        </div>
      </InfoSection>

      {/* 2. Ticket Properties */}
      <InfoSection
        icon={<TagIcon className="size-4" />}
        title={t('details.properties')}
        defaultOpen
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <div className="space-y-1.5">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('dialogs.status')}
            </span>
            <Select
              value={ticket.status}
              disabled={!canChangeStatus || changeStatus.isPending}
              onValueChange={(v) => {
                const nextStatus = v as TicketStatus
                const reason =
                  nextStatus === 'Reopened'
                    ? (window.prompt(t('inbox.reopenReason')) ?? undefined)
                    : undefined
                changeStatus.mutate(
                  {
                    ticketId: ticket.id,
                    newStatus: nextStatus,
                    concurrencyStamp: ticket.concurrencyStamp,
                    reason,
                  },
                  {
                    onSuccess: () =>
                      toast.add({
                        title: t('messages.statusUpdated'),
                        type: 'success',
                      }),
                  },
                )
              }}
            >
              <SelectTrigger className="h-10 w-full text-sm font-medium text-foreground">
                <SelectValue>{t(`status.${ticket.status}`)}</SelectValue>
              </SelectTrigger>
              <SelectContent>
                {(
                  [
                    'Open',
                    'InProgress',
                    'WaitingForCustomer',
                    'WaitingForInternalTeam',
                    'Resolved',
                    'Closed',
                    'Reopened',
                  ] as TicketStatus[]
                ).map((st) => (
                  <SelectItem key={st} value={st}>
                    {t(`status.${st}`)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-1.5">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('dialogs.priority')}
            </span>
            <Select
              value={ticket.priority}
              disabled={!canChangePriority || changePriority.isPending}
              onValueChange={(v) => {
                changePriority.mutate({
                  ticketId: ticket.id,
                  newPriority: v as TicketPriority,
                  concurrencyStamp: ticket.concurrencyStamp,
                })
              }}
            >
              <SelectTrigger className="h-10 w-full text-sm font-medium text-foreground">
                <SelectValue>{t(`priority.${ticket.priority}`)}</SelectValue>
              </SelectTrigger>
              <SelectContent>
                {(['Low', 'Medium', 'High', 'Urgent'] as TicketPriority[]).map(
                  (pr) => (
                    <SelectItem key={pr} value={pr}>
                      {t(`priority.${pr}`)}
                    </SelectItem>
                  ),
                )}
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-1">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('details.category')}
            </span>
            <div className="text-sm font-medium text-foreground">
              {isArabic ? ticket.categoryNameAr : ticket.categoryNameEn}
            </div>
          </div>

          <div className="space-y-1">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('dialogs.source')}
            </span>
            <div className="text-sm font-medium text-foreground">
              {t(`source.${ticket.source}`)}
            </div>
          </div>

          <div className="space-y-1">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('details.createdAt')}
            </span>
            <div className="text-[13px] tabular-nums text-foreground/85">
              {formatLocalDateTime(ticket.createdAtUtc, i18n.language)}
            </div>
          </div>

          <div className="space-y-1">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('details.lastActivity')}
            </span>
            <div className="text-[13px] tabular-nums text-foreground/85">
              {formatLocalDateTime(ticket.lastActivityAtUtc, i18n.language)}
            </div>
          </div>
        </div>
      </InfoSection>

      {/* 3. Assignment (Inline Searchable Team & Agent Selectors) */}
      <InfoSection
        icon={<UsersIcon className="size-4" />}
        title={t('details.assignment')}
        defaultOpen
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          {/* Team */}
          <div className="space-y-1.5">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('details.team')}
            </span>
            {canAssign ? (
              <Popover open={teamOpen} onOpenChange={setTeamOpen}>
                <PopoverTrigger
                  render={
                    <Button
                      type="button"
                      variant="outline"
                      className="h-10 w-full justify-between px-3 text-sm font-medium text-foreground"
                    />
                  }
                >
                  <span className="truncate">{teamLabel}</span>
                  <ChevronDownIcon className="size-3.5 shrink-0 opacity-60" />
                </PopoverTrigger>
                <PopoverContent align="start" className="w-60 space-y-2 p-2">
                  <div className="relative">
                    <SearchIcon className="text-muted-foreground pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2" />
                    <Input
                      value={teamSearch}
                      onChange={(e) => setTeamSearch(e.target.value)}
                      placeholder={t('details.searchTeam')}
                      className="h-8 ps-8 text-xs"
                    />
                  </div>
                  <div className="max-h-44 space-y-0.5 overflow-y-auto text-xs">
                    {teamsLoading ? (
                      <div className="flex justify-center py-3">
                        <Spinner className="size-4" />
                      </div>
                    ) : (
                      <>
                        <button
                          type="button"
                          onClick={() => {
                            setDraftTeamId(null)
                            setTeamOpen(false)
                          }}
                          className={cn(
                            'hover:bg-muted flex w-full items-center justify-between rounded px-2 py-1.5 text-start',
                            draftTeamId === null && 'bg-primary/10 font-medium',
                          )}
                        >
                          <span>{t('dialogs.unassigned')}</span>
                          {draftTeamId === null && (
                            <CheckIcon className="size-3.5 text-primary" />
                          )}
                        </button>
                        {filteredTeams.map((tm) => (
                          <button
                            key={tm.id}
                            type="button"
                            onClick={() => {
                              setDraftTeamId(tm.id)
                              setTeamOpen(false)
                            }}
                            className={cn(
                              'hover:bg-muted flex w-full items-center justify-between rounded px-2 py-1.5 text-start',
                              draftTeamId === tm.id &&
                                'bg-primary/10 font-medium',
                            )}
                          >
                            <span className="truncate">
                              {isArabic ? tm.nameAr : tm.nameEn}
                            </span>
                            {draftTeamId === tm.id && (
                              <CheckIcon className="size-3.5 text-primary" />
                            )}
                          </button>
                        ))}
                      </>
                    )}
                  </div>
                </PopoverContent>
              </Popover>
            ) : (
              <div className="text-sm font-medium text-foreground">
                {teamLabel}
              </div>
            )}
          </div>

          {/* Agent */}
          <div className="space-y-1.5">
            <span className="block text-[13px] font-medium text-foreground/80">
              {t('details.agent')}
            </span>
            {canAssign ? (
              <Popover open={agentOpen} onOpenChange={setAgentOpen}>
                <PopoverTrigger
                  render={
                    <Button
                      type="button"
                      variant="outline"
                      className="h-10 w-full justify-between px-3 text-sm font-medium text-foreground"
                    />
                  }
                >
                  <span className="truncate">{agentLabel}</span>
                  <ChevronDownIcon className="size-3.5 shrink-0 opacity-60" />
                </PopoverTrigger>
                <PopoverContent align="start" className="w-64 space-y-2 p-2">
                  <div className="relative">
                    <SearchIcon className="text-muted-foreground pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2" />
                    <Input
                      value={agentSearch}
                      onChange={(e) => setAgentSearch(e.target.value)}
                      placeholder={t('details.searchAgent')}
                      className="h-8 ps-8 text-xs"
                    />
                  </div>
                  <div className="max-h-44 space-y-0.5 overflow-y-auto text-xs">
                    {agentsLoading ? (
                      <div className="flex justify-center py-3">
                        <Spinner className="size-4" />
                      </div>
                    ) : (
                      <>
                        <button
                          type="button"
                          onClick={() => {
                            setDraftAgentId(null)
                            setAgentOpen(false)
                          }}
                          className={cn(
                            'hover:bg-muted flex w-full items-center justify-between rounded px-2 py-1.5 text-start',
                            draftAgentId === null &&
                              'bg-primary/10 font-medium',
                          )}
                        >
                          <span>{t('dialogs.unassigned')}</span>
                          {draftAgentId === null && (
                            <CheckIcon className="size-3.5 text-primary" />
                          )}
                        </button>
                        {filteredAgents.map((ag) => (
                          <button
                            key={ag.userId}
                            type="button"
                            onClick={() => {
                              setDraftAgentId(ag.userId)
                              setAgentOpen(false)
                            }}
                            className={cn(
                              'hover:bg-muted flex w-full items-center justify-between gap-2 rounded px-2 py-1.5 text-start',
                              draftAgentId === ag.userId &&
                                'bg-primary/10 font-medium',
                            )}
                          >
                            <div className="min-w-0">
                              <div className="truncate font-medium">
                                {ag.fullName}
                              </div>
                              <div className="text-muted-foreground truncate text-[11px]">
                                {t(`presence.${ag.presenceStatus}`)}
                              </div>
                            </div>
                            {draftAgentId === ag.userId && (
                              <CheckIcon className="size-3.5 shrink-0 text-primary" />
                            )}
                          </button>
                        ))}
                      </>
                    )}
                  </div>
                </PopoverContent>
              </Popover>
            ) : (
              <div className="text-sm font-medium text-foreground">
                {agentLabel}
              </div>
            )}
          </div>
        </div>

        {canAssign && assignmentDirty && (
          <div className="flex items-center justify-end gap-2 pt-1.5">
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="h-9 px-3.5 text-[13.5px] font-medium"
              disabled={assignTicket.isPending}
              onClick={() => {
                setDraftTeamId(ticket.assignedTeamId)
                setDraftAgentId(ticket.assignedAgentId)
              }}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="button"
              size="sm"
              className="h-9 px-3.5 text-[13.5px] font-medium"
              disabled={assignTicket.isPending}
              onClick={handleApplyAssignment}
            >
              {assignTicket.isPending && <Spinner className="me-1.5 size-3.5" />}
              {t('details.applyAssignment')}
            </Button>
          </div>
        )}
      </InfoSection>

      {/* 4. SLA Tracking */}
      {(ticket.firstResponseDueAtUtc ||
        ticket.resolutionDueAtUtc ||
        ticket.csat) && (
        <InfoSection
          icon={<ClockIcon className="size-4" />}
          title={t('details.sla')}
          defaultOpen
        >
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            {ticket.firstResponseDueAtUtc && (
              <div className="rounded-xl border border-border bg-[#FCFBFA] p-4 dark:bg-background/60">
                <div className="flex items-center justify-between gap-1.5 text-[13.5px] font-semibold text-foreground/85">
                  <span>{t('details.firstResponse')}</span>
                  {firstRespCompleted ? (
                    <CheckCircle2Icon className="size-4 text-emerald-600" />
                  ) : ticket.firstResponseBreached ? (
                    <ShieldAlertIcon className="size-4 text-rose-600" />
                  ) : null}
                </div>
                <div
                  className={cn(
                    'mt-1.5 text-[18px] leading-tight font-bold tabular-nums sm:text-[19px]',
                    ticket.firstResponseBreached
                      ? 'text-rose-600'
                      : firstRespCompleted
                        ? 'text-emerald-700 dark:text-emerald-400'
                        : 'text-emerald-700 dark:text-emerald-400',
                  )}
                >
                  {firstRespCompleted
                    ? t('details.completed')
                    : ticket.firstResponseBreached
                      ? t('details.firstResponseBreached')
                      : t('details.slaOnTrack')}
                </div>
                <div className="mt-1 text-[12.5px] tabular-nums text-foreground/70">
                  {firstRespCompleted && ticket.firstResponseAtUtc
                    ? `${t('details.completedAtLabel')} ${formatLocalDateTime(
                        ticket.firstResponseAtUtc,
                        i18n.language,
                      )}`
                    : `${t('details.duePrefix')} ${formatLocalDateTime(
                        ticket.firstResponseDueAtUtc,
                        i18n.language,
                      )}`}
                </div>
                <div className="bg-muted mt-2.5 h-2 w-full overflow-hidden rounded-full">
                  <div
                    className={cn(
                      'h-full rounded-full transition-all',
                      ticket.firstResponseBreached
                        ? 'bg-rose-500'
                        : firstRespCompleted
                          ? 'bg-emerald-600'
                          : (firstRespPercent ?? 0) >= 90
                            ? 'bg-rose-500'
                            : (firstRespPercent ?? 0) >= 70
                              ? 'bg-amber-500'
                              : 'bg-emerald-600',
                    )}
                    style={{
                      width: `${
                        firstRespCompleted || ticket.firstResponseBreached
                          ? 100
                          : (firstRespPercent ?? 25)
                      }%`,
                    }}
                  />
                </div>
              </div>
            )}

            {ticket.resolutionDueAtUtc && (
              <div className="rounded-xl border border-border bg-[#FCFBFA] p-4 dark:bg-background/60">
                <div className="flex items-center justify-between gap-1.5 text-[13.5px] font-semibold text-foreground/85">
                  <span>{t('details.resolution')}</span>
                  {resolutionCompleted ? (
                    <CheckCircle2Icon className="size-4 text-emerald-600" />
                  ) : resolutionPaused ? (
                    <PauseCircleIcon className="size-4 text-amber-600" />
                  ) : ticket.resolutionBreached ? (
                    <ShieldAlertIcon className="size-4 text-rose-600" />
                  ) : null}
                </div>
                <div
                  className={cn(
                    'mt-1.5 text-[18px] leading-tight font-bold tabular-nums sm:text-[19px]',
                    ticket.resolutionBreached
                      ? 'text-rose-600'
                      : resolutionCompleted
                        ? 'text-emerald-700 dark:text-emerald-400'
                        : resolutionPaused
                          ? 'text-amber-700 dark:text-amber-300'
                          : 'text-emerald-700 dark:text-emerald-400',
                  )}
                >
                  {resolutionCompleted
                    ? t('details.completed')
                    : resolutionPaused
                      ? t('details.paused')
                      : ticket.resolutionBreached
                        ? t('details.resolutionBreached')
                        : t('details.slaOnTrack')}
                </div>
                <div className="mt-1 text-[12.5px] tabular-nums text-foreground/70">
                  {resolutionCompleted &&
                  (ticket.resolvedAtUtc || ticket.closedAtUtc)
                    ? `${t('details.completedAtLabel')} ${formatLocalDateTime(
                        (ticket.resolvedAtUtc ?? ticket.closedAtUtc)!,
                        i18n.language,
                      )}`
                    : `${t('details.duePrefix')} ${formatLocalDateTime(
                        ticket.resolutionDueAtUtc,
                        i18n.language,
                      )}`}
                </div>
                <div className="bg-muted mt-2.5 h-2 w-full overflow-hidden rounded-full">
                  <div
                    className={cn(
                      'h-full rounded-full transition-all',
                      ticket.resolutionBreached
                        ? 'bg-rose-500'
                        : resolutionCompleted
                          ? 'bg-emerald-600'
                          : resolutionPaused
                            ? 'bg-amber-500'
                            : (resolutionPercent ?? 0) >= 90
                              ? 'bg-rose-500'
                              : (resolutionPercent ?? 0) >= 70
                                ? 'bg-amber-500'
                                : 'bg-emerald-600',
                    )}
                    style={{
                      width: `${
                        resolutionCompleted || ticket.resolutionBreached
                          ? 100
                          : (resolutionPercent ?? 25)
                      }%`,
                    }}
                  />
                </div>
              </div>
            )}
          </div>

          {ticket.csat && (
            <div className="flex items-center justify-between rounded-lg border border-border bg-background/60 px-3 py-2 text-xs">
              <span className="text-muted-foreground">{t('details.csat')}</span>
              <span className="inline-flex items-center gap-1 font-semibold text-amber-600">
                <StarIcon className="size-3.5 fill-amber-400 text-amber-500" />
                {ticket.csat.rating}/5
              </span>
            </div>
          )}
        </InfoSection>
      )}

      {/* 5. Linked Records & Related Tickets & Temp Access (only when present) */}
      {(ticket.links.length > 0 ||
        ticket.relatedTickets.length > 0 ||
        ticket.temporaryAccessRequests.length > 0) && (
        <InfoSection
          icon={<Link2Icon className="size-4" />}
          title={`${t('details.linkedEntities')} (${ticket.links.length + ticket.relatedTickets.length})`}
          defaultOpen={false}
        >
          {ticket.links.map((lk) => (
            <div
              key={lk.id}
              className="flex items-center justify-between rounded-lg border bg-background/60 px-3 py-2 text-xs"
            >
              <div className="min-w-0">
                <div className="text-muted-foreground text-[11px]">
                  {lk.entityType}
                </div>
                <div className="truncate font-medium">{lk.displayLabel}</div>
              </div>
              {lk.canNavigate && lk.route && (
                <Link
                  to={lk.route as never}
                  className="text-primary hover:underline shrink-0"
                >
                  <ExternalLinkIcon className="size-3.5" />
                </Link>
              )}
            </div>
          ))}

          {ticket.relatedTickets.map((rt) => (
            <button
              key={rt.id}
              type="button"
              onClick={() => onSelectRelatedTicket?.(rt.relatedTicketId)}
              className="hover:bg-muted flex w-full items-center justify-between rounded-lg border bg-background/60 px-3 py-2 text-start text-xs"
            >
              <span className="inline-flex items-center gap-1.5 font-mono text-primary">
                <GitBranchIcon className="size-3" />
                {rt.ticketNumber}
              </span>
              <span className="truncate ps-2">{rt.subject}</span>
            </button>
          ))}

          {ticket.temporaryAccessRequests.map((ta) => (
            <div
              key={ta.id}
              className="space-y-1.5 rounded-lg border bg-background/60 p-2.5 text-xs"
            >
              <div className="flex items-center justify-between gap-2">
                <span className="inline-flex items-center gap-1.5 font-medium">
                  <KeyRoundIcon className="size-3.5 text-muted-foreground" />
                  {ta.requestedScopes}
                </span>
                <Badge variant="outline" className="text-[11px]">
                  {ta.status}
                </Badge>
              </div>
              {ta.status === 'Approved' && (
                <Button
                  type="button"
                  size="xs"
                  variant="outline"
                  onClick={() => revokeTempAccess.mutate(ta.id)}
                >
                  {t('actions.revokeAccess')}
                </Button>
              )}
            </div>
          ))}
        </InfoSection>
      )}

      {/* 6. Activity Timeline */}
      {ticket.timeline.length > 0 && (
        <InfoSection
          icon={<HistoryIcon className="size-4" />}
          title={`${t('details.timeline')} (${ticket.timeline.length})`}
          defaultOpen
        >
          <div className="relative space-y-4 ps-6 before:absolute before:inset-y-1 before:start-2.5 before:w-px before:bg-border">
            {ticket.timeline.map((ev) => (
              <div key={ev.id} className="relative space-y-1">
                <span className="border-border bg-card text-foreground/70 absolute -start-6 top-0.5 flex size-5 items-center justify-center rounded-full border">
                  <HistoryIcon className="size-3" />
                </span>
                <div className="text-[13.5px] font-medium leading-snug text-foreground">
                  {resolveSupportTimelineSummary(ev, t)}
                </div>
                <div className="flex flex-wrap items-center gap-1.5 text-[12.5px] text-foreground/70">
                  <span>{ev.actorName}</span>
                  <span>·</span>
                  <span className="tabular-nums">
                    {formatLocalDateTime(ev.occurredAtUtc, i18n.language)}
                  </span>
                </div>
              </div>
            ))}
          </div>
        </InfoSection>
      )}
    </div>
  )
}
