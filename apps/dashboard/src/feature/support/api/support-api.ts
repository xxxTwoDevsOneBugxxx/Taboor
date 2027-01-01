import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  AgentPresenceStatus,
  SupportAgentDto,
  SupportAttachmentDto,
  SupportCannedResponseDto,
  SupportCategoryDto,
  SupportMessageDto,
  SupportPagedResult,
  SupportReportDto,
  SupportSavedViewDto,
  SupportSettingsDto,
  SupportSummaryDto,
  SupportTeamDto,
  SupportTicketDetailDto,
  SupportTicketListItemDto,
  SupportTicketsFilter,
  TicketLinkEntityType,
  TicketPriority,
  TicketSource,
  TicketStatus,
} from '../types/support-types'

export const supportApi = {
  getTickets: async (
    filter: SupportTicketsFilter = {},
  ): Promise<{
    summary: SupportSummaryDto
    tickets: SupportPagedResult<SupportTicketListItemDto>
  }> => {
    const normalizedQuickView =
      filter.quickView === 'MyTickets'
        ? 'my'
        : filter.quickView === 'Unassigned'
          ? 'unassigned'
          : filter.quickView
    const params: SupportTicketsFilter = normalizedQuickView
      ? { ...filter, quickView: normalizedQuickView }
      : filter
    const res = await apiClient.get<
      ApiResponse<{
        summary: SupportSummaryDto
        tickets: SupportPagedResult<SupportTicketListItemDto>
      }>
    >('/platform/support/tickets', { params })
    return res.data.data
  },

  getTicketById: async (id: string): Promise<SupportTicketDetailDto> => {
    const res = await apiClient.get<ApiResponse<SupportTicketDetailDto>>(
      `/platform/support/tickets/${id}`,
    )
    return res.data.data
  },

  createTicketOnBehalf: async (payload: {
    ownerUserId: string
    subject: string
    description: string
    categoryId: string
    priority: TicketPriority
    source?: TicketSource
    tenantId?: string | null
    branchId?: string | null
    overrideAbuseLimits?: boolean
    overrideReason?: string | null
  }): Promise<SupportTicketDetailDto> => {
    const res = await apiClient.post<ApiResponse<SupportTicketDetailDto>>(
      '/platform/support/tickets',
      payload,
    )
    return res.data.data
  },

  getMessages: async (
    ticketId: string,
    beforeUtc?: string,
    limit = 50,
  ): Promise<{ messages: SupportMessageDto[]; hasMore: boolean }> => {
    const res = await apiClient.get<
      ApiResponse<{ messages: SupportMessageDto[]; hasMore: boolean }>
    >(`/platform/support/tickets/${ticketId}/messages`, {
      params: { beforeUtc, limit },
    })
    return res.data.data
  },

  syncTicket: async (
    ticketId: string,
    sinceUtc?: string,
  ): Promise<{
    ticket: SupportTicketDetailDto
    messages: SupportMessageDto[]
  }> => {
    const res = await apiClient.get<
      ApiResponse<{
        ticket: SupportTicketDetailDto
        messages: SupportMessageDto[]
      }>
    >(`/platform/support/tickets/${ticketId}/sync`, {
      params: { sinceUtc },
    })
    return res.data.data
  },

  uploadAttachment: async (
    ticketId: string,
    file: File,
  ): Promise<SupportAttachmentDto> => {
    const form = new FormData()
    form.append('file', file)
    const res = await apiClient.post<ApiResponse<SupportAttachmentDto>>(
      `/support/tickets/${ticketId}/attachments`,
      form,
      { headers: { 'Content-Type': 'multipart/form-data' } },
    )
    return res.data.data
  },

  sendMessage: async (
    ticketId: string,
    payload: {
      body: string
      isInternalNote: boolean
      replyToMessageId?: string | null
      files?: File[]
      idempotencyKey?: string
    },
  ): Promise<SupportMessageDto> => {
    const attachmentIds: string[] = []
    for (const file of payload.files ?? []) {
      const uploaded = await supportApi.uploadAttachment(ticketId, file)
      attachmentIds.push(uploaded.id)
    }

    const res = await apiClient.post<ApiResponse<SupportMessageDto>>(
      `/platform/support/tickets/${ticketId}/messages`,
      {
        messageType: payload.isInternalNote ? 'InternalNote' : 'PublicReply',
        body: payload.body,
        replyToMessageId: payload.replyToMessageId ?? null,
        idempotencyKey:
          payload.idempotencyKey ??
          (typeof crypto !== 'undefined' && 'randomUUID' in crypto
            ? crypto.randomUUID()
            : `${Date.now()}-${Math.random()}`),
        attachmentIds,
      },
    )
    return res.data.data
  },

  markRead: async (ticketId: string): Promise<void> => {
    await apiClient.post(`/platform/support/tickets/${ticketId}/read`, {})
  },

  downloadAttachment: async (
    _ticketId: string,
    attachmentId: string,
    fileName: string,
  ): Promise<void> => {
    const res = await apiClient.get<Blob>(
      `/support/attachments/${attachmentId}`,
      { responseType: 'blob' },
    )
    const url = URL.createObjectURL(res.data)
    const link = document.createElement('a')
    link.href = url
    link.download = fileName
    document.body.appendChild(link)
    link.click()
    link.remove()
    URL.revokeObjectURL(url)
  },

  claimTicket: async (
    ticketId: string,
    concurrencyStamp: string,
  ): Promise<void> => {
    await apiClient.post(`/platform/support/tickets/${ticketId}/claim`, {
      expectedConcurrencyStamp: concurrencyStamp,
    })
  },

  assignTicket: async (
    ticketId: string,
    payload: {
      teamId: string | null
      agentId: string | null
      concurrencyStamp: string
    },
  ): Promise<void> => {
    await apiClient.post(`/platform/support/tickets/${ticketId}/assign`, {
      agentUserId: payload.agentId,
      teamId: payload.teamId,
      expectedConcurrencyStamp: payload.concurrencyStamp,
    })
  },

  changeStatus: async (
    ticketId: string,
    payload: {
      newStatus: TicketStatus
      reason?: string | null
      concurrencyStamp: string
    },
  ): Promise<void> => {
    await apiClient.patch(`/platform/support/tickets/${ticketId}/status`, {
      status: payload.newStatus,
      reason: payload.reason,
      expectedConcurrencyStamp: payload.concurrencyStamp,
    })
  },

  changePriority: async (
    ticketId: string,
    payload: { newPriority: TicketPriority; concurrencyStamp: string },
  ): Promise<void> => {
    await apiClient.patch(
      `/platform/support/tickets/${ticketId}/priority`,
      { priority: payload.newPriority },
    )
  },

  escalateTicket: async (
    ticketId: string,
    payload: {
      targetTeamId: string
      targetAgentId?: string | null
      reason: string
    },
  ): Promise<void> => {
    await apiClient.post(
      `/platform/support/tickets/${ticketId}/escalate`,
      payload,
    )
  },

  mergeTickets: async (
    primaryTicketId: string,
    payload: { secondaryTicketId: string; reason: string },
  ): Promise<void> => {
    await apiClient.post('/platform/support/tickets/merge', {
      primaryTicketId,
      secondaryTicketId: payload.secondaryTicketId,
      reason: payload.reason,
    })
  },

  linkEntity: async (
    ticketId: string,
    payload: {
      entityType: TicketLinkEntityType
      entityId: string
      displayLabel: string
    },
  ): Promise<void> => {
    await apiClient.post(
      `/platform/support/tickets/${ticketId}/links`,
      payload,
    )
  },

  linkRelated: async (
    ticketId: string,
    relatedTicketId: string,
  ): Promise<void> => {
    await apiClient.post(`/platform/support/tickets/${ticketId}/related`, {
      relatedTicketId,
      relationType: 'Related',
    })
  },

  archiveTicket: async (
    ticketId: string,
    archive: boolean,
  ): Promise<void> => {
    await apiClient.patch(
      `/platform/support/tickets/${ticketId}/status`,
      {
        status: archive ? 'Closed' : 'Reopened',
        reason: archive ? 'Archived' : 'Restored',
      },
    )
  },

  requestTempAccess: async (
    ticketId: string,
    payload: {
      reason: string
      requestedScopes: string
      durationMinutes: number
    },
  ): Promise<void> => {
    await apiClient.post(
      `/platform/support/tickets/${ticketId}/temp-access`,
      payload,
    )
  },

  revokeTempAccess: async (requestId: string): Promise<void> => {
    await apiClient.post(`/support/temp-access/${requestId}/revoke`, {})
  },

  getCategories: async (
    includeInactive = true,
  ): Promise<SupportCategoryDto[]> => {
    const res = await apiClient.get<ApiResponse<SupportCategoryDto[]>>(
      '/platform/support/categories',
      { params: { includeInactive } },
    )
    return res.data.data
  },

  upsertCategory: async (payload: {
    id?: string | null
    code: string
    nameEn: string
    nameAr: string
    descriptionEn?: string | null
    descriptionAr?: string | null
    displayOrder: number
    allowMobileApp?: boolean
    allowBusinessDashboard?: boolean
    allowPlatformAdmin?: boolean
    isActive: boolean
  }): Promise<SupportCategoryDto> => {
    const res = await apiClient.post<ApiResponse<SupportCategoryDto>>(
      '/platform/support/categories',
      {
        allowMobileApp: true,
        allowBusinessDashboard: true,
        allowPlatformAdmin: true,
        ...payload,
      },
    )
    return res.data.data
  },

  deleteCategory: async (id: string): Promise<void> => {
    await apiClient.delete(`/platform/support/categories/${id}`)
  },

  getTeams: async (): Promise<SupportTeamDto[]> => {
    const res = await apiClient.get<ApiResponse<SupportTeamDto[]>>(
      '/platform/support/teams',
    )
    return res.data.data
  },

  upsertTeam: async (payload: {
    id?: string | null
    code: string
    nameEn: string
    nameAr: string
    descriptionEn?: string | null
    descriptionAr?: string | null
    isActive: boolean
    workingHoursJson?: string | null
    escalationTargetTeamId?: string | null
    memberUserIds?: string[]
    categoryIds?: string[]
  }): Promise<SupportTeamDto> => {
    const res = await apiClient.post<ApiResponse<SupportTeamDto>>(
      '/platform/support/teams',
      {
        memberUserIds: [],
        categoryIds: [],
        ...payload,
      },
    )
    return res.data.data
  },

  getAgents: async (): Promise<SupportAgentDto[]> => {
    const res = await apiClient.get<ApiResponse<SupportAgentDto[]>>(
      '/platform/support/agents',
    )
    return res.data.data
  },

  updateAgent: async (
    userId: string,
    payload: {
      isEligible: boolean
      maxActiveTickets: number
      workingHoursJson?: string | null
      teamIds: string[]
      categoryIds: string[]
    },
  ): Promise<void> => {
    await apiClient.put(`/platform/support/agents/${userId}`, payload)
  },

  getMyPresence: async (): Promise<AgentPresenceStatus> => {
    const res = await apiClient.get<ApiResponse<AgentPresenceStatus>>(
      '/platform/support/presence/me',
    )
    return res.data.data
  },

  updatePresence: async (
    status: AgentPresenceStatus,
  ): Promise<AgentPresenceStatus> => {
    const res = await apiClient.put<ApiResponse<AgentPresenceStatus>>(
      '/platform/support/presence',
      { status },
    )
    return res.data.data
  },

  getCannedResponses: async (): Promise<SupportCannedResponseDto[]> => {
    const res = await apiClient.get<ApiResponse<SupportCannedResponseDto[]>>(
      '/platform/support/canned-responses',
    )
    return res.data.data
  },

  upsertCannedResponse: async (payload: {
    id?: string | null
    titleEn: string
    titleAr: string
    bodyEn: string
    bodyAr: string
    categoryId?: string | null
    isShared: boolean
    isActive: boolean
  }): Promise<SupportCannedResponseDto> => {
    const res = await apiClient.post<ApiResponse<SupportCannedResponseDto>>(
      '/platform/support/canned-responses',
      payload,
    )
    return res.data.data
  },

  deleteCannedResponse: async (id: string): Promise<void> => {
    await apiClient.delete(`/platform/support/canned-responses/${id}`)
  },

  getSavedViews: async (): Promise<SupportSavedViewDto[]> => {
    const res = await apiClient.get<ApiResponse<SupportSavedViewDto[]>>(
      '/platform/support/saved-views',
    )
    return res.data.data
  },

  createSavedView: async (payload: {
    name: string
    filtersJson: string
    preferredView: 'Inbox' | 'Table'
    isDefault: boolean
  }): Promise<SupportSavedViewDto> => {
    const res = await apiClient.post<ApiResponse<SupportSavedViewDto>>(
      '/platform/support/saved-views',
      payload,
    )
    return res.data.data
  },

  deleteSavedView: async (id: string): Promise<void> => {
    await apiClient.delete(`/platform/support/saved-views/${id}`)
  },

  getSettings: async (): Promise<SupportSettingsDto> => {
    const res = await apiClient.get<ApiResponse<SupportSettingsDto>>(
      '/platform/support/settings',
    )
    return res.data.data
  },

  getUsersLookup: async (
    search = '',
  ): Promise<Array<{ id: string; fullName: string; email: string }>> => {
    const res = await apiClient.get<
      ApiResponse<Array<{ id: string; fullName: string; email: string }>>
    >('/platform/support/users-lookup', {
      params: search ? { search } : undefined,
    })
    return res.data.data
  },

  updateSettings: async (
    payload: SupportSettingsDto & { expectedConcurrencyStamp?: string | null },
  ): Promise<SupportSettingsDto> => {
    const res = await apiClient.put<ApiResponse<SupportSettingsDto>>(
      '/platform/support/settings',
      payload,
    )
    return res.data.data
  },

  getReports: async (params: {
    preset?: string
    startDate?: string
    endDate?: string
  }): Promise<SupportReportDto> => {
    const res = await apiClient.get<ApiResponse<SupportReportDto>>(
      '/platform/support/reports',
      { params },
    )
    return res.data.data
  },
}
