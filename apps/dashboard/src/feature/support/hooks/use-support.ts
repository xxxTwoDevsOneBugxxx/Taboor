import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { supportApi } from '../api/support-api'
import type {
  AgentPresenceStatus,
  SupportSettingsDto,
  SupportTicketsFilter,
  TicketLinkEntityType,
  TicketPriority,
  TicketSource,
  TicketStatus,
} from '../types/support-types'

export const supportKeys = {
  all: ['support'] as const,
  tickets: (filter: SupportTicketsFilter) =>
    [...supportKeys.all, 'tickets', filter] as const,
  ticketDetail: (id: string) => [...supportKeys.all, 'detail', id] as const,
  messages: (id: string) => [...supportKeys.all, 'messages', id] as const,
  categories: (includeInactive = true) =>
    [...supportKeys.all, 'categories', includeInactive] as const,
  teams: () => [...supportKeys.all, 'teams'] as const,
  agents: () => [...supportKeys.all, 'agents'] as const,
  myPresence: () => [...supportKeys.all, 'my-presence'] as const,
  canned: () => [...supportKeys.all, 'canned'] as const,
  savedViews: () => [...supportKeys.all, 'saved-views'] as const,
  settings: () => [...supportKeys.all, 'settings'] as const,
  reports: (params: { preset?: string; startDate?: string; endDate?: string }) =>
    [...supportKeys.all, 'reports', params] as const,
}

export function useSupportTickets(
  filter: SupportTicketsFilter,
  enabled = true,
) {
  return useQuery({
    queryKey: supportKeys.tickets(filter),
    queryFn: () => supportApi.getTickets(filter),
    enabled,
  })
}

export function useSupportTicketDetail(id: string | null, enabled = true) {
  return useQuery({
    queryKey: supportKeys.ticketDetail(id ?? ''),
    queryFn: () => supportApi.getTicketById(id!),
    enabled: Boolean(id) && enabled,
  })
}

export function useSupportMessages(ticketId: string | null, enabled = true) {
  return useQuery({
    queryKey: supportKeys.messages(ticketId ?? ''),
    queryFn: () => supportApi.getMessages(ticketId!),
    enabled: Boolean(ticketId) && enabled,
  })
}

export function useSupportCategories(includeInactive = true, enabled = true) {
  return useQuery({
    queryKey: supportKeys.categories(includeInactive),
    queryFn: () => supportApi.getCategories(includeInactive),
    enabled,
  })
}

export function useSupportTeams(enabled = true) {
  return useQuery({
    queryKey: supportKeys.teams(),
    queryFn: () => supportApi.getTeams(),
    enabled,
  })
}

export function useSupportAgents(enabled = true) {
  return useQuery({
    queryKey: supportKeys.agents(),
    queryFn: () => supportApi.getAgents(),
    enabled,
  })
}

export function useSupportCannedResponses(enabled = true) {
  return useQuery({
    queryKey: supportKeys.canned(),
    queryFn: () => supportApi.getCannedResponses(),
    enabled,
  })
}

export function useSupportSavedViews(enabled = true) {
  return useQuery({
    queryKey: supportKeys.savedViews(),
    queryFn: () => supportApi.getSavedViews(),
    enabled,
  })
}

export function useSupportSettings(enabled = true) {
  return useQuery({
    queryKey: supportKeys.settings(),
    queryFn: () => supportApi.getSettings(),
    enabled,
  })
}

export function useSupportReports(
  params: { preset?: string; startDate?: string; endDate?: string },
  enabled = true,
) {
  return useQuery({
    queryKey: supportKeys.reports(params),
    queryFn: () => supportApi.getReports(params),
    enabled,
  })
}

export function useCreateSupportTicket() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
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
    }) => supportApi.createTicketOnBehalf(payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.all })
    },
  })
}

export function useSendSupportMessage(ticketId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
      body: string
      isInternalNote: boolean
      replyToMessageId?: string | null
      files?: File[]
      idempotencyKey?: string
    }) => supportApi.sendMessage(ticketId, payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.messages(ticketId) })
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useMarkTicketRead() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (ticketId: string) => supportApi.markRead(ticketId),
    onSuccess: (_data, ticketId) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useClaimTicket() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      concurrencyStamp,
    }: {
      ticketId: string
      concurrencyStamp: string
    }) => supportApi.claimTicket(ticketId, concurrencyStamp),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useAssignTicket() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      teamId,
      agentId,
      concurrencyStamp,
    }: {
      ticketId: string
      teamId: string | null
      agentId: string | null
      concurrencyStamp: string
    }) =>
      supportApi.assignTicket(ticketId, { teamId, agentId, concurrencyStamp }),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useChangeTicketStatus() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      newStatus,
      reason,
      concurrencyStamp,
    }: {
      ticketId: string
      newStatus: TicketStatus
      reason?: string | null
      concurrencyStamp: string
    }) =>
      supportApi.changeStatus(ticketId, {
        newStatus,
        reason,
        concurrencyStamp,
      }),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useChangeTicketPriority() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      newPriority,
      concurrencyStamp,
    }: {
      ticketId: string
      newPriority: TicketPriority
      concurrencyStamp: string
    }) =>
      supportApi.changePriority(ticketId, { newPriority, concurrencyStamp }),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useEscalateTicket() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      targetTeamId,
      targetAgentId,
      reason,
    }: {
      ticketId: string
      targetTeamId: string
      targetAgentId?: string | null
      reason: string
    }) =>
      supportApi.escalateTicket(ticketId, {
        targetTeamId,
        targetAgentId,
        reason,
      }),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
      void qc.invalidateQueries({ queryKey: ['support', 'tickets'] })
    },
  })
}

export function useMergeTickets() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      primaryTicketId,
      secondaryTicketId,
      reason,
    }: {
      primaryTicketId: string
      secondaryTicketId: string
      reason: string
    }) =>
      supportApi.mergeTickets(primaryTicketId, {
        secondaryTicketId,
        reason,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.all })
    },
  })
}

export function useLinkTicketEntity() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      entityType,
      entityId,
      displayLabel,
    }: {
      ticketId: string
      entityType: TicketLinkEntityType
      entityId: string
      displayLabel: string
    }) =>
      supportApi.linkEntity(ticketId, { entityType, entityId, displayLabel }),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
    },
  })
}

export function useLinkRelatedTicket() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      relatedTicketId,
    }: {
      ticketId: string
      relatedTicketId: string
    }) => supportApi.linkRelated(ticketId, relatedTicketId),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
    },
  })
}

export function useArchiveTicket() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      archive,
    }: {
      ticketId: string
      archive: boolean
    }) => supportApi.archiveTicket(ticketId, archive),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.all })
    },
  })
}

export function useRequestTempAccess() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({
      ticketId,
      reason,
      requestedScopes,
      durationMinutes,
    }: {
      ticketId: string
      reason: string
      requestedScopes: string
      durationMinutes: number
    }) =>
      supportApi.requestTempAccess(ticketId, {
        reason,
        requestedScopes,
        durationMinutes,
      }),
    onSuccess: (_d, vars) => {
      void qc.invalidateQueries({
        queryKey: supportKeys.ticketDetail(vars.ticketId),
      })
    },
  })
}

export function useRevokeTempAccess() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (requestId: string) => supportApi.revokeTempAccess(requestId),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.all })
    },
  })
}

export function useMySupportPresence(enabled = true) {
  return useQuery({
    queryKey: supportKeys.myPresence(),
    queryFn: () => supportApi.getMyPresence(),
    enabled,
    staleTime: 15_000,
  })
}

export function useUpdateAgentPresence() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (status: AgentPresenceStatus) =>
      supportApi.updatePresence(status),
    onSuccess: (confirmedStatus) => {
      qc.setQueryData(supportKeys.myPresence(), confirmedStatus)
      void qc.invalidateQueries({ queryKey: supportKeys.agents() })
    },
  })
}

export function useUpdateSupportSettings() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (
      payload: SupportSettingsDto & { expectedConcurrencyStamp?: string | null },
    ) => supportApi.updateSettings(payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.settings() })
    },
  })
}

export function useUpsertSupportCategory() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: supportApi.upsertCategory,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.categories(true) })
      void qc.invalidateQueries({ queryKey: supportKeys.categories(false) })
    },
  })
}

export function useDeleteSupportCategory() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: supportApi.deleteCategory,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.categories(true) })
      void qc.invalidateQueries({ queryKey: supportKeys.categories(false) })
    },
  })
}

export function useUpsertSupportTeam() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: supportApi.upsertTeam,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.teams() })
      void qc.invalidateQueries({ queryKey: supportKeys.agents() })
    },
  })
}

export function useSupportUsersLookup(search = '', enabled = true) {
  return useQuery({
    queryKey: [...supportKeys.all, 'users-lookup', search] as const,
    queryFn: () => supportApi.getUsersLookup(search),
    enabled,
  })
}

export function useUpdateSupportAgent() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (vars: {
      userId: string
      payload: {
        isEligible: boolean
        maxActiveTickets: number
        workingHoursJson?: string | null
        teamIds: string[]
        categoryIds: string[]
      }
    }) => supportApi.updateAgent(vars.userId, vars.payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.agents() })
      void qc.invalidateQueries({ queryKey: supportKeys.teams() })
    },
  })
}

export function useUpsertCannedResponse() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: supportApi.upsertCannedResponse,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.canned() })
    },
  })
}

export function useDeleteCannedResponse() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: supportApi.deleteCannedResponse,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.canned() })
    },
  })
}

export function useCreateSavedView() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: supportApi.createSavedView,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.savedViews() })
    },
  })
}

export function useDeleteSavedView() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => supportApi.deleteSavedView(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: supportKeys.savedViews() })
    },
  })
}
