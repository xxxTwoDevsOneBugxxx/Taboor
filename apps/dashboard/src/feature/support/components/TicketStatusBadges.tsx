import { AlertTriangleIcon, ClockIcon, PauseCircleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { cn } from '#/lib/utils'
import type {
  TicketPriority,
  TicketSource,
  TicketStatus,
} from '../types/support-types'

const STATUS_STYLES: Record<TicketStatus, string> = {
  Open: 'bg-primary/15 text-primary border-primary/30',
  InProgress: 'bg-indigo-500/15 text-indigo-700 border-indigo-500/30 dark:text-indigo-300',
  WaitingForCustomer:
    'bg-amber-500/15 text-amber-700 border-amber-500/30 dark:text-amber-300',
  WaitingForInternalTeam:
    'bg-sky-500/15 text-sky-700 border-sky-500/30 dark:text-sky-300',
  Resolved:
    'bg-emerald-500/15 text-emerald-700 border-emerald-500/30 dark:text-emerald-300',
  Closed: 'bg-muted text-muted-foreground border-border',
  Reopened: 'bg-rose-500/15 text-rose-700 border-rose-500/30 dark:text-rose-300',
}

const PRIORITY_STYLES: Record<TicketPriority, string> = {
  Low: 'bg-muted text-muted-foreground border-border',
  Medium: 'bg-secondary text-secondary-foreground border-border',
  High: 'bg-amber-500/15 text-amber-700 border-amber-500/30 dark:text-amber-300',
  Urgent: 'bg-rose-600/15 text-rose-700 border-rose-600/30 dark:text-rose-300 font-semibold',
}

export function TicketStatusBadge({ status }: { status: TicketStatus }) {
  const { t } = useTranslation('support')
  return (
    <Badge
      variant="outline"
      className={cn('text-[11px] font-medium', STATUS_STYLES[status])}
    >
      {t(`status.${status}`)}
    </Badge>
  )
}

export function TicketPriorityBadge({
  priority,
}: {
  priority: TicketPriority
}) {
  const { t } = useTranslation('support')
  return (
    <Badge
      variant="outline"
      className={cn('text-[11px] font-medium', PRIORITY_STYLES[priority])}
    >
      {t(`priority.${priority}`)}
    </Badge>
  )
}

export function TicketSourceBadge({ source }: { source: TicketSource }) {
  const { t } = useTranslation('support')
  return (
    <Badge variant="secondary" className="text-[11px] font-normal">
      {t(`source.${source}`)}
    </Badge>
  )
}

export function TicketSlaBadge({
  firstResponseBreached,
  resolutionBreached,
  isSlaPaused,
}: {
  firstResponseBreached: boolean
  resolutionBreached: boolean
  isSlaPaused: boolean
}) {
  const { t } = useTranslation('support')
  if (firstResponseBreached || resolutionBreached) {
    return (
      <Badge
        variant="outline"
        className="border-rose-500/40 bg-rose-500/15 text-[11px] text-rose-700 dark:text-rose-300"
      >
        <AlertTriangleIcon className="me-1 size-3" />
        {t('summary.slaBreached')}
      </Badge>
    )
  }
  if (isSlaPaused) {
    return (
      <Badge
        variant="outline"
        className="border-amber-500/40 bg-amber-500/15 text-[11px] text-amber-700 dark:text-amber-300"
      >
        <PauseCircleIcon className="me-1 size-3" />
        {t('details.paused')}
      </Badge>
    )
  }
  return (
    <Badge variant="outline" className="text-muted-foreground text-[11px]">
      <ClockIcon className="me-1 size-3" />
      SLA
    </Badge>
  )
}
