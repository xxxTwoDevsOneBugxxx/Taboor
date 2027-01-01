import type { TFunction } from 'i18next'
import type { SupportTimelineItemDto } from '../types/support-types'

const ACTION_MAP: Record<string, string> = {
  'Support.TicketCreated': 'timelineEvents.ticketCreated',
  'Support.TicketClaimed': 'timelineEvents.ticketClaimed',
  'Support.TicketAssigned': 'timelineEvents.ticketAssigned',
  'Support.TicketUnassigned': 'timelineEvents.ticketUnassigned',
  'Support.PriorityChanged': 'timelineEvents.priorityChanged',
  'Support.CategoryChanged': 'timelineEvents.categoryChanged',
  'Support.TicketEscalated': 'timelineEvents.ticketEscalated',
  'Support.AutoEscalatedOnSlaBreach': 'timelineEvents.autoEscalatedOnSlaBreach',
  'Support.TicketsMerged': 'timelineEvents.ticketsMerged',
  'Support.RelatedTicketLinked': 'timelineEvents.relatedTicketLinked',
  'Support.TicketAutoClosed': 'timelineEvents.ticketAutoClosed',
  'Support.TicketArchived': 'timelineEvents.ticketArchived',
  'Support.FirstResponseSlaBreached': 'timelineEvents.firstResponseSlaBreached',
  'Support.ResolutionSlaBreached': 'timelineEvents.resolutionSlaBreached',
  'Support.ContentRedacted': 'timelineEvents.contentRedacted',
  'Support.TempAccessRequested': 'timelineEvents.tempAccessRequested',
  'Support.TempAccessApproved': 'timelineEvents.tempAccessApproved',
  'Support.TempAccessDenied': 'timelineEvents.tempAccessDenied',
  'Support.TempAccessRevoked': 'timelineEvents.tempAccessRevoked',
  'Support.SettingsUpdated': 'timelineEvents.configUpdated',
}

const EVENT_KEY_MAP: Record<string, string> = {
  'support.ticket_created': 'timelineEvents.ticketCreated',
  'support.ticket_status_changed': 'timelineEvents.statusChangedGeneric',
  'support.ticket_priority_changed': 'timelineEvents.priorityChanged',
  'support.ticket_category_changed': 'timelineEvents.categoryChanged',
  'support.ticket_assigned': 'timelineEvents.ticketAssigned',
  'support.ticket_unassigned': 'timelineEvents.ticketUnassigned',
  'support.ticket_transferred': 'timelineEvents.ticketTransferred',
  'support.ticket_escalated': 'timelineEvents.ticketEscalated',
  'support.ticket_sla_breached': 'timelineEvents.slaBreached',
  'support.ticket_resolved': 'timelineEvents.ticketResolved',
  'support.ticket_closed': 'timelineEvents.ticketClosed',
  'support.ticket_reopened': 'timelineEvents.ticketReopened',
  'support.ticket_merged': 'timelineEvents.ticketsMerged',
  'support.ticket_archived': 'timelineEvents.ticketArchived',
  'support.ticket_related_changed': 'timelineEvents.relatedTicketLinked',
  'support.ticket_content_redacted': 'timelineEvents.contentRedacted',
  'support.temp_access_requested': 'timelineEvents.tempAccessRequested',
  'support.temp_access_decided': 'timelineEvents.tempAccessDecided',
  'support.temp_access_revoked': 'timelineEvents.tempAccessRevoked',
  'support.temp_access_used': 'timelineEvents.tempAccessUsed',
  'support.config_updated': 'timelineEvents.configUpdated',
}

const KNOWN_STATUSES = new Set([
  'Open',
  'InProgress',
  'WaitingForCustomer',
  'WaitingForInternalTeam',
  'Resolved',
  'Closed',
  'Reopened',
])

export function resolveSupportTimelineSummary(
  ev: Pick<SupportTimelineItemDto, 'eventKey' | 'summary'>,
  t: TFunction<'support'>,
): string {
  const rawSummary = ev.summary.trim()
  const rawEventKey = ev.eventKey.trim()

  if (rawSummary.startsWith('Support.StatusChanged.')) {
    const statusKey = rawSummary.slice('Support.StatusChanged.'.length)
    if (KNOWN_STATUSES.has(statusKey)) {
      return t('timelineEvents.statusChanged', {
        status: t(`status.${statusKey}`),
      })
    }
    return t('timelineEvents.statusChangedGeneric')
  }

  if (rawSummary in ACTION_MAP) {
    return t(ACTION_MAP[rawSummary])
  }

  if (rawEventKey in EVENT_KEY_MAP) {
    return t(EVENT_KEY_MAP[rawEventKey])
  }

  // Safe localized fallback if an unknown raw identifier key is ever received
  if (
    rawSummary === '' ||
    rawSummary.startsWith('Support.') ||
    rawSummary.startsWith('support.')
  ) {
    return t('timelineEvents.unknownEvent')
  }

  return rawSummary
}
