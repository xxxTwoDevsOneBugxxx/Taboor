import { HttpResponse, http } from 'msw'
import type {
  HistoryActorOption,
  HistoryDetail,
  HistoryFiltersResponse,
  HistoryItem,
  HistorySummary,
  RecordHistoryViewPayload,
} from '#/feature/history/history-types'
import type { RoleActivityItem } from '#/feature/roles/roles-types'

const INITIAL_HISTORY_ITEMS: HistoryDetail[] = [
  {
    id: 'hist-1',
    createdAt: new Date().toISOString(),
    actorUserId: 'u-1',
    actorDisplayName: 'Taboor Admin',
    actorEmail: 'admin@taboor.com',
    eventKey: 'plans.updated',
    actionKey: 'update',
    moduleKey: 'plans',
    actionLabel: 'Update',
    eventTitle: 'Updated plan details',
    moduleLabel: 'Plans Management',
    entityType: 'Plan',
    entityId: '1',
    resourceName: 'Starter',
    targetUserId: null,
    tenantId: null,
    branchId: null,
    scope: 'Platform',
    scopeLabel: 'Platform',
    outcome: 'Success',
    outcomeLabel: 'Success',
    reason: null,
    canNavigateToResource: true,
    resourceRoute: '/plans?planId=1',
    hasChanges: true,
    changeCount: 1,
    canViewSensitiveData: true,
    ipAddress: '127.0.0.1',
    userAgent: 'Vitest/1.0',
    correlationId: 'corr-1',
    retentionExpiresAt: null,
    retentionPolicyVersion: 1,
    changes: [
      {
        fieldKey: 'monthlyPrice',
        fieldLabel: 'Monthly Price',
        previousValue: '100',
        newValue: '199',
        valueType: 'number',
        isSensitive: false,
      },
    ],
    metadata: null,
  },
  {
    id: 'hist-2',
    createdAt: new Date(Date.now() - 86_400_000).toISOString(),
    actorUserId: 'u-2',
    actorDisplayName: 'Security Officer',
    actorEmail: 'sec@taboor.com',
    eventKey: 'users.blocked',
    actionKey: 'block',
    moduleKey: 'users',
    actionLabel: 'Block',
    eventTitle: 'Blocked user',
    moduleLabel: 'Users Management',
    entityType: 'User',
    entityId: 'u-99',
    resourceName: 'Test User',
    targetUserId: 'u-99',
    tenantId: null,
    branchId: null,
    scope: 'Platform',
    scopeLabel: 'Platform',
    outcome: 'Success',
    outcomeLabel: 'Success',
    reason: 'Policy violation',
    canNavigateToResource: true,
    resourceRoute: '/users?userId=u-99',
    hasChanges: true,
    changeCount: 1,
    canViewSensitiveData: true,
    ipAddress: '10.0.0.2',
    userAgent: 'Vitest/1.0',
    correlationId: 'corr-2',
    retentionExpiresAt: null,
    retentionPolicyVersion: 1,
    changes: [
      {
        fieldKey: 'reason',
        fieldLabel: 'Reason',
        previousValue: null,
        newValue: 'Policy violation',
        valueType: 'text',
        isSensitive: false,
      },
    ],
    metadata: null,
  },
  {
    id: 'hist-3',
    createdAt: new Date(Date.now() - 2 * 86_400_000).toISOString(),
    actorUserId: 'u-1',
    actorDisplayName: 'Taboor Admin',
    actorEmail: 'admin@taboor.com',
    eventKey: 'roles.viewed',
    actionKey: 'view',
    moduleKey: 'roles',
    actionLabel: 'View',
    eventTitle: 'Viewed role details',
    moduleLabel: 'Roles & Permissions',
    entityType: 'Role',
    entityId: 'role-1',
    resourceName: 'Support Lead',
    targetUserId: null,
    tenantId: null,
    branchId: null,
    scope: 'Platform',
    scopeLabel: 'Platform',
    outcome: 'Success',
    outcomeLabel: 'Success',
    reason: null,
    canNavigateToResource: true,
    resourceRoute: '/roles?roleId=role-1',
    hasChanges: false,
    changeCount: 0,
    canViewSensitiveData: true,
    ipAddress: '127.0.0.1',
    userAgent: 'Vitest/1.0',
    correlationId: 'corr-3',
    retentionExpiresAt: new Date(Date.now() + 90 * 86_400_000).toISOString(),
    retentionPolicyVersion: 1,
    changes: [],
    metadata: null,
  },
]

let mockHistoryStore: HistoryDetail[] = INITIAL_HISTORY_ITEMS.map((i) => ({ ...i }))
let mockViewRequests: RecordHistoryViewPayload[] = []
let mockSensitiveAllowed = true

export function resetMockHistoryStore() {
  mockHistoryStore = INITIAL_HISTORY_ITEMS.map((i) => ({ ...i }))
  mockViewRequests = []
  mockSensitiveAllowed = true
}

export function setMockHistorySensitive(allowed: boolean) {
  mockSensitiveAllowed = allowed
}

export function getRecordedViewRequests() {
  return [...mockViewRequests]
}

export const historyHandlers = [
  http.get('*/api/platform/history/summary', () => {
    const todayStart = new Date()
    todayStart.setHours(0, 0, 0, 0)
    const views = mockHistoryStore.filter((x) => x.actionKey === 'view').length
    const summary: HistorySummary = {
      totalRecords: mockHistoryStore.length,
      todayActivity: mockHistoryStore.filter(
        (x) => new Date(x.createdAt) >= todayStart,
      ).length,
      dataChanges: mockHistoryStore.length - views,
      viewActivity: views,
    }
    return HttpResponse.json({ success: true, data: summary })
  }),

  http.get('*/api/platform/history/filters', () => {
    const filters: HistoryFiltersResponse = {
      modules: [
        { key: 'roles', label: 'Roles & Permissions' },
        { key: 'users', label: 'Users Management' },
        { key: 'plans', label: 'Plans Management' },
        { key: 'tenants', label: 'Tenants Management' },
        { key: 'history', label: 'History & Audit Logs' },
      ],
      actions: [
        { key: 'create', label: 'Create' },
        { key: 'update', label: 'Update' },
        { key: 'block', label: 'Block' },
        { key: 'view', label: 'View' },
      ],
    }
    return HttpResponse.json({ success: true, data: filters })
  }),

  http.get('*/api/platform/history/actors', () => {
    const actors: HistoryActorOption[] = [
      {
        actorUserId: 'u-1',
        displayName: 'Taboor Admin',
        email: mockSensitiveAllowed ? 'admin@taboor.com' : null,
      },
      {
        actorUserId: 'u-2',
        displayName: 'Security Officer',
        email: mockSensitiveAllowed ? 'sec@taboor.com' : null,
      },
    ]
    return HttpResponse.json({ success: true, data: actors })
  }),

  http.post('*/api/platform/history/views', async ({ request }) => {
    const payload = (await request.json()) as RecordHistoryViewPayload
    const alreadyExists = mockViewRequests.some(
      (r) => r.interactionId === payload.interactionId,
    )
    if (!alreadyExists) {
      mockViewRequests.push(payload)
    }
    return HttpResponse.json({
      success: true,
      data: { recorded: !alreadyExists },
    })
  }),

  http.get('*/api/platform/history/:id', ({ params }) => {
    const found = mockHistoryStore.find((x) => x.id === params.id)
    if (!found) {
      return HttpResponse.json(
        { success: false, message: 'History record not found.' },
        { status: 404 },
      )
    }
    return HttpResponse.json({
      success: true,
      data: {
        ...found,
        canViewSensitiveData: mockSensitiveAllowed,
        ipAddress: mockSensitiveAllowed ? found.ipAddress : null,
        userAgent: mockSensitiveAllowed ? found.userAgent : null,
        correlationId: mockSensitiveAllowed ? found.correlationId : null,
        actorEmail: mockSensitiveAllowed ? found.actorEmail : null,
      },
    })
  }),

  http.get('*/api/platform/history', ({ request }) => {
    const url = new URL(request.url)
    const search = url.searchParams.get('search')?.toLowerCase() ?? ''
    const moduleKey = url.searchParams.get('moduleKey') ?? ''
    const actionKey = url.searchParams.get('actionKey') ?? ''
    const actorUserId = url.searchParams.get('actorUserId') ?? ''
    const viewsOnly = url.searchParams.get('viewsOnly')
    const pageNumber = Number(url.searchParams.get('pageNumber') ?? '1')
    const pageSize = Number(url.searchParams.get('pageSize') ?? '20')

    let filtered = [...mockHistoryStore]
    if (moduleKey) filtered = filtered.filter((x) => x.moduleKey === moduleKey)
    if (actionKey) filtered = filtered.filter((x) => x.actionKey === actionKey)
    if (actorUserId)
      filtered = filtered.filter((x) => x.actorUserId === actorUserId)
    if (viewsOnly === 'true')
      filtered = filtered.filter((x) => x.actionKey === 'view')
    if (viewsOnly === 'false')
      filtered = filtered.filter((x) => x.actionKey !== 'view')
    if (search) {
      filtered = filtered.filter(
        (x) =>
          x.actorDisplayName.toLowerCase().includes(search) ||
          x.eventTitle.toLowerCase().includes(search) ||
          (x.resourceName ?? '').toLowerCase().includes(search) ||
          x.moduleLabel.toLowerCase().includes(search),
      )
    }

    const totalCount = filtered.length
    const totalPages = totalCount === 0 ? 0 : Math.ceil(totalCount / pageSize)
    const start = (pageNumber - 1) * pageSize
    const items: HistoryItem[] = filtered
      .slice(start, start + pageSize)
      .map((x) => ({
        ...x,
        actorEmail: mockSensitiveAllowed ? x.actorEmail : null,
      }))

    return HttpResponse.json({
      success: true,
      data: {
        items,
        totalCount,
        pageNumber,
        pageSize,
        totalPages,
      },
    })
  }),

  http.get('*/api/platform/roles/:id/activity', () => {
    const items: RoleActivityItem[] = [
      {
        id: 'ra-1',
        action: 'Role.Updated',
        actorUserId: 'u-1',
        actorDisplayName: 'Taboor Admin',
        actorEmail: 'admin@taboor.com',
        eventKey: 'roles.updated',
        actionKey: 'update',
        eventTitle: 'Updated role',
        actionLabel: 'Update',
        outcome: 'Success',
        outcomeLabel: 'Success',
        createdAt: new Date().toISOString(),
        changes: [
          {
            fieldKey: 'name',
            fieldLabel: 'Name',
            previousValue: 'Support',
            newValue: 'Support Lead',
            valueType: 'text',
            isSensitive: false,
          },
        ],
      },
    ]
    return HttpResponse.json({
      success: true,
      data: items,
      pagination: {
        pageNumber: 1,
        pageSize: 15,
        totalCount: items.length,
        totalPages: 1,
      },
    })
  }),
]
