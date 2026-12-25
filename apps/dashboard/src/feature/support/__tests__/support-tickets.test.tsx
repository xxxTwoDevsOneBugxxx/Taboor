import { beforeEach, describe, expect, it, vi } from 'vitest'
import { HttpResponse, http } from 'msw'
import { act, cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import type * as ReactRouterModule from '@tanstack/react-router'
import {
  PageHeaderSlotProvider,
  usePageHeaderSlot,
} from '#/components/layout/PageHeaderSlot'
import { NotificationBellPopover } from '#/feature/notifications/components/NotificationBellPopover'
import { SupportPresenceControl } from '#/feature/support/components/SupportPresenceControl'
import {
  AssignTicketDialog,
  EscalateTicketDialog,
  LinkEntityDialog,
  LinkRelatedDialog,
  MergeTicketDialog,
  RequestTempAccessDialog,
  SaveViewDialog,
} from '#/feature/support/components/TicketOperationDialogs'
import { SupportInboxList } from '#/feature/support/components/SupportInboxList'
import { SupportTicketInfoSections } from '#/feature/support/components/SupportTicketInfoSections'
import { SupportTableView } from '#/feature/support/components/SupportTableView'
import {
  TicketPriorityBadge,
  TicketSlaBadge,
  TicketSourceBadge,
  TicketStatusBadge,
} from '#/feature/support/components/TicketStatusBadges'
import i18n from '#/lib/i18n'
import { SupportTicketsPage } from '#/routes/_authenticated/_platformAdmin/support-tickets/index'
import { SupportReportsPage } from '#/routes/_authenticated/_platformAdmin/support-tickets/reports'
import { SupportSettingsPage } from '#/routes/_authenticated/_platformAdmin/support-tickets/settings'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import { renderWithProviders } from '#/test/render-with-providers'
import type { SupportTicketDetailDto } from '#/feature/support/types/support-types'

const signalrHandlers: Record<string, (...args: unknown[]) => void> = {}
let onReconnectedCb: (() => void) | null = null
const mockInvoke = vi.fn().mockResolvedValue(undefined)

vi.mock('@microsoft/signalr', () => ({
  HubConnectionState: { Connected: 'Connected', Disconnected: 'Disconnected' },
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    withUrl() {
      return this
    }
    withAutomaticReconnect() {
      return this
    }
    configureLogging() {
      return this
    }
    build() {
      return {
        state: 'Connected',
        on: (event: string, cb: (...args: unknown[]) => void) => {
          signalrHandlers[event] = cb
        },
        onreconnected: (cb: () => void) => {
          onReconnectedCb = cb
        },
        start: vi.fn().mockResolvedValue(undefined),
        stop: vi.fn().mockResolvedValue(undefined),
        invoke: mockInvoke,
      }
    }
  },
}))

vi.mock('@tanstack/react-router', async (importOriginal) => {
  const actual = await importOriginal<typeof ReactRouterModule>()
  return {
    ...actual,
    useNavigate: () => vi.fn(),
    useSearch: () => ({}),
    Link: ({
      children,
      to,
      ...rest
    }: {
      children: React.ReactNode
      to?: string
      className?: string
    }) => (
      <a href={to ?? '#'} {...rest}>
        {children}
      </a>
    ),
  }
})

function HeaderShell({ children }: { children: React.ReactNode }) {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      {children}
    </div>
  )
}

function renderWithHeader(node: React.ReactNode) {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <HeaderShell>{node}</HeaderShell>
    </PageHeaderSlotProvider>,
  )
}

const sampleTicketListItem = {
  id: '11111111-1111-1111-1111-111111111111',
  ticketNumber: 'TBR-2026-000001',
  subject: 'Queue display issue',
  source: 'BusinessDashboard' as const,
  priority: 'High' as const,
  status: 'Open' as const,
  categoryId: '22222222-2222-2222-2222-222222222222',
  categoryNameEn: 'Technical Support',
  categoryNameAr: 'الدعم التقني',
  ownerUserId: 'user-1',
  ownerName: 'Ahmed Owner',
  ownerEmail: 'ahmed@clinic.com',
  assignedAgentId: null,
  assignedAgentName: null,
  assignedTeamId: null,
  assignedTeamNameEn: null,
  assignedTeamNameAr: null,
  tenantId: '33333333-3333-3333-3333-333333333333',
  tenantName: 'Al Shifa Clinic',
  lastMessagePreview: 'Screen froze at branch 1',
  lastMessageIsInternal: false,
  unreadCount: 1,
  firstResponseBreached: false,
  resolutionBreached: false,
  firstResponseDueAtUtc: '2026-12-14T10:00:00Z',
  resolutionDueAtUtc: '2026-12-14T18:00:00Z',
  isArchived: false,
  createdAtUtc: '2026-12-13T17:50:00Z',
  lastActivityAtUtc: '2026-12-13T18:00:00Z',
}

const sampleTicketDetail: SupportTicketDetailDto = {
  ...sampleTicketListItem,
  description: 'Screen froze at branch 1',
  ownerPhone: '+201000000000',
  createdByUserId: 'user-1',
  createdByName: 'Ahmed Owner',
  branchId: null,
  branchName: 'Main Branch',
  mergedIntoTicketId: null,
  firstResponseAtUtc: null,
  resolvedAtUtc: null,
  closedAtUtc: null,
  autoCloseAtUtc: null,
  reopenedAtUtc: null,
  reopenCount: 0,
  resolutionPausedAtUtc: null,
  concurrencyStamp: 'stamp-1',
  links: [
    {
      id: 'lnk-1',
      entityType: 'Tenant',
      entityId: '33333333-3333-3333-3333-333333333333',
      displayLabel: 'Al Shifa Clinic',
      canNavigate: true,
      route: '/tenants',
    },
  ],
  relatedTickets: [
    {
      id: 'rel-1',
      relatedTicketId: '99999999-9999-9999-9999-999999999999',
      ticketNumber: 'TBR-2026-000002',
      subject: 'Related ticket',
      status: 'Open',
      relationType: 'Related',
    },
  ],
  temporaryAccessRequests: [
    {
      id: 'ta-1',
      ticketId: '11111111-1111-1111-1111-111111111111',
      requestingAgentId: 'admin-1',
      requestingAgentName: 'Support Admin',
      tenantId: '33333333-3333-3333-3333-333333333333',
      tenantName: 'Al Shifa Clinic',
      requestedScopes: 'DiagnosticsReadOnly',
      reason: 'Check logs',
      durationMinutes: 60,
      status: 'Approved',
      requestedAtUtc: '2026-12-13T18:00:00Z',
      reviewedAtUtc: '2026-12-13T18:01:00Z',
      expiresAtUtc: '2026-12-13T19:01:00Z',
      revokedAtUtc: null,
      reviewNote: null,
    },
  ],
  csat: {
    id: 'csat-1',
    rating: 5,
    comment: 'Great help',
    submittedAtUtc: '2026-12-13T19:00:00Z',
  },
  timeline: [
    {
      id: 'tl-1',
      eventKey: 'Support.TicketCreated',
      summary: 'Ticket created',
      actorName: 'Ahmed Owner',
      occurredAtUtc: '2026-12-13T17:50:00Z',
      isInternalOnly: false,
    },
  ],
}

describe('Phase 9 — Support Tickets, Reports, Settings & Notifications', () => {
  beforeEach(async () => {
    cleanup()
    vi.clearAllMocks()
    try {
      window.localStorage.removeItem('taboor.support.viewMode')
    } catch {
      // ignore storage errors in jsdom
    }
    Object.defineProperty(window, 'innerWidth', {
      writable: true,
      configurable: true,
      value: 1440,
    })
    await i18n.changeLanguage('en')
    setMockMyPermissions([
      'Platform.Support.ViewAll',
      'Platform.Support.ViewAssigned',
      'Platform.Support.ViewUnassigned',
      'Platform.Support.ReplyPublic',
      'Platform.Support.CreateInternalNote',
      'Platform.Support.CreateOnBehalf',
      'Platform.Support.Assign',
      'Platform.Support.ChangeStatus',
      'Platform.Support.ChangePriority',
      'Platform.Support.Escalate',
      'Platform.Support.MergeTickets',
      'Platform.Support.ManageSettings',
      'Platform.Support.ViewReports',
      'Platform.Support.Export',
      'Platform.Support.RequestTempAccess',
    ])

    rolesServer.use(
      http.get('*/api/platform/users', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              id: 'user-1',
              fullName: 'Selected User Pick',
              email: 'picked@clinic.com',
              avatarUrl: null,
              status: 'Active',
              roles: ['TenantOwner'],
            },
          ],
          pagination: {
            pageNumber: 1,
            pageSize: 15,
            totalCount: 1,
            totalPages: 1,
          },
        }),
      ),
      http.get('*/api/Tenants', () =>
        HttpResponse.json({
          success: true,
          data: [{ id: 'tenant-1', name: 'Alpha Clinic' }],
        }),
      ),
      http.get('*/api/platform/support/tickets', () =>
        HttpResponse.json({
          success: true,
          data: {
            summary: {
              totalTickets: 1,
              openTickets: 1,
              unassignedTickets: 1,
              slaBreachedTickets: 0,
              resolvedTickets: 0,
              myTickets: 0,
              unreadTickets: 1,
            },
            tickets: {
              items: [sampleTicketListItem],
              pageNumber: 1,
              pageSize: 20,
              totalCount: 1,
              totalPages: 1,
            },
          },
        }),
      ),
      http.get('*/api/platform/support/tickets/:id', () =>
        HttpResponse.json({ success: true, data: sampleTicketDetail }),
      ),
      http.get('*/api/platform/support/tickets/:id/sync', () =>
        HttpResponse.json({
          success: true,
          data: { ticket: sampleTicketDetail, messages: [] },
        }),
      ),
      http.post('*/api/platform/support/tickets', () =>
        HttpResponse.json({ success: true, data: sampleTicketDetail }),
      ),
      http.get('*/api/platform/support/tickets/:id/messages', () =>
        HttpResponse.json({
          success: true,
          data: {
            messages: [
              {
                id: 'msg-1',
                ticketId: sampleTicketDetail.id,
                senderUserId: 'user-1',
                senderName: 'Ahmed Owner',
                senderEmail: 'ahmed@clinic.com',
                isStaffSender: false,
                messageType: 'PublicReply',
                body: 'Screen froze at branch 1',
                replyToMessageId: null,
                isRedacted: false,
                createdAtUtc: '2026-12-13T17:50:00Z',
                attachments: [
                  {
                    id: 'att-1',
                    originalFileName: 'error.png',
                    contentType: 'image/png',
                    attachmentType: 'Image',
                    sizeBytes: 1024,
                    isRedacted: false,
                    isExpired: false,
                    createdAtUtc: '2026-12-13T17:50:00Z',
                  },
                ],
              },
            ],
            hasMore: false,
          },
        }),
      ),
      http.post('*/api/support/tickets/:id/attachments', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'att-2',
            originalFileName: 'log.png',
            contentType: 'image/png',
            attachmentType: 'Image',
            sizeBytes: 512,
            isRedacted: false,
            isExpired: false,
            createdAtUtc: '2026-12-13T18:00:00Z',
          },
        }),
      ),
      http.get('*/api/support/attachments/:id', () =>
        HttpResponse.arrayBuffer(new ArrayBuffer(8), {
          headers: { 'Content-Type': 'image/png' },
        }),
      ),
      http.post('*/api/platform/support/tickets/:id/read', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/claim', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/assign', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.patch('*/api/platform/support/tickets/:id/status', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.patch('*/api/platform/support/tickets/:id/priority', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/escalate', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/merge', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/links', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/related', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/temp-access', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/support/temp-access/:id/revoke', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/platform/support/tickets/:id/messages', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'msg-2',
            ticketId: sampleTicketDetail.id,
            senderUserId: 'admin-1',
            senderName: 'Support Admin',
            senderEmail: 'admin@taboor.com',
            isStaffSender: true,
            messageType: 'PublicReply',
            body: 'Investigating now',
            replyToMessageId: null,
            isRedacted: false,
            createdAtUtc: '2026-12-13T18:05:00Z',
            attachments: [],
          },
        }),
      ),
      http.get('*/api/platform/support/categories', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              id: sampleTicketDetail.categoryId,
              code: 'technical_support',
              nameEn: 'Technical Support',
              nameAr: 'الدعم التقني',
              descriptionEn: null,
              descriptionAr: null,
              displayOrder: 1,
              isActive: true,
              allowMobileApp: true,
              allowBusinessDashboard: true,
              allowPlatformAdmin: true,
            },
          ],
        }),
      ),
      http.post('*/api/platform/support/categories', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'cat-2',
            code: 'billing',
            nameEn: 'Billing',
            nameAr: 'الفواتير',
            descriptionEn: null,
            descriptionAr: null,
            displayOrder: 2,
            isActive: true,
            allowMobileApp: true,
            allowBusinessDashboard: true,
            allowPlatformAdmin: true,
          },
        }),
      ),
      http.get('*/api/platform/support/teams', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              id: 'team-1',
              code: 'tier1',
              nameEn: 'Tier 1 Support',
              nameAr: 'دعم المستوى الأول',
              descriptionEn: null,
              descriptionAr: null,
              isActive: true,
              workingHoursJson: null,
              escalationTargetTeamId: null,
              members: [
                {
                  agentUserId: 'admin-1',
                  fullName: 'Support Admin',
                  email: 'admin@taboor.com',
                  isTeamLead: true,
                },
              ],
              categoryIds: [],
            },
          ],
        }),
      ),
      http.post('*/api/platform/support/teams', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'team-2',
            code: 'tier2',
            nameEn: 'Tier 2',
            nameAr: 'المستوى الثاني',
            descriptionEn: null,
            descriptionAr: null,
            isActive: true,
            workingHoursJson: null,
            escalationTargetTeamId: null,
            members: [],
            categoryIds: [],
          },
        }),
      ),
      http.get('*/api/platform/support/agents', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              userId: 'admin-1',
              fullName: 'Support Admin',
              email: 'admin@taboor.com',
              isEligible: true,
              maxActiveTickets: 15,
              activeTicketCount: 1,
              presenceStatus: 'Available',
              workingHoursJson: null,
              teamIds: ['team-1'],
              categoryIds: [],
            },
          ],
        }),
      ),
      http.put('*/api/platform/support/agents/:userId', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.get('*/api/platform/support/users-lookup', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              id: 'user-2',
              fullName: 'New Agent',
              email: 'newagent@taboor.com',
            },
          ],
        }),
      ),
      http.delete('*/api/platform/support/categories/:id', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.delete('*/api/platform/support/canned-responses/:id', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.get('*/api/platform/support/presence/me', () =>
        HttpResponse.json({ success: true, data: 'Available' }),
      ),
      http.put('*/api/platform/support/presence', () =>
        HttpResponse.json({ success: true, data: 'Busy' }),
      ),
      http.get('*/api/platform/support/canned-responses', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              id: 'can-1',
              ownerUserId: null,
              isShared: true,
              categoryId: null,
              titleEn: 'Greeting',
              titleAr: 'ترحيب',
              bodyEn: 'Hello, thank you for contacting Taboor Support.',
              bodyAr: 'مرحباً بك في دعم طابور.',
              isActive: true,
            },
          ],
        }),
      ),
      http.post('*/api/platform/support/canned-responses', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'can-2',
            ownerUserId: null,
            isShared: true,
            categoryId: null,
            titleEn: 'Closing',
            titleAr: 'إغلاق',
            bodyEn: 'Closing ticket',
            bodyAr: 'إغلاق التذكرة',
            isActive: true,
          },
        }),
      ),
      http.get('*/api/platform/support/saved-views', () =>
        HttpResponse.json({
          success: true,
          data: [
            {
              id: 'sv-1',
              name: 'Urgent',
              filtersJson: '{"priority":"Urgent"}',
              preferredView: 'Inbox',
              isDefault: false,
            },
          ],
        }),
      ),
      http.post('*/api/platform/support/saved-views', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'sv-2',
            name: 'My View',
            filtersJson: '{}',
            preferredView: 'Inbox',
            isDefault: false,
          },
        }),
      ),
      http.get('*/api/platform/support/settings', () =>
        HttpResponse.json({
          success: true,
          data: {
            autoCloseResolvedHours: 48,
            archiveAfterClosedDays: 90,
            attachmentRetentionDays: 365,
            autoAssignmentEnabled: false,
            timezoneId: 'Africa/Cairo',
            workingHoursJson: '{}',
            holidaysJson: '[]',
            slaTargetsJson: '{}',
            slaWarningThresholdPercent: 80,
            autoEscalationEnabled: false,
            maxImageMb: 10,
            maxDocumentMb: 20,
            maxVideoMb: 50,
            maxAudioMb: 10,
            maxAttachmentsPerMessage: 5,
            maxNewTicketsPerDay: 5,
            maxSimultaneousActiveTickets: 3,
            maxMessagesPerMinute: 30,
            maxMessageLength: 5000,
            maxSubjectLength: 200,
            csatEnabled: true,
            csatWindowDays: 7,
            maxTempAccessHours: 24,
            inAppNotificationsEnabled: true,
            emailNotificationsEnabled: true,
            suppressEmailWhenViewing: true,
            concurrencyStamp: 'set-stamp-1',
          },
        }),
      ),
      http.put('*/api/platform/support/settings', () =>
        HttpResponse.json({
          success: true,
          data: {
            autoCloseResolvedHours: 72,
            archiveAfterClosedDays: 90,
            attachmentRetentionDays: 365,
            autoAssignmentEnabled: true,
            timezoneId: 'Africa/Cairo',
            workingHoursJson: '{}',
            holidaysJson: '[]',
            slaTargetsJson: '{}',
            slaWarningThresholdPercent: 80,
            autoEscalationEnabled: false,
            maxImageMb: 10,
            maxDocumentMb: 20,
            maxVideoMb: 50,
            maxAudioMb: 10,
            maxAttachmentsPerMessage: 5,
            maxNewTicketsPerDay: 5,
            maxSimultaneousActiveTickets: 3,
            maxMessagesPerMinute: 30,
            maxMessageLength: 5000,
            maxSubjectLength: 200,
            csatEnabled: true,
            csatWindowDays: 7,
            maxTempAccessHours: 24,
            inAppNotificationsEnabled: true,
            emailNotificationsEnabled: true,
            suppressEmailWhenViewing: true,
            concurrencyStamp: 'set-stamp-2',
          },
        }),
      ),
      http.get('*/api/platform/support/reports', () =>
        HttpResponse.json({
          success: true,
          data: {
            totalTickets: 12,
            openTickets: 4,
            unassignedTickets: 2,
            resolvedTickets: 8,
            resolutionRatePercent: 66.7,
            avgFirstResponseMinutes: 18.5,
            avgResolutionHours: 3.4,
            slaCompliancePercent: 91.7,
            firstResponseBreaches: 1,
            resolutionBreaches: 0,
            csatResponseCount: 5,
            csatAverage: 4.8,
            byStatus: [
              { key: 'Open', labelEn: 'Open', labelAr: 'مفتوحة', count: 4 },
            ],
            byPriority: [
              { key: 'High', labelEn: 'High', labelAr: 'عالية', count: 5 },
            ],
            byCategory: [
              {
                key: 'Technical Support',
                labelEn: 'Technical Support',
                labelAr: 'الدعم التقني',
                count: 6,
              },
            ],
            bySource: [
              {
                key: 'BusinessDashboard',
                labelEn: 'Business Dashboard',
                labelAr: 'لوحة الأعمال',
                count: 7,
              },
            ],
            teams: [
              {
                teamId: 'team-1',
                teamNameEn: 'Tier 1 Support',
                teamNameAr: 'دعم المستوى الأول',
                totalTickets: 8,
                resolvedTickets: 5,
              },
            ],
            agents: [
              {
                agentUserId: 'admin-1',
                agentName: 'Support Admin',
                activeTickets: 4,
                resolvedTickets: 8,
              },
            ],
          },
        }),
      ),
      http.get('*/api/notifications', () =>
        HttpResponse.json({
          success: true,
          data: {
            unreadCount: 1,
            items: {
              items: [
                {
                  id: 'notif-1',
                  eventType: 'SupportTicketCreated',
                  moduleKey: 'support',
                  titleEn: 'New Support Ticket',
                  titleAr: 'تذكرة دعم جديدة',
                  bodyEn: 'TBR-2026-000001 created',
                  bodyAr: 'تم إنشاء TBR-2026-000001',
                  deepLink: '/support-tickets',
                  entityType: 'SupportTicket',
                  entityId: sampleTicketDetail.id,
                  isRead: false,
                  readAtUtc: null,
                  createdAtUtc: '2026-12-13T17:50:00Z',
                },
              ],
              pageNumber: 1,
              pageSize: 20,
              totalCount: 1,
              totalPages: 1,
            },
          },
        }),
      ),
      http.post('*/api/notifications/:id/read', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post('*/api/notifications/read-all', () =>
        HttpResponse.json({ success: true, data: 1 }),
      ),
      http.post('*/api/history/views', () =>
        HttpResponse.json({ success: true, data: null }),
      ),
    )
  })

  it('exercises Inbox, composer, canned responses, internal notes, mentions, SignalR events, and Table view', async () => {
    const user = userEvent.setup()
    renderWithHeader(<SupportTicketsPage />)

    await waitFor(() => {
      expect(screen.getAllByText('TBR-2026-000001').length).toBeGreaterThan(0)
      expect(screen.getAllByText('Queue display issue').length).toBeGreaterThan(0)
      expect(screen.getByText('5/5')).toBeInTheDocument()
    })

    // Fire SignalR handlers including TypingIndicator and onreconnected sync
    act(() => {
      signalrHandlers.TicketCreated({})
      signalrHandlers.TicketUpdated({ ticketId: sampleTicketDetail.id })
      signalrHandlers.MessageCreated({ ticketId: sampleTicketDetail.id })
      signalrHandlers.TicketActivityPing({})
      signalrHandlers.ReadReceiptUpdated({ ticketId: sampleTicketDetail.id })
      signalrHandlers.AgentPresenceUpdated({})
      signalrHandlers.NotificationCreated({})
      signalrHandlers.TypingIndicator({
        ticketId: sampleTicketDetail.id,
        isTyping: true,
      })
      onReconnectedCb?.()
    })

    // Claim & Archive via More actions menu
    await user.click(screen.getByRole('button', { name: /Claim Ticket/i }))
    await user.click(screen.getByRole('button', { name: /More actions/i }))
    await user.click(await screen.findByRole('menuitem', { name: /Archive/i }))

    // Canned Responses & Internal Note @mention
    await user.click(screen.getAllByRole('button', { name: /Canned Responses/i })[0])
    await user.click(screen.getByText(/Greeting/i))

    await user.click(screen.getByRole('button', { name: /Add Internal Note/i }))
    const textarea = screen.getByPlaceholderText(/internal note/i)
    await user.type(textarea, ' @')
    await user.click(screen.getByText('Support Admin'))
    const noteBtns = screen.getAllByRole('button', {
      name: /Add Internal Note/i,
    })
    await user.click(noteBtns[noteBtns.length - 1])

    // Expand collapsible Details sections (Linked Records & Activity Timeline)
    await user.click(screen.getByRole('button', { name: /Linked Records/i }))
    expect(screen.getAllByText(/Al Shifa Clinic/i).length).toBeGreaterThan(0)
    expect(screen.getByText('TBR-2026-000002')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Revoke Access/i }))

    expect(screen.getByText('Ticket created')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Activity Timeline/i }))
    expect(screen.queryByText('Ticket created')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Activity Timeline/i }))
    expect(screen.getByText('Ticket created')).toBeInTheDocument()

    // Collapse & expand Details panel
    await user.click(screen.getByRole('button', { name: /Details/i }))
    expect(screen.queryByText('Ticket created')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Details/i }))

    // Search in Inbox list & switch to Table view (which preserves Summary Cards)
    await user.type(screen.getByPlaceholderText(/Search ticket/i), 'TBR')
    await user.click(screen.getAllByRole('button', { name: /Table/i })[0])
    await waitFor(() => {
      expect(screen.getAllByText('Ahmed Owner').length).toBeGreaterThan(0)
      expect(screen.getByRole('button', { name: /Unassigned/i })).toBeInTheDocument()
    })
    await user.click(screen.getByRole('button', { name: /Unassigned/i }))
  })

  it('exercises New Ticket dialog and all Ticket Operation dialogs', async () => {
    const user = userEvent.setup()
    renderWithHeader(<SupportTicketsPage />)

    await waitFor(() => {
      expect(screen.getAllByText('TBR-2026-000001').length).toBeGreaterThan(0)
    })

    // Create Ticket on Behalf dialog
    const newTicketTriggers = screen.getAllByRole('button', {
      name: /New Ticket/i,
    })
    await user.click(newTicketTriggers[0])
    await user.click(screen.getByRole('combobox', { name: /Target User/i }))
    await waitFor(() => {
      expect(screen.getByText('Selected User Pick')).toBeInTheDocument()
    })
    await user.click(screen.getByText('Selected User Pick'))
    await user.type(screen.getByLabelText(/Subject/i), 'New Test Subject')
    await user.type(screen.getByLabelText(/Description/i), 'New Test Desc')
    const submitBtns = screen.getAllByRole('button', { name: /New Ticket/i })
    await user.click(submitBtns[submitBtns.length - 1])

    // Render and submit Operation Dialogs directly
    const closeFn = vi.fn()
    renderWithProviders(
      <>
        <AssignTicketDialog
          ticket={sampleTicketDetail}
          open
          onOpenChange={closeFn}
        />
        <EscalateTicketDialog
          ticket={sampleTicketDetail}
          open
          onOpenChange={closeFn}
        />
        <MergeTicketDialog
          ticket={sampleTicketDetail}
          open
          onOpenChange={closeFn}
        />
        <LinkEntityDialog
          ticketId={sampleTicketDetail.id}
          open
          onOpenChange={closeFn}
        />
        <LinkRelatedDialog
          ticketId={sampleTicketDetail.id}
          open
          onOpenChange={closeFn}
        />
        <RequestTempAccessDialog
          ticketId={sampleTicketDetail.id}
          open
          onOpenChange={closeFn}
        />
        <SaveViewDialog
          filterJson="{}"
          preferredView="Inbox"
          open
          onOpenChange={closeFn}
        />
      </>,
    )

    fireEvent.submit(
      screen.getByPlaceholderText('Secondary Ticket GUID').closest('form')!,
    )
    await user.type(
      screen.getByPlaceholderText('Secondary Ticket GUID'),
      '22222222-2222-2222-2222-222222222222',
    )
    await user.type(
      screen.getByPlaceholderText('Related Ticket GUID'),
      '33333333-3333-3333-3333-333333333333',
    )

    // Table pagination check
    const onPageChange = vi.fn()
    renderWithProviders(
      <SupportTableView
        pagedTickets={{
          items: [sampleTicketListItem],
          pageNumber: 1,
          pageSize: 20,
          totalCount: 40,
          totalPages: 2,
        }}
        onOpenTicket={vi.fn()}
        onPageChange={onPageChange}
      />,
    )
  })

  it('exercises Notifications, Presence, Reports, and all 5 Settings tabs in English and Arabic', async () => {
    const user = userEvent.setup()
    renderWithHeader(
      <div>
        <SupportPresenceControl />
        <NotificationBellPopover />
        <SupportReportsPage />
        <SupportSettingsPage />
      </div>,
    )

    await waitFor(() => {
      expect(screen.getByText('66.7%')).toBeInTheDocument()
      expect(screen.getByText('91.7%')).toBeInTheDocument()
    })

    // Change Presence first (before opening Notifications popover)
    await user.click(screen.getByRole('button', { name: /Support Status/i }))
    await waitFor(() => {
      expect(screen.getByText('Busy')).toBeInTheDocument()
    })
    await user.click(screen.getByText('Busy'))

    // Open Notifications & mark read
    await user.click(screen.getAllByRole('button', { name: /Notifications/i })[0])
    await user.click(screen.getByRole('button', { name: /Mark all read/i }))

    // Edit & Save General Settings
    const genCloseInput = screen.getByLabelText(/Auto-close Resolved Tickets/i)
    await user.clear(genCloseInput)
    await user.type(genCloseInput, '36')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    // Switch Settings sections: Teams, Categories, Agents, Canned Responses
    await user.click(screen.getByRole('button', { name: /^Teams$/i }))
    expect(screen.getAllByText('Tier 1 Support').length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: /^Categories$/i }))
    expect(screen.getAllByText('Technical Support').length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: /^Agents$/i }))
    expect(screen.getAllByText('Support Admin').length).toBeGreaterThan(0)
    await user.click(screen.getAllByRole('button', { name: /Canned Responses/i })[0])
    expect(screen.getAllByText('Greeting').length).toBeGreaterThan(0)

    // Switch to Arabic RTL
    await i18n.changeLanguage('ar')
    await waitFor(() => {
      expect(screen.getAllByText('الدعم التقني').length).toBeGreaterThan(0)
    })
  })

  it(
    'submits Settings creation forms, Table row/pagination, Operation dialogs, and permission gates',
    async () => {
    const user = userEvent.setup()

    // 1. Redesigned Enterprise Settings Workspace (13 sections, Save/Discard, Dialogs)
    renderWithHeader(<SupportSettingsPage />)
    await waitFor(() => {
      expect(
        screen.getByLabelText(/Auto-close Resolved Tickets/i),
      ).toBeInTheDocument()
    })

    // Edit a General field, verify Save/Discard bar activates, then Discard
    const autoCloseInput = screen.getByLabelText(/Auto-close Resolved Tickets/i)
    await user.clear(autoCloseInput)
    await user.type(autoCloseInput, '72')
    expect(screen.getByText(/You have unsaved changes/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Discard Changes/i }))

    // Switch to SLA Policies & Working Hours
    await user.click(screen.getByRole('button', { name: /SLA Policies/i }))
    expect(
      screen.getByLabelText(/SLA Warning Threshold/i),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Working Hours/i }))
    expect(screen.getByText('Africa/Cairo')).toBeInTheDocument()

    // Teams section & Create Team dialog
    await user.click(screen.getByRole('button', { name: /^Teams$/i }))
    await user.click(screen.getByRole('button', { name: /Add Support Team/i }))
    await user.type(screen.getByLabelText(/Team Code/i), 'tier3')
    await user.type(screen.getByLabelText(/Name \(English\)/i), 'Tier 3')
    await user.type(
      screen.getByLabelText(/Name \(Arabic\)/i),
      'المستوى الثالث',
    )
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    // Categories section & Create Category dialog
    await user.click(screen.getByRole('button', { name: /^Categories$/i }))
    await user.click(screen.getByRole('button', { name: /Add Category/i }))
    await user.type(screen.getByLabelText(/Category Code/i), 'vip')
    await user.type(screen.getByLabelText(/Name \(English\)/i), 'VIP')
    await user.type(
      screen.getByLabelText(/Name \(Arabic\)/i),
      'كبار الشخصيات',
    )
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    // Canned Responses section & Create Canned Response dialog
    await user.click(
      screen.getByRole('button', { name: /Canned Responses/i }),
    )
    await user.click(
      screen.getByRole('button', { name: /Add Canned Response/i }),
    )
    await user.type(screen.getByLabelText(/Title \(English\)/i), 'Fast Reply')
    await user.type(screen.getByLabelText(/Title \(Arabic\)/i), 'رد سريع')
    await user.type(
      screen.getByLabelText(/Content \(English\)/i),
      'We are on it.',
    )
    await user.type(
      screen.getByLabelText(/Content \(Arabic\)/i),
      'جاري العمل.',
    )
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    // 1b. Cover remaining configuration sections, validation, unsaved guard, and agents/teams details
    await user.click(screen.getByRole('button', { name: /Assignment & Escalation/i }))
    expect(screen.getAllByText(/Enable Automatic Ticket Assignment/i).length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: /Attachments/i }))
    expect(screen.getByLabelText(/Max Image Size/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Temporary Support Access/i }))
    expect(screen.getByLabelText(/Maximum Temporary Access Duration/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Customer Feedback/i }))
    expect(screen.getAllByText(/Enable Customer Satisfaction/i).length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: /Abuse Protection/i }))
    const maxDailyInput = screen.getByLabelText(/Max New Tickets per Day/i)
    await user.clear(maxDailyInput)
    await user.type(maxDailyInput, '10')
    expect(screen.getByText(/You have unsaved changes/i)).toBeInTheDocument()
    // Switching section while dirty triggers Unsaved Changes guard
    await user.click(screen.getByRole('button', { name: /Agents/i }))
    expect(screen.getByText('Unsaved Changes')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Discard & Leave/i }))
    expect(screen.getByRole('button', { name: /Add \/ Configure Agent/i })).toBeInTheDocument()

    // 2. Table row click & pagination
    const onOpenTicket = vi.fn()
    const onPageChange = vi.fn()
    renderWithProviders(
      <SupportTableView
        pagedTickets={{
          items: [sampleTicketListItem],
          pageNumber: 1,
          pageSize: 20,
          totalCount: 40,
          totalPages: 2,
        }}
        onOpenTicket={onOpenTicket}
        onPageChange={onPageChange}
      />,
    )
    await user.click(screen.getByText('TBR-2026-000001'))
    expect(onOpenTicket).toHaveBeenCalledWith(sampleTicketListItem.id)

    // 3. Fill & submit all Operation Dialogs
    const closeFn = vi.fn()
    renderWithProviders(
      <>
        <AssignTicketDialog ticket={sampleTicketDetail} open onOpenChange={closeFn} />
        <EscalateTicketDialog ticket={sampleTicketDetail} open onOpenChange={closeFn} />
        <MergeTicketDialog ticket={sampleTicketDetail} open onOpenChange={closeFn} />
        <LinkEntityDialog ticketId={sampleTicketDetail.id} open onOpenChange={closeFn} />
        <LinkRelatedDialog ticketId={sampleTicketDetail.id} open onOpenChange={closeFn} />
        <RequestTempAccessDialog ticketId={sampleTicketDetail.id} open onOpenChange={closeFn} />
        <SaveViewDialog filterJson="{}" preferredView="Inbox" open onOpenChange={closeFn} />
      </>,
    )

    document.querySelectorAll('[role="dialog"] input').forEach((el) => {
      const inp = el as HTMLInputElement
      if (inp.type === 'number') {
        fireEvent.change(inp, { target: { value: '90' } })
      } else if (inp.type !== 'checkbox') {
        fireEvent.change(inp, { target: { value: '33333333-3333-3333-3333-333333333333' } })
      }
    })
    document.querySelectorAll('[role="dialog"] textarea').forEach((ta) => {
      fireEvent.change(ta, { target: { value: 'Valid operational reason' } })
    })
    document.querySelectorAll('[role="dialog"] form').forEach((f) => fireEvent.submit(f))

    // 4. Permission-denied fallback states
    setMockMyPermissions([])
    renderWithHeader(
      <div>
        <SupportTicketsPage />
        <SupportReportsPage />
        <SupportSettingsPage />
      </div>,
    )
  }, 15000)

  it('covers attachment upload/download, reply-to, table empty/pagination, and notification item click', async () => {
    const user = userEvent.setup()
    renderWithHeader(<SupportTicketsPage />)

    await waitFor(() => {
      expect(screen.getAllByText('TBR-2026-000001').length).toBeGreaterThan(0)
    })

    // Download existing attachment & upload a new file
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:mock')
    vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {})
    await user.click(await screen.findByText('error.png'))
    const fileInput = document.querySelector('input[type="file"]') as HTMLInputElement
    const file = new File(['hello'], 'test.png', { type: 'image/png' })
    fireEvent.change(fileInput, { target: { files: [file] } })
    expect(screen.getByText('test.png')).toBeInTheDocument()

    // Click reply-to icon on message
    const replyBtn = screen.getByTitle('Reply')
    await user.click(replyBtn)
    expect(screen.getByText(/Replying to/i)).toBeInTheDocument()

    // Exercise inline Assignment searchable popovers + Apply button, then More actions menu
    const unassignedBtns = screen.getAllByRole('button', { name: /Unassigned/i })
    await user.click(unassignedBtns[unassignedBtns.length - 1])
    await user.click(await screen.findByText('Support Admin'))
    await user.click(screen.getByRole('button', { name: /Apply/i }))

    await user.click(screen.getByRole('button', { name: /More actions/i }))
    await user.click(await screen.findByRole('menuitem', { name: /Escalate/i }))
    await user.keyboard('{Escape}')
    await user.click(screen.getByRole('button', { name: /More actions/i }))
    await user.click(await screen.findByRole('menuitem', { name: /Merge/i }))
    await user.keyboard('{Escape}')
    await user.click(screen.getByRole('button', { name: /Export/i }))
    await user.keyboard('{Escape}')

    // Expand Linked Records section
    await user.click(screen.getByRole('button', { name: /Linked Records/i }))
    const iconButtons = document.querySelectorAll('button')
    iconButtons.forEach((b) => {
      if (b.textContent === '' && b.querySelector('svg.lucide-link-2')) {
        fireEvent.click(b)
      }
    })

    // Empty TableView + pagination button click
    cleanup()
    const onPageChange = vi.fn()
    renderWithProviders(
      <>
        <SupportTableView pagedTickets={{ items: [], pageNumber: 1, pageSize: 20, totalCount: 0, totalPages: 1 }} onOpenTicket={vi.fn()} onPageChange={vi.fn()} />
        <SupportTableView pagedTickets={{ items: [sampleTicketListItem], pageNumber: 1, pageSize: 20, totalCount: 40, totalPages: 2 }} onOpenTicket={vi.fn()} onPageChange={onPageChange} />
        <NotificationBellPopover />
      </>,
    )
    const tableBtns = screen.getAllByRole('button')
    await user.click(tableBtns[tableBtns.length - 2]) // next page button
    expect(onPageChange).toHaveBeenCalledWith(2)
    await user.click(screen.getByRole('button', { name: /Notifications/i }))
    await waitFor(() => {
      expect(screen.getByText('New Support Ticket')).toBeInTheDocument()
    })
    await user.click(screen.getByText('New Support Ticket'))

    // Render all Badge variants & switch Reports preset
    renderWithProviders(
      <>
        <TicketStatusBadge status="InProgress" />
        <TicketStatusBadge status="WaitingForCustomer" />
        <TicketStatusBadge status="WaitingForInternalTeam" />
        <TicketStatusBadge status="Resolved" />
        <TicketStatusBadge status="Closed" />
        <TicketStatusBadge status="Reopened" />
        <TicketPriorityBadge priority="Low" />
        <TicketPriorityBadge priority="Medium" />
        <TicketPriorityBadge priority="Urgent" />
        <TicketSourceBadge source="MobileApp" />
        <TicketSlaBadge firstResponseBreached resolutionBreached={false} isSlaPaused={false} />
        <TicketSlaBadge firstResponseBreached={false} resolutionBreached={false} isSlaPaused />
        <SupportReportsPage />
      </>,
    )
    await user.click(screen.getByRole('button', { name: 'Last 7 days' }))

    // Cover Table row -> Sheet open + CreateTicket overrideAbuseLimits checkbox + empty Notifications
    cleanup()
    rolesServer.use(
      http.get('*/api/notifications', () =>
        HttpResponse.json({
          success: true,
          data: { unreadCount: 0, items: { items: [], pageNumber: 1, pageSize: 20, totalCount: 0, totalPages: 1 } },
        }),
      ),
    )
    renderWithHeader(
      <>
        <NotificationBellPopover />
        <SupportTicketsPage />
      </>,
    )
    await user.click(screen.getByRole('button', { name: /Notifications/i }))
    await waitFor(() => {
      expect(screen.getByText(/No notifications yet/i)).toBeInTheDocument()
    })
    await user.keyboard('{Escape}')
    await user.click(screen.getAllByRole('button', { name: /New Ticket/i })[0])
    await user.click(screen.getByRole('checkbox'))
    expect(screen.getByPlaceholderText(/Override Reason/i)).toBeInTheDocument()
    await user.keyboard('{Escape}')

    // Switch to Table view, click row to open Sheet, then close
    await user.click(screen.getAllByRole('button', { name: /Table/i })[0])
    await waitFor(() => {
      expect(screen.getAllByText('Ahmed Owner').length).toBeGreaterThan(0)
    })
    await user.click(screen.getAllByText('Ahmed Owner')[0])
    await waitFor(() => {
      expect(screen.getAllByText('TBR-2026-000001').length).toBeGreaterThan(1)
    })

    // Close Sheet and click Table row Eye button + clear search
    await user.keyboard('{Escape}')
    const viewRowBtns = document.querySelectorAll('table tbody button')
    if (viewRowBtns.length > 0) {
      fireEvent.click(viewRowBtns[0])
    }
  })

  it('exercises redesigned Inbox list filters, pagination, relative timestamps, resize, and Arabic RTL', async () => {
    const user = userEvent.setup()

    const now = Date.now()
    const multiTickets = [
      {
        ...sampleTicketListItem,
        id: 'tkt-just-now',
        ticketNumber: 'TBR-2026-000010',
        ownerName: 'Single',
        lastMessagePreview: 'Public preview text',
        lastMessageIsInternal: false,
        assignedAgentName: 'Agent One',
        firstResponseBreached: true,
        lastActivityAtUtc: new Date(now - 10_000).toISOString(),
      },
      {
        ...sampleTicketListItem,
        id: 'tkt-mins',
        ticketNumber: 'TBR-2026-000011',
        ownerName: 'Sara Ali',
        lastMessagePreview: 'Secret internal note preview',
        lastMessageIsInternal: true,
        unreadCount: 0,
        lastActivityAtUtc: new Date(now - 5 * 60_000).toISOString(),
      },
      {
        ...sampleTicketListItem,
        id: 'tkt-hours',
        ticketNumber: 'TBR-2026-000012',
        ownerName: 'Omar Hassan',
        lastMessagePreview: null,
        unreadCount: 0,
        lastActivityAtUtc: new Date(now - 3 * 3600_000).toISOString(),
      },
      {
        ...sampleTicketListItem,
        id: 'tkt-days',
        ticketNumber: 'TBR-2026-000013',
        ownerName: 'Nour Essam',
        unreadCount: 0,
        lastActivityAtUtc: new Date(now - 2 * 86400_000).toISOString(),
      },
      {
        ...sampleTicketListItem,
        id: 'tkt-old',
        ticketNumber: 'TBR-2026-000014',
        ownerName: 'Khaled Sami',
        unreadCount: 0,
        lastActivityAtUtc: new Date(now - 10 * 86400_000).toISOString(),
      },
    ]

    rolesServer.use(
      http.get('*/api/platform/support/tickets', () =>
        HttpResponse.json({
          success: true,
          data: {
            summary: {
              totalTickets: 40,
              openTickets: 10,
              unassignedTickets: 5,
              slaBreachedTickets: 1,
              resolvedTickets: 20,
              myTickets: 4,
              unreadTickets: 2,
            },
            tickets: {
              items: multiTickets,
              pageNumber: 1,
              pageSize: 20,
              totalCount: 40,
              totalPages: 2,
            },
          },
        }),
      ),
    )

    renderWithHeader(<SupportTicketsPage />)

    await waitFor(() => {
      expect(screen.getAllByText('TBR-2026-000010').length).toBeGreaterThan(0)
      expect(screen.getByText('Public preview text')).toBeInTheDocument()
      expect(screen.getByText(/Secret internal note preview/)).toBeInTheDocument()
    })

    // Copy ticket number in conversation header
    await user.click(await screen.findByTitle('TBR-2026-000001'))

    // Resize details panel via separator
    const sep = screen.getByRole('separator')
    fireEvent.mouseDown(sep, { clientX: 800 })
    fireEvent.mouseMove(window, { clientX: 760 })
    fireEvent.mouseUp(window)

    // Search + clear search
    const searchInput = screen.getByPlaceholderText(/Search ticket/i)
    await user.type(searchInput, 'Sara')
    const clearSearchBtn = screen.getByRole('button', { name: /Clear Filters/i })
    await user.click(clearSearchBtn)

    // Open Advanced Filters popover and clear filters
    await user.click(screen.getByRole('button', { name: /Filters/i }))
    await waitFor(() => {
      expect(screen.getAllByRole('button', { name: /Clear Filters/i }).length).toBeGreaterThan(0)
    })
    await user.click(screen.getAllByRole('button', { name: /Clear Filters/i })[0])

    // Pagination next & prev in SupportInboxList
    const nextPageBtns = document.querySelectorAll('button svg.lucide-chevron-right')
    if (nextPageBtns.length > 0 && nextPageBtns[0].parentElement) {
      await user.click(nextPageBtns[0].parentElement)
    }

    // Switch to Arabic RTL and verify localized Inbox labels
    await act(async () => {
      await i18n.changeLanguage('ar')
    })
    await waitFor(() => {
      expect(screen.getAllByText(/صندوق الوارد/i).length).toBeGreaterThan(0)
    })
    await act(async () => {
      await i18n.changeLanguage('en')
    })

    // Empty list + loading skeleton states on SupportInboxList
    cleanup()
    renderWithProviders(
      <>
        <SupportInboxList
          tickets={[]}
          totalCount={0}
          totalPages={1}
          isLoading
          selectedTicketId={null}
          onSelectTicket={vi.fn()}
          filter={{ pageNumber: 1, pageSize: 20 }}
          onFilterChange={vi.fn()}
          savedViews={[]}
          canCreateOnBehalf={false}
          canAddInternalNote={false}
          onOpenCreate={vi.fn()}
          onOpenSaveView={vi.fn()}
        />
        <SupportInboxList
          tickets={[]}
          totalCount={0}
          totalPages={1}
          isLoading={false}
          selectedTicketId={null}
          onSelectTicket={vi.fn()}
          filter={{ pageNumber: 1, pageSize: 20 }}
          onFilterChange={vi.fn()}
          savedViews={[]}
          canCreateOnBehalf={false}
          canAddInternalNote={false}
          onOpenCreate={vi.fn()}
          onOpenSaveView={vi.fn()}
        />
      </>,
    )
    expect(screen.getByText(/No support tickets match/i)).toBeInTheDocument()
  })

  it('exercises Table View ticket modal detail panel and Inbox composer shortcuts', async () => {
    const user = userEvent.setup()
    renderWithHeader(<SupportTicketsPage />)

    // Inbox composer "/" canned shortcut + Ctrl+Enter submit + empty messages state
    const replyBox = await screen.findByPlaceholderText(/Write a reply/i)
    await user.type(replyBox, '/')
    expect(await screen.findByText(/Greeting/i)).toBeInTheDocument()
    await user.click(screen.getByText(/Greeting/i))
    await user.keyboard('{Control>}{Enter}{/Control}')

    // Switch to Table View and open the ticket details modal (SupportTicketDetailPanel)
    await user.click(screen.getAllByRole('button', { name: /Table/i })[0])
    await waitFor(() => {
      expect(screen.getAllByText('Ahmed Owner').length).toBeGreaterThan(0)
    })
    await user.click(screen.getAllByText('Ahmed Owner')[0])

    // Inside Table View Modal: verify Claim, Reply, Internal Note, and SegmentedControl tabs
    await waitFor(() => {
      expect(screen.getAllByRole('button', { name: /Claim Ticket/i }).length).toBeGreaterThan(0)
    })
    const claimBtns = screen.getAllByRole('button', { name: /Claim Ticket/i })
    await user.click(claimBtns[claimBtns.length - 1])

    const cannedBtns = screen.getAllByRole('button', { name: /Canned Responses/i })
    await user.click(cannedBtns[cannedBtns.length - 1])
    await user.click(screen.getAllByText(/Greeting/i)[0])

    const sendBtns = screen.getAllByRole('button', { name: /Send Reply/i })
    await user.click(sendBtns[sendBtns.length - 1])

    const linkedBtns = screen.getAllByRole('button', { name: /Linked Records/i })
    await user.click(linkedBtns[linkedBtns.length - 1])
    expect(screen.getAllByText(/Al Shifa Clinic/i).length).toBeGreaterThan(0)
    expect(screen.getAllByText('Ticket created').length).toBeGreaterThan(0)

    const modalNoteBtns = screen.getAllByRole('button', {
      name: /Add Internal Note/i,
    })
    await user.click(modalNoteBtns[modalNoteBtns.length - 1])
    const modalInputs = screen.getAllByPlaceholderText(/internal note/i)
    await user.type(modalInputs[modalInputs.length - 1], 'Modal note')
    const modalNoteSubmit = screen.getAllByRole('button', {
      name: /Add Internal Note/i,
    })
    await user.click(modalNoteSubmit[modalNoteSubmit.length - 1])
  })

  it('exercises Inbox empty/error/drag-drop states, SLA paused/breached, and property updates', async () => {
    const user = userEvent.setup()

    rolesServer.use(
      http.get('*/api/platform/support/tickets/:id', () =>
        HttpResponse.json({
          success: true,
          data: {
            ...sampleTicketDetail,
            assignedAgentId: 'admin-1',
            assignedAgentName: 'Taboor Admin',
            firstResponseAtUtc: null,
            firstResponseBreached: true,
            resolutionPausedAtUtc: '2026-12-10T10:00:00Z',
            resolutionBreached: false,
            ownerPhone: null,
            tenantName: null,
            links: [],
            relatedTickets: [],
            temporaryAccessRequests: [],
            csat: null,
          },
        }),
      ),
      http.get('*/api/platform/support/tickets/:id/messages', () =>
        HttpResponse.json({
          success: true,
          data: { messages: [], hasMore: false },
        }),
      ),
      http.post('*/api/platform/support/tickets/:id/messages', () =>
        HttpResponse.json(
          { success: false, message: 'Send failed cleanly' },
          { status: 500 },
        ),
      ),
    )

    renderWithHeader(<SupportTicketsPage />)

    // Empty messages state
    expect(await screen.findByText(/No messages yet/i)).toBeInTheDocument()

    // Drag-drop & remove file chip + failed send restores body & shows error toast
    const formEl = document.querySelector('form')
    const file = new File(['abc'], 'drop.png', { type: 'image/png' })
    if (formEl) {
      fireEvent.dragOver(formEl)
      fireEvent.drop(formEl, { dataTransfer: { files: [file] } })
    }
    expect(screen.getByText('drop.png')).toBeInTheDocument()

    const replyBox = screen.getByPlaceholderText(/Write a reply/i)
    await user.type(replyBox, 'Retry message body')
    const sendBtns = screen.getAllByRole('button', { name: /Send Reply/i })
    await user.click(sendBtns[sendBtns.length - 1])

    await waitFor(() => {
      expect(replyBox).toHaveValue('Retry message body')
    })

    // Status & Priority dropdown updates in SupportInboxDetailsPane
    const comboboxes = screen.getAllByRole('combobox')
    expect(comboboxes.length).toBeGreaterThanOrEqual(2)
  })

  it('exercises Inbox filter selects, mobile details sheet, and status/priority changes', async () => {
    const user = userEvent.setup()
    const origWidth = window.innerWidth
    Object.defineProperty(window, 'innerWidth', {
      writable: true,
      configurable: true,
      value: 768,
    })

    renderWithHeader(<SupportTicketsPage />)

    await waitFor(() => {
      expect(screen.getAllByText('TBR-2026-000001').length).toBeGreaterThan(0)
    })

    // Toggle mobile details Sheet when innerWidth < 1024
    await user.click(await screen.findByRole('button', { name: /Details/i }))
    await waitFor(() => {
      expect(screen.getAllByText(/Ticket Details/i).length).toBeGreaterThan(0)
    })
    await user.keyboard('{Escape}')

    // Exercise QuickView & Priority dropdowns in SupportInboxList
    const listCombos = screen.getAllByRole('combobox')
    if (listCombos.length >= 2) {
      await user.click(listCombos[0])
      const openOpt = await screen.findAllByRole('option', { name: /Open/i })
      if (openOpt.length > 0) await user.click(openOpt[0])

      await user.click(listCombos[1])
      const highOpt = await screen.findAllByRole('option', { name: /High/i })
      if (highOpt.length > 0) await user.click(highOpt[0])
    }

    // Exercise Details status & priority selects
    const detailCombos = screen.getAllByRole('combobox')
    if (detailCombos.length >= 4) {
      await user.click(detailCombos[detailCombos.length - 2])
      const resolvedOpts = await screen.findAllByRole('option', {
        name: /Resolved/i,
      })
      if (resolvedOpts.length > 0) await user.click(resolvedOpts[0])

      await user.click(detailCombos[detailCombos.length - 1])
      const urgentOpts = await screen.findAllByRole('option', {
        name: /Urgent/i,
      })
      if (urgentOpts.length > 0) await user.click(urgentOpts[0])
    }

    // Exercise SupportInboxList with pageNumber=2 & hidden internal preview
    cleanup()
    renderWithProviders(
      <SupportInboxList
        tickets={[
          {
            ...sampleTicketListItem,
            id: 'tkt-hidden',
            lastMessagePreview: 'Hidden note',
            lastMessageIsInternal: true,
          },
        ]}
        totalCount={40}
        totalPages={2}
        isLoading={false}
        selectedTicketId="tkt-hidden"
        onSelectTicket={vi.fn()}
        filter={{ pageNumber: 2, pageSize: 20, status: 'Open', source: 'MobileApp' }}
        onFilterChange={vi.fn()}
        savedViews={[]}
        canCreateOnBehalf
        canAddInternalNote={false}
        onOpenCreate={vi.fn()}
        onOpenSaveView={vi.fn()}
      />,
    )
    expect(screen.queryByText(/Hidden note/)).not.toBeInTheDocument()
    const prevSvg = document.querySelector('button svg.lucide-chevron-left')
    if (prevSvg?.parentElement) {
      await user.click(prevSvg.parentElement)
    }

    await act(async () => {
      await i18n.changeLanguage('ar')
    })
    cleanup()
    renderWithProviders(
      <>
        <SupportInboxList
          tickets={[]}
          totalCount={0}
          totalPages={2}
          isLoading={false}
          selectedTicketId={null}
          onSelectTicket={vi.fn()}
          filter={{ pageNumber: 1, pageSize: 20, quickView: 'MyTickets' }}
          onFilterChange={vi.fn()}
          savedViews={[]}
          canCreateOnBehalf={false}
          canAddInternalNote={false}
          onOpenCreate={vi.fn()}
          onOpenSaveView={vi.fn()}
        />
        <SupportInboxList
          tickets={[]}
          totalCount={0}
          totalPages={2}
          isLoading={false}
          selectedTicketId={null}
          onSelectTicket={vi.fn()}
          filter={{ pageNumber: 1, pageSize: 20, quickView: 'Unread' }}
          onFilterChange={vi.fn()}
          savedViews={[]}
          canCreateOnBehalf={false}
          canAddInternalNote={false}
          onOpenCreate={vi.fn()}
          onOpenSaveView={vi.fn()}
        />
        <SupportInboxList
          tickets={[]}
          totalCount={0}
          totalPages={2}
          isLoading={false}
          selectedTicketId={null}
          onSelectTicket={vi.fn()}
          filter={{ pageNumber: 1, pageSize: 20, quickView: 'SlaBreached' }}
          onFilterChange={vi.fn()}
          savedViews={[]}
          canCreateOnBehalf={false}
          canAddInternalNote={false}
          onOpenCreate={vi.fn()}
          onOpenSaveView={vi.fn()}
        />
      </>,
    )
    await act(async () => {
      await i18n.changeLanguage('en')
    })

    Object.defineProperty(window, 'innerWidth', {
      writable: true,
      configurable: true,
      value: origWidth,
    })
  })

  it('renders completed and breached SLA states in SupportTicketInfoSections', () => {
    renderWithProviders(
      <>
        <SupportTicketInfoSections
          ticket={{
            ...sampleTicketDetail,
            firstResponseAtUtc: '2026-12-09T10:15:00Z',
            firstResponseBreached: false,
            resolvedAtUtc: '2026-12-10T11:00:00Z',
            resolutionPausedAtUtc: null,
            resolutionBreached: false,
          }}
          canChangeStatus={false}
          canChangePriority={false}
          canAssign={false}
        />
        <SupportTicketInfoSections
          ticket={{
            ...sampleTicketDetail,
            id: 't-breached',
            firstResponseAtUtc: null,
            firstResponseBreached: true,
            resolvedAtUtc: null,
            closedAtUtc: null,
            resolutionPausedAtUtc: null,
            resolutionBreached: true,
          }}
          canChangeStatus={false}
          canChangePriority={false}
          canAssign={false}
        />
      </>,
    )

    expect(screen.getAllByText(/Completed/i).length).toBeGreaterThanOrEqual(2)
    expect(screen.getByText(/First Response Breached/i)).toBeInTheDocument()
    expect(screen.getByText(/Resolution Breached/i)).toBeInTheDocument()
  })

  it('localizes all Support Activity Timeline event keys and unknown fallback in English and Arabic', async () => {
    const timelineEvents = [
      { id: '1', eventKey: 'support.ticket_created', summary: 'Support.TicketCreated', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:00:00Z', isInternalOnly: false },
      { id: '2', eventKey: 'support.ticket_assigned', summary: 'Support.TicketClaimed', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:01:00Z', isInternalOnly: true },
      { id: '3', eventKey: 'support.ticket_status_changed', summary: 'Support.StatusChanged.InProgress', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:02:00Z', isInternalOnly: false },
      { id: '4', eventKey: 'support.ticket_status_changed', summary: 'Support.StatusChanged.WaitingForCustomer', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:03:00Z', isInternalOnly: false },
      { id: '5', eventKey: 'support.ticket_status_changed', summary: 'Support.StatusChanged.UnknownStatus', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:04:00Z', isInternalOnly: false },
      { id: '6', eventKey: 'support.ticket_priority_changed', summary: 'Support.PriorityChanged', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:05:00Z', isInternalOnly: false },
      { id: '7', eventKey: 'support.ticket_escalated', summary: 'Support.TicketEscalated', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:06:00Z', isInternalOnly: true },
      { id: '8', eventKey: 'support.ticket_resolved', summary: 'support.ticket_resolved', actorName: 'Admin', occurredAtUtc: '2026-12-10T10:07:00Z', isInternalOnly: false },
      { id: '9', eventKey: 'support.unknown_future_event', summary: 'Support.UnknownFutureEvent', actorName: 'System', occurredAtUtc: '2026-12-10T10:08:00Z', isInternalOnly: false },
    ]

    renderWithProviders(
      <SupportTicketInfoSections
        ticket={{
          ...sampleTicketDetail,
          timeline: timelineEvents,
        }}
        canChangeStatus={false}
        canChangePriority={false}
        canAssign={false}
      />,
    )

    expect(screen.getByText('Ticket created')).toBeInTheDocument()
    expect(screen.getByText('Ticket claimed')).toBeInTheDocument()
    expect(screen.getByText('Status changed to In Progress')).toBeInTheDocument()
    expect(screen.getByText('Status changed to Waiting for Customer')).toBeInTheDocument()
    expect(screen.getByText('Ticket status updated')).toBeInTheDocument()
    expect(screen.getByText('Priority changed')).toBeInTheDocument()
    expect(screen.getByText('Ticket escalated')).toBeInTheDocument()
    expect(screen.getByText('Ticket resolved')).toBeInTheDocument()
    expect(screen.getByText('Ticket activity recorded')).toBeInTheDocument()
    expect(screen.queryByText(/Support\.TicketCreated/)).not.toBeInTheDocument()
    expect(screen.queryByText(/Support\.UnknownFutureEvent/)).not.toBeInTheDocument()

    await act(async () => {
      await i18n.changeLanguage('ar')
    })

    expect(screen.getByText('تم إنشاء التذكرة')).toBeInTheDocument()
    expect(screen.getByText('تم استلام التذكرة')).toBeInTheDocument()
    expect(screen.getByText('تم تغيير الحالة إلى قيد التنفيذ')).toBeInTheDocument()
    expect(screen.getByText('تم تغيير الحالة إلى بانتظار العميل')).toBeInTheDocument()
    expect(screen.getByText('تم تسجيل نشاط على التذكرة')).toBeInTheDocument()

    await act(async () => {
      await i18n.changeLanguage('en')
    })
  })

  it('exercises redesigned Support Analytics KPIs, charts, heatmap, agent search, drill-down, and empty states', async () => {
    const user = userEvent.setup()
    rolesServer.use(
      http.get('*/api/platform/support/reports', () =>
        HttpResponse.json({
          success: true,
          data: {
            totalTickets: 24,
            openTickets: 6,
            unassignedTickets: 2,
            resolvedTickets: 18,
            resolutionRatePercent: 75,
            avgFirstResponseMinutes: 14,
            avgResolutionMinutes: 135,
            slaCompliancePercent: 91.7,
            slaBreaches: 2,
            firstResponseBreaches: 1,
            resolutionBreaches: 1,
            reopenRatePercent: 5.5,
            csatAverage: 4.6,
            csatResponseCount: 10,
            feedbackResponseRatePercent: 60,
            previousTotalTickets: 20,
            previousResolutionRatePercent: 70,
            previousSlaCompliancePercent: 88,
            previousAvgFirstResponseMinutes: 18,
            previousCsatAverage: 4.4,
            canCompare: true,
            periodStartUtc: '2026-11-15T00:00:00Z',
            periodEndUtc: '2026-12-14T00:00:00Z',
            timeZoneId: 'Africa/Cairo',
            byStatus: [
              { key: 'Open', labelEn: 'Open', labelAr: 'مفتوحة', count: 6 },
              { key: 'Resolved', labelEn: 'Resolved', labelAr: 'تم الحل', count: 18 },
            ],
            byPriority: [
              { key: 'High', labelEn: 'High', labelAr: 'عالية', count: 10 },
              { key: 'Medium', labelEn: 'Medium', labelAr: 'متوسطة', count: 14 },
            ],
            byCategory: [
              { key: 'tech', labelEn: 'Technical Issues', labelAr: 'مشاكل تقنية', count: 24, filterValue: 'cat-1' },
            ],
            bySource: [
              { key: 'MobileApp', labelEn: 'Mobile App', labelAr: 'تطبيق الجوال', count: 16 },
              { key: 'PlatformAdmin', labelEn: 'Platform Admin', labelAr: 'إدارة المنصة', count: 8 },
            ],
            teams: [
              {
                teamId: 'team-1',
                teamNameEn: 'General Support',
                teamNameAr: 'الدعم العام',
                totalTickets: 24,
                activeTickets: 6,
                resolvedTickets: 18,
                slaCompliancePercent: 91.7,
              },
            ],
            agents: [
              {
                agentUserId: 'admin-1',
                agentName: 'Taboor Admin',
                teamNameEn: 'General Support',
                teamNameAr: 'الدعم العام',
                assignedTickets: 24,
                activeTickets: 6,
                resolvedTickets: 18,
                avgFirstResponseMinutes: 14,
                avgResolutionMinutes: 135,
                slaCompliancePercent: 91.7,
                csatAverage: 4.6,
              },
            ],
            volumeTrend: [
              { bucketKey: '2026-12-12', labelEn: 'Dec 12', labelAr: '12 ديسمبر', createdCount: 10, resolvedCount: 8 },
              { bucketKey: '2026-12-13', labelEn: 'Dec 13', labelAr: '13 ديسمبر', createdCount: 14, resolvedCount: 10 },
            ],
            slaTrend: [
              { bucketKey: '2026-12-12', labelEn: 'Dec 12', labelAr: '12 ديسمبر', firstResponseCompliancePercent: 90, resolutionCompliancePercent: 88, overallCompliancePercent: 90, obligationCount: 10 },
              { bucketKey: '2026-12-13', labelEn: 'Dec 13', labelAr: '13 ديسمبر', firstResponseCompliancePercent: 95, resolutionCompliancePercent: 92, overallCompliancePercent: 93, obligationCount: 14 },
            ],
            peakHeatmap: [
              { dayOfWeek: 0, hourCairo: 10, count: 5 },
              { dayOfWeek: 1, hourCairo: 14, count: 12 },
            ],
            csatDistribution: [
              { rating: 5, count: 7 },
              { rating: 4, count: 3 },
              { rating: 3, count: 0 },
              { rating: 2, count: 0 },
              { rating: 1, count: 0 },
            ],
          },
        }),
      ),
    )

    renderWithProviders(<SupportReportsPage />)

    expect((await screen.findAllByText('24')).length).toBeGreaterThan(0)
    expect(screen.getAllByText('91.7%').length).toBeGreaterThan(0)
    expect(screen.getByText('4.6 / 5')).toBeInTheDocument()
    expect(screen.getByText('Ticket Volume Over Time')).toBeInTheDocument()
    expect(screen.getByText('SLA Compliance Over Time')).toBeInTheDocument()
    expect(screen.getByText('Peak Support Hours')).toBeInTheDocument()

    // Search agent in table
    const searchInput = screen.getByPlaceholderText(/Search agents or teams/i)
    await user.type(searchInput, 'Nonexistent')
    expect(screen.getAllByText(/No data available/i).length).toBeGreaterThan(0)
    await user.clear(searchInput)
    expect(screen.getAllByText('Taboor Admin').length).toBeGreaterThan(0)

    // Click heatmap cell & drill-down button
    const heatCell = screen.getByRole('button', { name: /Sun 10:00: 5/i })
    fireEvent.mouseEnter(heatCell)
    expect(screen.getByText(/Sun · 10:00/i)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /General Support/i }))
  })

  it('exercises redesigned Support Settings dialogs, filters, validation, holidays, and Arabic RTL', async () => {
    const user = userEvent.setup()
    renderWithHeader(<SupportSettingsPage />)

    await waitFor(() => {
      expect(
        screen.getByLabelText(/Auto-close Resolved Tickets/i),
      ).toBeInTheDocument()
    })

    // 1. General validation error & valid save
    const autoClose = screen.getByLabelText(/Auto-close Resolved Tickets/i)
    await user.clear(autoClose)
    await user.type(autoClose, '0')
    expect(screen.getByText(/Value must be between 1 and 720/i)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Save Changes/i })).toBeDisabled()
    await user.clear(autoClose)
    await user.type(autoClose, '48')

    // 2. Working Hours holiday add/remove + day toggle
    await user.click(screen.getByRole('button', { name: /Working Hours/i }))
    const whCheckboxes = screen.getAllByRole('checkbox')
    await user.click(whCheckboxes[0])
    await user.click(whCheckboxes[0])
    const dateInput = document.querySelector('input[type="date"]') as HTMLInputElement
    fireEvent.change(dateInput, { target: { value: '2026-12-25' } })
    await user.click(screen.getByRole('button', { name: /Add Holiday/i }))
    expect(screen.getByText('2026-12-25')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Delete 2026-12-25/i }))
    expect(screen.queryByText('2026-12-25')).not.toBeInTheDocument()

    // 3. Teams: search, view details, edit team
    await user.click(screen.getByRole('button', { name: /^Teams$/i }))
    const teamSearch = screen.getByPlaceholderText(/Search teams/i)
    await user.type(teamSearch, 'Nonexistent')
    expect(screen.getByText(/No matching records found/i)).toBeInTheDocument()
    await user.clear(teamSearch)
    await user.click(screen.getByRole('button', { name: /View Details/i }))
    expect(screen.getAllByText(/Tier 1 Support/i).length).toBeGreaterThan(1)
    await user.click(screen.getAllByRole('button', { name: /Close/i })[0])
    await user.click(screen.getByRole('button', { name: /^Edit$/i }))
    const customHoursCb = screen.getAllByLabelText(/Custom Working Hours/i)[0]
    await user.click(customHoursCb)
    const timeInputs = document.querySelectorAll('[role="dialog"] input[type="time"]')
    if (timeInputs.length >= 2) {
      fireEvent.change(timeInputs[0], { target: { value: '08:00' } })
      fireEvent.change(timeInputs[1], { target: { value: '16:00' } })
    }
    const dialogCheckboxes = document.querySelectorAll('[role="dialog"] [role="checkbox"]')
    if (dialogCheckboxes.length >= 2) {
      await user.click(dialogCheckboxes[1])
    }
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })

    // 4. Agents: search, edit agent, and add new agent
    await user.click(screen.getByRole('button', { name: /^Agents$/i }))
    const agentSearch = screen.getByPlaceholderText(/Search agents/i)
    await user.type(agentSearch, 'Support Admin')
    await user.click(screen.getByRole('button', { name: /^Edit$/i }))
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })
    await user.click(screen.getByRole('button', { name: /Add \/ Configure Agent/i }))
    await user.click(screen.getByRole('button', { name: /Cancel/i }))

    // 5. Categories: search, toggle active, edit, confirm delete
    await user.click(screen.getByRole('button', { name: /^Categories$/i }))
    await user.click(screen.getByRole('button', { name: /Deactivate/i }))
    await user.click(screen.getByRole('button', { name: /^Edit$/i }))
    await user.click(screen.getByRole('button', { name: /Cancel/i }))
    await user.click(screen.getByRole('button', { name: /^Delete$/i }))
    expect(screen.getByText(/Confirm Deletion/i)).toBeInTheDocument()
    const catDeleteConfirm = screen.getAllByRole('button', { name: /^Delete$/i })
    await user.click(catDeleteConfirm[catDeleteConfirm.length - 1])

    // 6. Canned Responses: preview, insert variable, confirm delete
    await user.click(screen.getAllByRole('button', { name: /Canned Responses/i })[0])
    await user.click(screen.getByRole('button', { name: /^Edit$/i }))
    await user.click(screen.getByRole('button', { name: /Preview/i }))
    await user.click(screen.getByRole('button', { name: '{{ticket_number}}' }))
    const cannedTitle = screen.getByLabelText(/Title \(English\)/i)
    await user.clear(cannedTitle)
    await user.type(cannedTitle, 'Updated Greeting')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })
    await user.click(screen.getByRole('button', { name: /^Delete$/i }))
    const cannedDeleteConfirm = screen.getAllByRole('button', { name: /^Delete$/i })
    await user.click(cannedDeleteConfirm[cannedDeleteConfirm.length - 1])

    // 7. Notifications, Attachments, Temp Access, Feedback, Abuse, and SLA saves
    await user.click(screen.getAllByRole('button', { name: /Notifications/i }).at(-1)!)
    await user.click(screen.getAllByRole('checkbox')[1])
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    await user.click(screen.getByRole('button', { name: /Attachments/i }))
    const maxImg = screen.getByLabelText(/Max Image Size/i)
    await user.clear(maxImg)
    await user.type(maxImg, '12')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    await user.click(screen.getByRole('button', { name: /Temporary Support Access/i }))
    const maxTemp = screen.getByLabelText(/Maximum Temporary Access Duration/i)
    await user.clear(maxTemp)
    await user.type(maxTemp, '12')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    await user.click(screen.getByRole('button', { name: /Customer Feedback/i }))
    const csatWin = screen.getByLabelText(/CSAT Submission Window/i)
    await user.clear(csatWin)
    await user.type(csatWin, '14')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    await user.click(screen.getByRole('button', { name: /Abuse Protection/i }))
    const maxDaily = screen.getByLabelText(/Max New Tickets per Day/i)
    await user.clear(maxDaily)
    await user.type(maxDaily, '8')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    await user.click(screen.getByRole('button', { name: /SLA Policies/i }))
    const slaInputs = document.querySelectorAll('table input[type="number"]')
    await user.clear(slaInputs[0])
    await user.type(slaInputs[0], '180')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))

    // 7b. Trigger 409 Conflict on save
    rolesServer.use(
      http.put('*/api/platform/support/settings', () =>
        HttpResponse.json(
          { success: false, message: 'Conflict' },
          { status: 409 },
        ),
      ),
    )
    await user.click(screen.getByRole('button', { name: /^General Settings$/i }))
    const autoClose2 = screen.getByLabelText(/Auto-close Resolved Tickets/i)
    await user.clear(autoClose2)
    await user.type(autoClose2, '60')
    await user.click(screen.getByRole('button', { name: /Save Changes/i }))
    await user.click(screen.getByRole('button', { name: /Discard Changes/i }))

    // 7c. Canned & Category search filters
    await user.click(screen.getByRole('button', { name: /^Categories$/i }))
    await user.type(screen.getByPlaceholderText(/Search categories/i), 'Nonexistent')
    expect(screen.getByText(/No matching records found/i)).toBeInTheDocument()
    await user.click(screen.getAllByRole('button', { name: /Canned Responses/i })[0])
    await user.type(screen.getByPlaceholderText(/Search canned responses/i), 'Nonexistent')
    expect(screen.getByText(/No canned responses found/i)).toBeInTheDocument()

    // 8. Pure config helpers & SLA/Working Hours branches
    const {
      parseWorkingHoursJson,
      parseHolidaysJson,
      parseSlaTargetsJson,
      pickSectionSettingsFields,
      ALL_SUPPORT_SETTINGS_SECTIONS,
    } = await import('../components/settings/support-settings-config')
    expect(parseWorkingHoursJson('{bad-json')).toBeTruthy()
    expect(parseWorkingHoursJson('{"sunday":{"isWorkingDay":false,"start":"10:00","end":"16:00"}}').sunday.start).toBe('10:00')
    expect(parseHolidaysJson('{bad')).toEqual([])
    expect(parseHolidaysJson('[" 2026-05-01 ", 123]')).toEqual(['2026-05-01'])
    expect(parseSlaTargetsJson('{bad')).toBeTruthy()
    expect(parseSlaTargetsJson('{"Urgent":{"firstResponseMinutes":5,"resolutionMinutes":30}}').Urgent.firstResponseMinutes).toBe(5)
    const dummySettings = {
      autoCloseResolvedHours: 48,
      archiveAfterClosedDays: 90,
      attachmentRetentionDays: 365,
      autoAssignmentEnabled: true,
      timezoneId: 'Africa/Cairo',
      workingHoursJson: '{}',
      holidaysJson: '[]',
      slaTargetsJson: '{}',
      slaWarningThresholdPercent: 80,
      autoEscalationEnabled: true,
      maxImageMb: 10,
      maxDocumentMb: 20,
      maxVideoMb: 50,
      maxAudioMb: 10,
      maxAttachmentsPerMessage: 5,
      maxNewTicketsPerDay: 5,
      maxSimultaneousActiveTickets: 3,
      maxMessagesPerMinute: 30,
      maxMessageLength: 5000,
      maxSubjectLength: 200,
      csatEnabled: true,
      csatWindowDays: 7,
      maxTempAccessHours: 24,
      inAppNotificationsEnabled: true,
      emailNotificationsEnabled: true,
      suppressEmailWhenViewing: true,
      concurrencyStamp: 's1',
    }
    for (const sec of ALL_SUPPORT_SETTINGS_SECTIONS) {
      expect(pickSectionSettingsFields(sec, dummySettings, dummySettings)).toBeTruthy()
    }

    // 9. Mobile navigation sheet & Arabic RTL + partial permissions
    await user.click(screen.getAllByRole('button', { name: /Canned Responses/i })[0])
    const sheetBtns = screen.getAllByRole('button', { name: /General Settings/i })
    await user.click(sheetBtns[sheetBtns.length - 1])

    // 9b. Unsaved Changes guard: Stay & Keep Editing
    const gInput = screen.getByLabelText(/Auto-close Resolved Tickets/i)
    await user.clear(gInput)
    await user.type(gInput, '65')
    await user.click(screen.getByRole('button', { name: /Agents/i }))
    await user.click(screen.getByRole('button', { name: /Stay & Keep Editing/i }))
    expect(screen.getByLabelText(/Auto-close Resolved Tickets/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Discard Changes/i }))

    await i18n.changeLanguage('ar')
    await waitFor(() => {
      expect(screen.getAllByText('الردود الجاهزة').length).toBeGreaterThan(0)
    })

    setMockMyPermissions(['Platform.Support.ManageTeams'])
    renderWithHeader(<SupportSettingsPage />)
    await waitFor(() => {
      expect(screen.getAllByRole('button', { name: /^الفرق$/i }).length).toBeGreaterThan(0)
    })
  }, 15000)

  it('exercises Concept 3 three-column contextual summaries, units, read-only state, and filter branches', async () => {
    const user = userEvent.setup()
    const { SupportSettingsContextSummary } = await import(
      '../components/settings/SupportSettingsContextSummary'
    )
    const { SupportSettingsForms } = await import(
      '../components/settings/SupportSettingsForms'
    )
    const sampleSettings = {
      autoCloseResolvedHours: 48,
      archiveAfterClosedDays: 90,
      attachmentRetentionDays: 365,
      autoAssignmentEnabled: true,
      timezoneId: 'Africa/Cairo',
      workingHoursJson: JSON.stringify({
        sunday: { isWorkingDay: true, start: '09:00', end: '17:00' },
        monday: { isWorkingDay: true, start: '09:00', end: '17:00' },
        tuesday: { isWorkingDay: true, start: '09:00', end: '17:00' },
        wednesday: { isWorkingDay: true, start: '09:00', end: '17:00' },
        thursday: { isWorkingDay: true, start: '09:00', end: '17:00' },
        friday: { isWorkingDay: false, start: '09:00', end: '17:00' },
        saturday: { isWorkingDay: false, start: '09:00', end: '17:00' },
      }),
      holidaysJson: '["2026-01-07"]',
      slaTargetsJson: JSON.stringify({
        Low: { firstResponseMinutes: 240, resolutionMinutes: 2880 },
        Medium: { firstResponseMinutes: 120, resolutionMinutes: 1440 },
        High: { firstResponseMinutes: 60, resolutionMinutes: 480 },
        Urgent: { firstResponseMinutes: 15, resolutionMinutes: 120 },
      }),
      slaWarningThresholdPercent: 80,
      autoEscalationEnabled: false,
      maxImageMb: 10,
      maxDocumentMb: 20,
      maxVideoMb: 50,
      maxAudioMb: 10,
      maxAttachmentsPerMessage: 5,
      maxNewTicketsPerDay: 5,
      maxSimultaneousActiveTickets: 3,
      maxMessagesPerMinute: 30,
      maxMessageLength: 5000,
      maxSubjectLength: 200,
      csatEnabled: true,
      csatWindowDays: 7,
      maxTempAccessHours: 24,
      inAppNotificationsEnabled: true,
      emailNotificationsEnabled: false,
      suppressEmailWhenViewing: true,
      concurrencyStamp: 's-1',
    }

    const configSections = [
      'general',
      'sla',
      'working-hours',
      'assignment',
      'notifications',
      'attachments',
      'temp-access',
      'feedback',
      'abuse',
      'teams',
    ] as const

    renderWithProviders(
      <div>
        {configSections.map((sec) => (
          <SupportSettingsContextSummary
            key={sec}
            sectionId={sec}
            persisted={sampleSettings}
            isDirty={sec === 'general'}
          />
        ))}
        <SupportSettingsForms
          sectionId="general"
          settings={sampleSettings}
          canEdit={false}
          onDirtyChange={vi.fn()}
          onConflictRefetch={vi.fn().mockResolvedValue(undefined)}
        />
      </div>,
    )

    expect(
      screen.getByText(/Auto-close resolved tickets after 48 hours/i),
    ).toBeInTheDocument()
    expect(screen.getByText(/Unsaved/i)).toBeInTheDocument()
    expect(
      screen.getByText(/Read-only access/i),
    ).toBeInTheDocument()

    // Verify clean SupportSettingsPage hides Save Bar until edited, then shows it
    cleanup()
    renderWithHeader(<SupportSettingsPage />)
    await waitFor(() => {
      expect(
        screen.getByLabelText(/Auto-close Resolved Tickets/i),
      ).toBeInTheDocument()
    })
    expect(
      screen.queryByRole('button', { name: /Save Changes/i }),
    ).not.toBeInTheDocument()

    const editableInput = screen.getByLabelText(
      /Auto-close Resolved Tickets/i,
    )
    await user.clear(editableInput)
    await user.type(editableInput, '36')
    expect(
      screen.getByRole('button', { name: /Save Changes/i }),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Discard Changes/i }))
    await waitFor(() => {
      expect(
        screen.queryByRole('button', { name: /Save Changes/i }),
      ).not.toBeInTheDocument()
    })

    // Cover read-only (canManage=false) entity tables, empty searches, and Settings primitives variants
    const { SettingsPageHeader, SettingsGroup, SettingsRow, SettingsContextPanel } =
      await import('#/components/settings')
    const { SupportTeamsSettings } = await import(
      '../components/settings/SupportTeamsSettings'
    )
    const { SupportAgentsSettings } = await import(
      '../components/settings/SupportAgentsSettings'
    )
    const { SupportCategoriesSettings } = await import(
      '../components/settings/SupportCategoriesSettings'
    )
    const { SupportCannedResponsesSettings } = await import(
      '../components/settings/SupportCannedResponsesSettings'
    )

    cleanup()
    renderWithProviders(
      <div>
        <SettingsPageHeader title="Header Only" actions={<span>Action</span>} />
        <SettingsGroup title="With Actions" description="Desc" actions={<span>Act</span>} divided={false}>
          <SettingsRow title="Required Row" required>
            <span>Val</span>
          </SettingsRow>
        </SettingsGroup>
        <SettingsGroup>
          <SettingsRow title="Minimal Row">
            <span>Val2</span>
          </SettingsRow>
        </SettingsGroup>
        <SettingsContextPanel
          aboutTitle="About"
          aboutDescription="Desc"
          policiesTitle="Policies"
          policies={[]}
        />
        <SupportTeamsSettings canManage={false} />
        <SupportAgentsSettings canManage={false} />
        <SupportCategoriesSettings canManage={false} />
        <SupportCannedResponsesSettings canManage={false} />
      </div>,
    )

    expect(screen.getByText('Header Only')).toBeInTheDocument()
    const agentSearchRo = screen.getByPlaceholderText(/Search agents/i)
    await user.type(agentSearchRo, 'NoMatchXYZ')
    expect(screen.getByText(/No matching records found/i)).toBeInTheDocument()
  }, 15000)

  it('persists SupportPresenceControl state from backend, avoids Available flash, rolls back failed updates, and syncs via SignalR', async () => {
    const user = userEvent.setup()
    let currentServerPresence: 'Available' | 'Busy' | 'Away' | 'Offline' = 'Busy'
    let resolveDelayedGet: (() => void) | null = null

    rolesServer.use(
      http.get('*/api/platform/support/presence/me', async () => {
        if (resolveDelayedGet) {
          await new Promise<void>((resolve) => {
            const done = resolveDelayedGet
            resolveDelayedGet = null
            done?.()
            setTimeout(resolve, 40)
          })
        }
        return HttpResponse.json({ success: true, data: currentServerPresence })
      }),
      http.put('*/api/platform/support/presence', async ({ request }) => {
        const body = (await request.json()) as { status: 'Available' | 'Busy' | 'Away' | 'Offline' }
        if (body.status === 'Offline') {
          return HttpResponse.json({ success: false, message: 'Server error' }, { status: 500 })
        }
        currentServerPresence = body.status
        return HttpResponse.json({ success: true, data: body.status })
      }),
    )

    // 1. Delayed load must NOT flash 'Available' while pending
    resolveDelayedGet = () => {}
    renderWithProviders(<SupportPresenceControl />)
    expect(screen.queryByText('Available')).not.toBeInTheDocument()

    // 2. Once resolved, persisted 'Busy' is shown
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Support Status/i })).toHaveTextContent(/Busy/i)
    })

    // 3. Simulated refresh (unmount + remount) preserves 'Busy'
    cleanup()
    renderWithProviders(<SupportPresenceControl />)
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Support Status/i })).toHaveTextContent(/Busy/i)
    })

    // 4. Failed update to Offline rolls back cleanly to 'Busy'
    await user.click(screen.getByRole('button', { name: /Support Status/i }))
    await user.click(await screen.findByText('Offline'))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Support Status/i })).toHaveTextContent(/Busy/i)
    })

    // 5. SignalR AgentPresenceUpdated invalidates myPresence and syncs new status ('Away')
    const { useSupportSignalR } = await import('../hooks/use-support-signalr')
    function SignalRMount() {
      useSupportSignalR('user-1')
      return <SupportPresenceControl />
    }
    cleanup()
    renderWithProviders(<SignalRMount />)
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Support Status/i })).toHaveTextContent(/Busy/i)
    })
    currentServerPresence = 'Away'
    await act(async () => {
      signalrHandlers['AgentPresenceUpdated']({ userId: 'user-1', status: 'Away' })
    })
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Support Status/i })).toHaveTextContent(/Away/i)
    })
  })
})
