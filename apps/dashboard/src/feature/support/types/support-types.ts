export type TicketStatus =
  | 'Open'
  | 'InProgress'
  | 'WaitingForCustomer'
  | 'WaitingForInternalTeam'
  | 'Resolved'
  | 'Closed'
  | 'Reopened'

export type TicketPriority = 'Low' | 'Medium' | 'High' | 'Urgent'

export type TicketSource = 'MobileApp' | 'BusinessDashboard' | 'PlatformAdmin'

export type AgentPresenceStatus = 'Available' | 'Busy' | 'Away' | 'Offline'

export type TicketMessageType = 'PublicReply' | 'InternalNote'

export type AttachmentType = 'Image' | 'Document' | 'Video' | 'Audio'

export type TicketLinkEntityType =
  | 'User'
  | 'Tenant'
  | 'Branch'
  | 'Subscription'
  | 'Plan'
  | 'Payment'
  | 'Appointment'
  | 'QueueTicket'

export interface SupportSummaryDto {
  totalTickets: number
  openTickets: number
  unassignedTickets: number
  slaBreachedTickets: number
  resolvedTickets: number
  myTickets: number
  unreadTickets: number
}

export interface SupportTicketListItemDto {
  id: string
  ticketNumber: string
  subject: string
  source: TicketSource
  priority: TicketPriority
  status: TicketStatus
  categoryId: string
  categoryNameEn: string
  categoryNameAr: string
  ownerUserId: string
  ownerName: string
  ownerEmail: string
  assignedAgentId: string | null
  assignedAgentName: string | null
  assignedTeamId: string | null
  assignedTeamNameEn: string | null
  assignedTeamNameAr: string | null
  tenantId: string | null
  tenantName: string | null
  lastMessagePreview: string | null
  lastMessageIsInternal: boolean
  unreadCount: number
  firstResponseBreached: boolean
  resolutionBreached: boolean
  firstResponseDueAtUtc: string | null
  resolutionDueAtUtc: string | null
  isArchived: boolean
  createdAtUtc: string
  lastActivityAtUtc: string
}

export interface SupportAttachmentDto {
  id: string
  originalFileName: string
  contentType: string
  attachmentType: AttachmentType
  sizeBytes: number
  isRedacted: boolean
  isExpired: boolean
  createdAtUtc: string
}

export interface SupportMessageDto {
  id: string
  ticketId: string
  senderUserId: string
  senderName: string
  senderEmail: string | null
  isStaffSender: boolean
  messageType: TicketMessageType
  body: string
  replyToMessageId: string | null
  isRedacted: boolean
  createdAtUtc: string
  attachments: SupportAttachmentDto[]
}

export interface SupportTicketLinkDto {
  id: string
  entityType: TicketLinkEntityType
  entityId: string
  displayLabel: string
  canNavigate: boolean
  route: string | null
}

export interface SupportRelatedTicketDto {
  id: string
  relatedTicketId: string
  ticketNumber: string
  subject: string
  status: TicketStatus
  relationType: string
}

export interface SupportTempAccessDto {
  id: string
  ticketId: string
  requestingAgentId: string
  requestingAgentName: string
  tenantId: string
  tenantName: string | null
  requestedScopes: string
  reason: string
  durationMinutes: number
  status: string
  requestedAtUtc: string
  reviewedAtUtc: string | null
  expiresAtUtc: string | null
  revokedAtUtc: string | null
  reviewNote: string | null
}

export interface SupportCsatDto {
  id: string
  rating: number
  comment: string | null
  submittedAtUtc: string
}

export interface SupportTimelineItemDto {
  id: string
  eventKey: string
  summary: string
  actorName: string
  occurredAtUtc: string
  isInternalOnly: boolean
}

export interface SupportTicketDetailDto {
  id: string
  ticketNumber: string
  subject: string
  description: string
  source: TicketSource
  priority: TicketPriority
  status: TicketStatus
  categoryId: string
  categoryNameEn: string
  categoryNameAr: string
  ownerUserId: string
  ownerName: string
  ownerEmail: string
  ownerPhone: string | null
  createdByUserId: string
  createdByName: string
  assignedAgentId: string | null
  assignedAgentName: string | null
  assignedTeamId: string | null
  assignedTeamNameEn: string | null
  assignedTeamNameAr: string | null
  tenantId: string | null
  tenantName: string | null
  branchId: string | null
  branchName: string | null
  mergedIntoTicketId: string | null
  isArchived: boolean
  createdAtUtc: string
  lastActivityAtUtc: string
  firstResponseAtUtc: string | null
  resolvedAtUtc: string | null
  closedAtUtc: string | null
  autoCloseAtUtc: string | null
  reopenedAtUtc: string | null
  reopenCount: number
  firstResponseDueAtUtc: string | null
  resolutionDueAtUtc: string | null
  resolutionPausedAtUtc: string | null
  firstResponseBreached: boolean
  resolutionBreached: boolean
  concurrencyStamp: string
  links: SupportTicketLinkDto[]
  relatedTickets: SupportRelatedTicketDto[]
  temporaryAccessRequests: SupportTempAccessDto[]
  csat: SupportCsatDto | null
  timeline: SupportTimelineItemDto[]
}

export interface SupportCategoryDto {
  id: string
  code: string
  nameEn: string
  nameAr: string
  descriptionEn: string | null
  descriptionAr: string | null
  displayOrder: number
  isActive: boolean
  allowMobileApp: boolean
  allowBusinessDashboard: boolean
  allowPlatformAdmin: boolean
}

export interface SupportTeamMemberDto {
  agentUserId: string
  fullName: string
  email: string
  isTeamLead: boolean
}

export interface SupportTeamDto {
  id: string
  code: string
  nameEn: string
  nameAr: string
  descriptionEn: string | null
  descriptionAr: string | null
  isActive: boolean
  workingHoursJson: string | null
  escalationTargetTeamId: string | null
  activeTicketCount?: number
  members: SupportTeamMemberDto[]
  categoryIds: string[]
}

export interface SupportAgentDto {
  userId: string
  fullName: string
  email: string
  isEligible: boolean
  maxActiveTickets: number
  activeTicketCount: number
  presenceStatus: AgentPresenceStatus
  workingHoursJson: string | null
  teamIds: string[]
  categoryIds: string[]
}

export interface SupportCannedResponseDto {
  id: string
  ownerUserId: string | null
  isShared: boolean
  categoryId: string | null
  titleEn: string
  titleAr: string
  bodyEn: string
  bodyAr: string
  isActive: boolean
}

export interface SupportSavedViewDto {
  id: string
  name: string
  filtersJson: string
  preferredView: 'Inbox' | 'Table'
  isDefault: boolean
}

export interface SupportSettingsDto {
  autoCloseResolvedHours: number
  archiveAfterClosedDays: number
  attachmentRetentionDays: number
  autoAssignmentEnabled: boolean
  timezoneId: string
  workingHoursJson: string
  holidaysJson: string
  slaTargetsJson: string
  slaWarningThresholdPercent: number
  autoEscalationEnabled: boolean
  maxImageMb: number
  maxDocumentMb: number
  maxVideoMb: number
  maxAudioMb: number
  maxAttachmentsPerMessage: number
  maxNewTicketsPerDay: number
  maxSimultaneousActiveTickets: number
  maxMessagesPerMinute: number
  maxMessageLength: number
  maxSubjectLength: number
  csatEnabled: boolean
  csatWindowDays: number
  maxTempAccessHours: number
  inAppNotificationsEnabled: boolean
  emailNotificationsEnabled: boolean
  suppressEmailWhenViewing: boolean
  concurrencyStamp: string
}

export interface SupportDistributionItem {
  key: string
  labelEn: string
  labelAr: string
  count: number
  filterValue?: string | null
}

export interface SupportReportDto {
  totalTickets: number
  openTickets: number
  unassignedTickets?: number
  resolvedTickets?: number
  resolutionRatePercent: number | null
  avgFirstResponseMinutes: number | null
  avgResolutionMinutes?: number | null
  avgResolutionHours?: number | null
  slaCompliancePercent: number | null
  slaBreaches?: number
  reopenRatePercent?: number | null
  firstResponseBreaches?: number
  resolutionBreaches?: number
  csatResponseCount?: number
  feedbackResponseRatePercent?: number | null
  csatAverage: number | null
  previousTotalTickets?: number | null
  previousResolutionRatePercent?: number | null
  previousSlaCompliancePercent?: number | null
  previousAvgFirstResponseMinutes?: number | null
  previousCsatAverage?: number | null
  canCompare?: boolean
  periodStartUtc?: string | null
  periodEndUtc?: string | null
  timeZoneId?: string
  byStatus: SupportDistributionItem[]
  byPriority: SupportDistributionItem[]
  byCategory: SupportDistributionItem[]
  bySource: SupportDistributionItem[]
  teams: {
    teamId: string
    teamNameEn: string
    teamNameAr: string
    totalTickets: number
    resolvedTickets: number
    activeTickets?: number
    slaCompliancePercent?: number | null
  }[]
  agents: {
    agentUserId: string
    agentName: string
    activeTickets: number
    resolvedTickets: number
    assignedTickets?: number
    teamNameEn?: string | null
    teamNameAr?: string | null
    avgFirstResponseMinutes?: number | null
    avgResolutionMinutes?: number | null
    slaCompliancePercent?: number | null
    csatAverage?: number | null
  }[]
  volumeTrend?: {
    bucketKey: string
    labelEn: string
    labelAr: string
    createdCount: number
    resolvedCount: number
  }[]
  slaTrend?: {
    bucketKey: string
    labelEn: string
    labelAr: string
    firstResponseCompliancePercent: number | null
    resolutionCompliancePercent: number | null
    overallCompliancePercent: number | null
    obligationCount: number
  }[]
  peakHours?: { hourCairo: number; count: number }[]
  peakHeatmap?: { dayOfWeek: number; hourCairo: number; count: number }[]
  csatDistribution?: { rating: number; count: number }[]
  csatTrend?: { dateLabel: string; averageRating: number; responses: number }[]
}

export interface SupportPagedResult<T> {
  items: T[]
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface SupportTicketsFilter {
  quickView?: string
  search?: string
  status?: TicketStatus
  priority?: TicketPriority
  categoryId?: string
  source?: TicketSource
  assignedAgentId?: string
  assignedTeamId?: string
  slaBreached?: boolean
  unreadOnly?: boolean
  includeArchived?: boolean
  archivedOnly?: boolean
  sortBy?: string
  sortDescending?: boolean
  pageNumber?: number
  pageSize?: number
}
