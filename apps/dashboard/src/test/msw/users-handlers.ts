import { HttpResponse, http } from 'msw'
import type {
  TenantLookup,
  UserAuditLog,
  UserDetail,
  UserListItem,
  UserSession,
} from '#/feature/users/users-types'

const INITIAL_USERS: UserDetail[] = [
  {
    id: 'user-1',
    fullName: 'Sara Mohamed',
    email: 'sara@taboor.com',
    pendingEmail: null,
    phoneNumber: '+201001234567',
    maskedNationalId: '2990****1234',
    preferredLanguage: 'en',
    status: 'Active',
    emailConfirmed: true,
    hasPassword: true,
    isActivated: true,
    isBlocked: false,
    blockedAt: null,
    blockedUntil: null,
    blockedByUserId: null,
    blockReason: null,
    isLockedOut: false,
    lockoutEnd: null,
    accessFailedCount: 0,
    isDeleted: false,
    deletedAt: null,
    deletedByUserId: null,
    lastLoginAt: '2026-12-07T10:00:00Z',
    createdAt: '2026-11-01T10:00:00Z',
    updatedAt: null,
    roles: [
      {
        id: 'r-admin',
        name: 'PlatformAdmin',
        isActive: true,
        isSystemRole: true,
      },
    ],
    effectivePermissions: ['Platform.Users.View', 'Platform.Users.Create'],
    memberships: [
      {
        membershipId: 'mem-1',
        tenantId: 't-1',
        tenantName: 'Al-Amal Clinic',
        tenantSlug: 'al-amal',
        role: 'Owner',
        jobTitle: 'Founder',
        isActive: true,
        joinedAt: '2026-11-02T10:00:00Z',
      },
    ],
    latestInvitation: null,
  },
  {
    id: 'user-2',
    fullName: 'Karim Adel',
    email: 'karim@taboor.com',
    pendingEmail: null,
    phoneNumber: '+201112223334',
    maskedNationalId: null,
    preferredLanguage: 'ar',
    status: 'Invited',
    emailConfirmed: false,
    hasPassword: false,
    isActivated: false,
    isBlocked: false,
    blockedAt: null,
    blockedUntil: null,
    blockedByUserId: null,
    blockReason: null,
    isLockedOut: false,
    lockoutEnd: null,
    accessFailedCount: 0,
    isDeleted: false,
    deletedAt: null,
    deletedByUserId: null,
    lastLoginAt: null,
    createdAt: '2026-12-05T10:00:00Z',
    updatedAt: null,
    roles: [
      {
        id: 'r-support',
        name: 'Support Reviewer',
        isActive: true,
        isSystemRole: false,
      },
    ],
    effectivePermissions: ['Platform.Users.View'],
    memberships: [],
    latestInvitation: {
      id: 'inv-1',
      invitedEmail: 'karim@taboor.com',
      status: 'Pending',
      isExpired: false,
      expiresAt: '2026-12-09T10:00:00Z',
      createdAt: '2026-12-05T10:00:00Z',
      sentAt: '2026-12-05T10:00:00Z',
      acceptedAt: null,
      cancelledAt: null,
      invitedByUserId: 'u-1',
      invitedByName: 'Taboor Admin',
      deliveryFailed: false,
      deliveryError: null,
    },
  },
  {
    id: 'user-3',
    fullName: 'Nadia Blocked',
    email: 'nadia@taboor.com',
    pendingEmail: null,
    phoneNumber: null,
    maskedNationalId: null,
    preferredLanguage: 'en',
    status: 'Blocked',
    emailConfirmed: true,
    hasPassword: true,
    isActivated: true,
    isBlocked: true,
    blockedAt: '2026-12-06T10:00:00Z',
    blockedUntil: '2026-12-20T10:00:00Z',
    blockedByUserId: 'u-1',
    blockReason: 'Security review',
    isLockedOut: false,
    lockoutEnd: null,
    accessFailedCount: 0,
    isDeleted: false,
    deletedAt: null,
    deletedByUserId: null,
    lastLoginAt: '2026-12-01T10:00:00Z',
    createdAt: '2026-11-15T10:00:00Z',
    updatedAt: null,
    roles: [],
    effectivePermissions: [],
    memberships: [],
    latestInvitation: null,
  },
  {
    id: 'user-deleted',
    fullName: 'Old Deleted User',
    email: 'deleted@taboor.com',
    pendingEmail: null,
    phoneNumber: null,
    maskedNationalId: null,
    preferredLanguage: 'en',
    status: 'Deleted',
    emailConfirmed: true,
    hasPassword: true,
    isActivated: true,
    isBlocked: false,
    blockedAt: null,
    blockedUntil: null,
    blockedByUserId: null,
    blockReason: null,
    isLockedOut: false,
    lockoutEnd: null,
    accessFailedCount: 0,
    isDeleted: true,
    deletedAt: '2026-12-04T10:00:00Z',
    deletedByUserId: 'u-1',
    lastLoginAt: null,
    createdAt: '2026-10-01T10:00:00Z',
    updatedAt: null,
    roles: [],
    effectivePermissions: [],
    memberships: [],
    latestInvitation: null,
  },
]

const MOCK_TENANTS: TenantLookup[] = [
  { id: 't-1', name: 'Al-Amal Clinic', slug: 'al-amal', status: 'Active' },
  { id: 't-2', name: 'Nile Salon', slug: 'nile-salon', status: 'Active' },
]

const MOCK_SESSIONS: UserSession[] = [
  {
    sessionId: 'sess-1',
    clientType: 'Web',
    deviceName: 'Chrome on Windows',
    operatingSystem: 'Windows',
    browser: 'Chrome',
    ipAddress: '127.0.0.1',
    createdAt: '2026-12-07T08:00:00Z',
    lastActiveAt: '2026-12-07T10:00:00Z',
    expiresAt: '2026-12-14T10:00:00Z',
  },
]

const MOCK_ACTIVITY: UserAuditLog[] = [
  {
    id: 'log-1',
    actorUserId: 'u-1',
    actorEmailSnapshot: 'admin@taboor.com',
    actorNameSnapshot: 'Taboor Admin',
    action: 'UserCreated',
    entityType: 'User',
    entityId: 'user-1',
    previousValuesJson: null,
    newValuesJson: '{"email":"sara@taboor.com"}',
    metadataJson: null,
    ipAddress: '127.0.0.1',
    outcome: 'Success',
    createdAt: '2026-11-01T10:00:00Z',
  },
]

let mockUsersStore: UserDetail[] = structuredClone(INITIAL_USERS)

export function resetMockUsersStore() {
  mockUsersStore = structuredClone(INITIAL_USERS)
}

export function setMockUsers(users: UserDetail[]) {
  mockUsersStore = structuredClone(users)
}

function toListItem(u: UserDetail): UserListItem {
  return {
    id: u.id,
    fullName: u.fullName,
    email: u.email,
    phoneNumber: u.phoneNumber,
    status: u.status,
    emailConfirmed: u.emailConfirmed,
    isActivated: u.isActivated,
    isBlocked: u.isBlocked,
    blockedUntil: u.blockedUntil,
    isDeleted: u.isDeleted,
    deletedAt: u.deletedAt,
    deletedByUserId: u.deletedByUserId,
    deletedByName: u.deletedByUserId ? 'Taboor Admin' : null,
    roles: u.roles,
    membershipsCount: u.memberships.length,
    lastLoginAt: u.lastLoginAt,
    createdAt: u.createdAt,
  }
}

function filterAndPage(url: URL, deletedOnly: boolean) {
  const search = (url.searchParams.get('search') ?? '').trim().toLowerCase()
  const status = url.searchParams.get('status')
  const emailConfirmed = url.searchParams.get('emailConfirmed')
  const pageNumber = Number(url.searchParams.get('pageNumber') ?? '1')
  const pageSize = Number(url.searchParams.get('pageSize') ?? '10')

  let filtered = mockUsersStore.filter((u) => u.isDeleted === deletedOnly)

  if (search) {
    filtered = filtered.filter(
      (u) =>
        u.fullName.toLowerCase().includes(search) ||
        u.email.toLowerCase().includes(search) ||
        (u.phoneNumber ?? '').toLowerCase().includes(search),
    )
  }

  if (status) {
    filtered = filtered.filter((u) => u.status === status)
  }

  if (emailConfirmed === 'true') {
    filtered = filtered.filter((u) => u.emailConfirmed)
  } else if (emailConfirmed === 'false') {
    filtered = filtered.filter((u) => !u.emailConfirmed)
  }

  const totalCount = filtered.length
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize))
  const paged = filtered
    .slice((pageNumber - 1) * pageSize, pageNumber * pageSize)
    .map(toListItem)

  return {
    success: true,
    data: paged,
    pagination: { pageNumber, pageSize, totalCount, totalPages },
  }
}

export const usersHandlers = [
  http.get(/\/platform\/users\/summary(\?|$)/, () => {
    const eligible = mockUsersStore.filter((u) => !u.isDeleted)
    return HttpResponse.json({
      success: true,
      data: {
        totalUsers: eligible.length,
        activeUsers: eligible.filter((u) => u.status === 'Active').length,
        pendingInvitations: eligible.filter((u) => u.status === 'Invited').length,
        blockedUsers: eligible.filter((u) => u.status === 'Blocked').length,
      },
    })
  }),

  http.get(/\/platform\/users\/deleted(\?|$)/, ({ request }) => {
    const url = new URL(request.url)
    return HttpResponse.json(filterAndPage(url, true))
  }),

  http.get(/\/platform\/users\/tenants-lookup(\?|$)/, () => {
    return HttpResponse.json({ success: true, data: MOCK_TENANTS })
  }),

  http.get(/\/platform\/users\/[^/]+\/sessions(\?|$)/, () => {
    return HttpResponse.json({ success: true, data: MOCK_SESSIONS })
  }),

  http.get(/\/platform\/users\/[^/]+\/activity(\?|$)/, () => {
    return HttpResponse.json({
      success: true,
      data: MOCK_ACTIVITY,
      pagination: { pageNumber: 1, pageSize: 20, totalCount: 1, totalPages: 1 },
    })
  }),

  http.get(/\/platform\/users\/([^/]+)\/permanent-delete-eligibility(\?|$)/, ({ params }) => {
    const id = String(params[0] ?? '')
    const found = mockUsersStore.find((u) => u.id === id)
    if (!found) {
      return HttpResponse.json({ success: false, message: 'Not found' }, { status: 404 })
    }
    return HttpResponse.json({
      success: true,
      data: {
        canPermanentlyDelete: true,
        blockingReasons: [],
        removableMemberships: found.memberships.map((m) => ({
          membershipId: m.membershipId,
          tenantId: m.tenantId,
          tenantName: m.tenantName,
          role: m.role,
          isActive: m.isActive,
        })),
        rolesCount: found.roles.length,
        sessionsCount: 0,
        invitationsCount: 0,
        pendingEmailChangesCount: 0,
      },
    })
  }),

  http.get(/\/platform\/users\/([^/?]+)(\?|$)/, ({ params }) => {
    const id = String(params[0] ?? '')
    const found = mockUsersStore.find((u) => u.id === id)
    if (!found) {
      return HttpResponse.json({ success: false, message: 'Not found' }, { status: 404 })
    }
    return HttpResponse.json({ success: true, data: found })
  }),

  http.get(/\/platform\/users(\?|$)/, ({ request }) => {
    const url = new URL(request.url)
    return HttpResponse.json(filterAndPage(url, false))
  }),

  http.post(/\/platform\/users(\?|$)/, async ({ request }) => {
    const body = (await request.json()) as {
      fullName: string
      email: string
      phoneNumber?: string | null
      preferredLanguage?: string | null
    }
    const created: UserDetail = {
      id: `user-${mockUsersStore.length + 1}`,
      fullName: body.fullName,
      email: body.email,
      pendingEmail: null,
      phoneNumber: body.phoneNumber ?? null,
      maskedNationalId: null,
      preferredLanguage: body.preferredLanguage ?? 'en',
      status: 'Invited',
      emailConfirmed: false,
      hasPassword: false,
      isActivated: false,
      isBlocked: false,
      blockedAt: null,
      blockedUntil: null,
      blockedByUserId: null,
      blockReason: null,
      isLockedOut: false,
      lockoutEnd: null,
      accessFailedCount: 0,
      isDeleted: false,
      deletedAt: null,
      deletedByUserId: null,
      lastLoginAt: null,
      createdAt: new Date().toISOString(),
      updatedAt: null,
      roles: [],
      effectivePermissions: [],
      memberships: [],
      latestInvitation: null,
    }
    mockUsersStore = [created, ...mockUsersStore]
    return HttpResponse.json(
      {
        success: true,
        data: { user: created, emailDelivered: true, deliveryError: null },
      },
      { status: 201 },
    )
  }),

  http.post(/\/platform\/users\/([^/]+)\/block(\?|$)/, async ({ params, request }) => {
    const id = String(params[0] ?? '')
    const body = (await request.json()) as { reason: string; blockedUntil: string | null }
    mockUsersStore = mockUsersStore.map((u) =>
      u.id === id
        ? {
            ...u,
            status: 'Blocked',
            isBlocked: true,
            blockReason: body.reason,
            blockedUntil: body.blockedUntil,
          }
        : u,
    )
    return HttpResponse.json({ success: true, data: null })
  }),

  http.post(/\/platform\/users\/([^/]+)\/unblock(\?|$)/, ({ params }) => {
    const id = String(params[0] ?? '')
    mockUsersStore = mockUsersStore.map((u) =>
      u.id === id
        ? { ...u, status: 'Active', isBlocked: false, blockReason: null, blockedUntil: null }
        : u,
    )
    return HttpResponse.json({ success: true, data: null })
  }),

  http.post(/\/platform\/users\/([^/]+)\/restore(\?|$)/, ({ params }) => {
    const id = String(params[0] ?? '')
    mockUsersStore = mockUsersStore.map((u) =>
      u.id === id ? { ...u, isDeleted: false, deletedAt: null, status: 'Active' } : u,
    )
    return HttpResponse.json({ success: true, data: null })
  }),

  http.put(/\/platform\/users\/([^/]+)\/roles(\?|$)/, () => {
    return HttpResponse.json({ success: true, data: [] })
  }),

  http.post(/\/platform\/users\/([^/]+)\/email-change(\?|$)/, () => {
    return HttpResponse.json({ success: true, data: null })
  }),

  http.delete(/\/platform\/users\/([^/]+)\/memberships\/[^/]+(\?|$)/, () => {
    return HttpResponse.json({ success: true, data: null })
  }),

  http.delete(/\/platform\/users\/([^/]+)(\?|$)/, ({ params }) => {
    const id = String(params[0] ?? '')
    mockUsersStore = mockUsersStore.map((u) =>
      u.id === id
        ? { ...u, isDeleted: true, deletedAt: new Date().toISOString(), status: 'Deleted' }
        : u,
    )
    return HttpResponse.json({ success: true, data: null })
  }),

  http.get(/\/invitations\/validate(\?|$)/, ({ request }) => {
    const token = new URL(request.url).searchParams.get('token')
    if (token === 'valid-token') {
      return HttpResponse.json({
        success: true,
        data: {
          isValid: true,
          reason: null,
          email: 'karim@taboor.com',
          fullName: 'Karim Adel',
          expiresAt: '2026-12-09T10:00:00Z',
        },
      })
    }
    return HttpResponse.json({
      success: true,
      data: {
        isValid: false,
        reason: 'Invitation token is invalid or expired.',
        email: null,
        fullName: null,
        expiresAt: null,
      },
    })
  }),

  http.post(/\/invitations\/accept(\?|$)/, () => {
    return HttpResponse.json({ success: true, data: null })
  }),
]
