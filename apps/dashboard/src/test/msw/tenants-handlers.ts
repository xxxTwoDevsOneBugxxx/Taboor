import { http, HttpResponse } from 'msw'
import type {
  TenantDetail,
  TenantListItem,
  TenantMember,
  TenantPermanentDeleteEligibility,
  TenantSummary,
} from '#/feature/tenants/types/tenant-types'

interface MockTenantRecord {
  detail: TenantDetail
  branchesCount: number
}

const initialTenants: MockTenantRecord[] = [
  {
    branchesCount: 2,
    detail: {
      id: 't-1',
      name: 'Al-Amal Medical Center',
      slug: 'al-amal-medical',
      logoUrl: null,
      category: 'Healthcare',
      description: 'Multi-specialty medical center in Cairo.',
      headquartersAddress: '12 Tahrir Sq, Cairo',
      websiteUrl: 'https://alamal.eg',
      countryCode: 'EG',
      defaultLanguage: 'ar',
      timeZone: 'Africa/Cairo',
      currency: 'EGP',
      creationSource: 'PlatformAdmin',
      contactEmail: 'info@alamal.eg',
      contactPhone: '+201001112233',
      status: 'Active',
      createdAt: '2026-11-01T10:00:00Z',
      updatedAt: null,
      suspendedAt: null,
      suspensionReason: null,
      isDeleted: false,
      deletedAt: null,
      deletionReason: null,
      concurrencyStamp: 'stamp-1',
      currentSubscription: {
        id: 'sub-1',
        planId: 2,
        planName: 'Pro',
        price: 499,
        billingCycle: 'Monthly',
        status: 'Active',
        startDate: '2026-11-01T00:00:00Z',
        endDate: '2026-12-31T00:00:00Z',
        trialEndsAt: null,
        autoRenew: true,
        externalSubscriptionId: null,
        canceledAt: null,
        cancellationReason: null,
        maxBranches: 5,
        maxServices: 20,
        maxServicesPerBranch: 10,
        currency: 'EGP',
        planPriceId: 'pp-2',
        maxStaff: 10,
        maxStaffPerBranch: 5,
        maxCounters: null,
        maxCountersPerBranch: null,
        maxMonthlyTickets: 5000,
        maxMonthlyAppointments: 1000,
      },
      subscriptions: [],
      members: [
        {
          id: 'm-1',
          userId: 'u-owner-1',
          fullName: 'Dr. Ahmed Hassan',
          email: 'ahmed@alamal.eg',
          phoneNumber: '+201001112233',
          role: 'Owner',
          jobTitle: 'Founder',
          isActive: true,
          hasPendingInvitation: false,
          joinedAt: '2026-11-01T10:00:00Z',
        },
        {
          id: 'm-2',
          userId: 'u-owner-2',
          fullName: 'Dr. Sara Ali',
          email: 'sara@alamal.eg',
          phoneNumber: '+201004445566',
          role: 'Owner',
          jobTitle: 'Co-Founder',
          isActive: true,
          hasPendingInvitation: false,
          joinedAt: '2026-11-05T10:00:00Z',
        },
      ],
      usage: {
        metrics: [
          {
            key: 'MaxBranches',
            used: 2,
            limit: 5,
            remaining: 3,
            isUnlimited: false,
            isSupported: true,
            status: 'Normal',
          },
          {
            key: 'MaxStaff',
            used: 2,
            limit: 10,
            remaining: 8,
            isUnlimited: false,
            isSupported: true,
            status: 'Normal',
          },
          {
            key: 'MaxCounters',
            used: null,
            limit: null,
            remaining: null,
            isUnlimited: true,
            isSupported: false,
            status: 'Unavailable',
          },
        ],
      },
    },
  },
  {
    branchesCount: 0,
    detail: {
      id: 't-2',
      name: 'Nile Retail Co',
      slug: 'nile-retail',
      logoUrl: null,
      category: 'Retail',
      description: null,
      headquartersAddress: null,
      websiteUrl: null,
      countryCode: 'EG',
      defaultLanguage: 'ar',
      timeZone: 'Africa/Cairo',
      currency: 'EGP',
      creationSource: 'PlatformAdmin',
      contactEmail: 'hello@nileretail.eg',
      contactPhone: '+201007778899',
      status: 'Pending',
      createdAt: '2026-12-01T10:00:00Z',
      updatedAt: null,
      suspendedAt: null,
      suspensionReason: null,
      isDeleted: false,
      deletedAt: null,
      deletionReason: null,
      concurrencyStamp: 'stamp-2',
      currentSubscription: null,
      subscriptions: [],
      members: [
        {
          id: 'm-3',
          userId: 'u-owner-3',
          fullName: 'Khaled Omar',
          email: 'khaled@nileretail.eg',
          phoneNumber: '+201007778899',
          role: 'Owner',
          jobTitle: 'Owner',
          isActive: false,
          hasPendingInvitation: true,
          joinedAt: '2026-12-01T10:00:00Z',
        },
      ],
      usage: {
        metrics: [],
      },
    },
  },
  {
    branchesCount: 1,
    detail: {
      id: 't-3',
      name: 'Cairo Bistro',
      slug: 'cairo-bistro',
      logoUrl: null,
      category: 'Restaurants',
      description: null,
      headquartersAddress: null,
      websiteUrl: null,
      countryCode: 'EG',
      defaultLanguage: 'ar',
      timeZone: 'Africa/Cairo',
      currency: 'EGP',
      creationSource: 'SelfService',
      contactEmail: 'ops@cairobistro.eg',
      contactPhone: '+201009990000',
      status: 'Suspended',
      createdAt: '2026-11-15T10:00:00Z',
      updatedAt: null,
      suspendedAt: '2026-12-02T10:00:00Z',
      suspensionReason: 'Billing hold',
      isDeleted: false,
      deletedAt: null,
      deletionReason: null,
      concurrencyStamp: 'stamp-3',
      currentSubscription: {
        id: 'sub-3',
        planId: 1,
        planName: 'Starter',
        price: 199,
        billingCycle: 'Monthly',
        status: 'PastDue',
        startDate: '2026-11-15T00:00:00Z',
        endDate: '2026-12-15T00:00:00Z',
        trialEndsAt: null,
        autoRenew: true,
        externalSubscriptionId: null,
        canceledAt: null,
        cancellationReason: null,
        maxBranches: 1,
        maxServices: 5,
        maxServicesPerBranch: 5,
        currency: 'EGP',
        planPriceId: 'pp-1',
        maxStaff: 3,
      },
      subscriptions: [],
      members: [
        {
          id: 'm-4',
          userId: 'u-owner-4',
          fullName: 'Mona Adel',
          email: 'mona@cairobistro.eg',
          phoneNumber: '+201009990000',
          role: 'Owner',
          jobTitle: 'Owner',
          isActive: true,
          hasPendingInvitation: false,
          joinedAt: '2026-11-15T10:00:00Z',
        },
      ],
      usage: { metrics: [] },
    },
  },
]

let mockTenants: MockTenantRecord[] = structuredClone(initialTenants)

export function resetMockTenantsStore() {
  mockTenants = structuredClone(initialTenants)
}

function toListItem(rec: MockTenantRecord): TenantListItem {
  const d = rec.detail
  const owners = d.members.filter((m) => m.role === 'Owner')
  const primaryOwner = owners.at(0)
  return {
    id: d.id,
    name: d.name,
    slug: d.slug,
    logoUrl: d.logoUrl,
    category: d.category,
    creationSource: d.creationSource,
    contactEmail: d.contactEmail,
    contactPhone: d.contactPhone,
    status: d.status,
    isDeleted: d.isDeleted,
    deletedAt: d.deletedAt,
    createdAt: d.createdAt,
    ownerName: primaryOwner?.fullName ?? null,
    additionalOwnersCount: owners.length > 1 ? owners.length - 1 : 0,
    ownerEmail: primaryOwner?.email ?? null,
    ownerPhone: primaryOwner?.phoneNumber ?? null,
    branchesCount: rec.branchesCount,
    membersCount: d.members.filter((m) => m.isActive).length,
    planId: d.currentSubscription?.planId ?? null,
    planName: d.currentSubscription?.planName ?? null,
    planPrice: d.currentSubscription?.price ?? null,
    currency: d.currentSubscription?.currency ?? null,
    billingCycle: d.currentSubscription?.billingCycle ?? null,
    subscriptionStatus: d.currentSubscription?.status ?? null,
    subscriptionStartDate: d.currentSubscription?.startDate ?? null,
    subscriptionEndDate: d.currentSubscription?.endDate ?? null,
    autoRenew: d.currentSubscription?.autoRenew ?? false,
    concurrencyStamp: d.concurrencyStamp,
  }
}

export const tenantsHandlers = [
  http.get('*/api/Tenants/summary', () => {
    const active = mockTenants.filter(
      (x) => !x.detail.isDeleted && x.detail.status === 'Active',
    ).length
    const pending = mockTenants.filter(
      (x) => !x.detail.isDeleted && x.detail.status === 'Pending',
    ).length
    const suspended = mockTenants.filter(
      (x) => !x.detail.isDeleted && x.detail.status === 'Suspended',
    ).length
    const deleted = mockTenants.filter((x) => x.detail.isDeleted).length
    const summary: TenantSummary = {
      totalCompanies: active + pending + suspended,
      activeCompanies: active,
      pendingCompanies: pending,
      suspendedCompanies: suspended,
      deletedCompanies: deleted,
    }
    return HttpResponse.json({ success: true, data: summary })
  }),

  http.get('*/api/Tenants', ({ request }) => {
    const url = new URL(request.url)
    const deletedOnly = url.searchParams.get('deletedOnly') === 'true'
    const hasBranchesOnly = url.searchParams.get('hasBranchesOnly') === 'true'
    const search = (url.searchParams.get('search') ?? '').trim().toLowerCase()
    const status = url.searchParams.get('status')
    const subStatus = url.searchParams.get('subStatus')
    const noSubscription = url.searchParams.get('noSubscription') === 'true'
    const category = url.searchParams.get('category')

    let rows = mockTenants
      .filter((x) => x.detail.isDeleted === deletedOnly && (!hasBranchesOnly || (!x.detail.isDeleted && x.branchesCount > 0)))
      .map(toListItem)

    if (search) {
      rows = rows.filter(
        (r) =>
          r.name.toLowerCase().includes(search) ||
          (r.ownerName ?? '').toLowerCase().includes(search) ||
          (r.contactEmail ?? '').toLowerCase().includes(search),
      )
    }
    if (status) rows = rows.filter((r) => r.status === status)
    if (noSubscription) rows = rows.filter((r) => !r.subscriptionStatus)
    else if (subStatus) rows = rows.filter((r) => r.subscriptionStatus === subStatus)
    if (category) rows = rows.filter((r) => r.category === category)

    return HttpResponse.json({
      success: true,
      data: rows,
      pagination: {
        pageNumber: 1,
        pageSize: 10,
        totalCount: rows.length,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    })
  }),

  http.get('*/api/Tenants/:id', ({ params }) => {
    const found = mockTenants.find((x) => x.detail.id === params.id)
    if (!found) {
      return HttpResponse.json({ success: false, message: 'Not found' }, { status: 404 })
    }
    return HttpResponse.json({ success: true, data: found.detail })
  }),

  http.get('*/api/Tenants/:id/members', ({ params }) => {
    const found = mockTenants.find((x) => x.detail.id === params.id)
    return HttpResponse.json({ success: true, data: found?.detail.members ?? [] })
  }),

  http.get('*/api/Tenants/:id/activity', () => {
    return HttpResponse.json({
      success: true,
      data: [
        {
          id: 'act-1',
          action: 'Tenant.Created',
          actorUserId: 'u-1',
          actorName: 'Taboor Admin',
          actorEmail: 'admin@taboor.com',
          createdAt: '2026-11-01T10:00:00Z',
          eventKey: 'tenants.created',
          actionKey: 'create',
          moduleKey: 'tenants',
          eventTitle: 'Created tenant',
          actionLabel: 'Create',
          moduleLabel: 'Tenants',
          reason: null,
          changes: [],
        },
      ],
      pagination: {
        pageNumber: 1,
        pageSize: 15,
        totalCount: 1,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    })
  }),

  http.get('*/api/Tenants/:id/permanent-delete-eligibility', ({ params }) => {
    const found = mockTenants.find((x) => x.detail.id === params.id)
    const hasSub = Boolean(found?.detail.currentSubscription)
    const eligibility: TenantPermanentDeleteEligibility = {
      tenantId: String(params.id),
      name: found?.detail.name ?? '',
      slug: found?.detail.slug ?? '',
      isDeleted: Boolean(found?.detail.isDeleted),
      canPermanentlyDelete: Boolean(found?.detail.isDeleted) && !hasSub,
      blockingReasons: hasSub ? ['Company has subscription records.'] : [],
      protectedRecords: hasSub ? ['Subscriptions (1)'] : [],
      disposableRecords: ['Tenant Memberships (1)'],
      subscriptionsCount: hasSub ? 1 : 0,
      termHistoryCount: 0,
      branchesCount: found?.branchesCount ?? 0,
      servicesCount: 0,
      membersCount: found?.detail.members.length ?? 0,
      invitationsCount: 0,
    }
    return HttpResponse.json({ success: true, data: eligibility })
  }),

  http.post('*/api/Tenants', async ({ request }) => {
    const body = (await request.json()) as Record<string, unknown>
    const id = `t-${mockTenants.length + 1}`
    mockTenants.unshift({
      branchesCount: 0,
      detail: {
        id,
        name: String(body.name ?? 'New Company'),
        slug: 'new-company',
        logoUrl: (body.logoUrl as string | null) ?? null,
        category: (body.category as TenantDetail['category'] | undefined) ?? 'Healthcare',
        description: (body.description as string | null) ?? null,
        headquartersAddress: (body.headquartersAddress as string | null) ?? null,
        websiteUrl: (body.websiteUrl as string | null) ?? null,
        countryCode: 'EG',
        defaultLanguage: 'ar',
        timeZone: 'Africa/Cairo',
        currency: 'EGP',
        creationSource: 'PlatformAdmin',
        contactEmail: String(body.contactEmail ?? ''),
        contactPhone: String(body.contactPhone ?? ''),
        status: body.assignSubscription ? 'Active' : 'Pending',
        createdAt: new Date().toISOString(),
        updatedAt: null,
        suspendedAt: null,
        suspensionReason: null,
        isDeleted: false,
        deletedAt: null,
        deletionReason: null,
        concurrencyStamp: `stamp-${id}`,
        currentSubscription: null,
        subscriptions: [],
        members: [],
        usage: { metrics: [] },
      },
    })
    return HttpResponse.json({ success: true, data: { id } }, { status: 201 })
  }),

  http.put('*/api/Tenants/:id', async ({ params, request }) => {
    const body = (await request.json()) as Record<string, unknown>
    const found = mockTenants.find((x) => x.detail.id === params.id)
    if (found) {
      found.detail.name = String(body.name ?? found.detail.name)
    }
    return HttpResponse.json({ success: true, data: null })
  }),

  http.patch('*/api/Tenants/:id/activate', ({ params }) => {
    const found = mockTenants.find((x) => x.detail.id === params.id)
    if (found) found.detail.status = 'Active'
    return HttpResponse.json({ success: true, data: null })
  }),

  http.patch('*/api/Tenants/:id/suspend', async ({ params, request }) => {
    const body = (await request.json()) as { reason?: string }
    const found = mockTenants.find((x) => x.detail.id === params.id)
    if (found) {
      found.detail.status = 'Suspended'
      found.detail.suspensionReason = body.reason ?? null
    }
    return HttpResponse.json({ success: true, data: null })
  }),

  http.delete('*/api/Tenants/:id/permanent', ({ params }) => {
    mockTenants = mockTenants.filter((x) => x.detail.id !== params.id)
    return HttpResponse.json({ success: true, data: null })
  }),

  http.delete('*/api/Tenants/:id', ({ params }) => {
    const found = mockTenants.find((x) => x.detail.id === params.id)
    if (found) found.detail.isDeleted = true
    return HttpResponse.json({ success: true, data: null })
  }),

  http.post('*/api/Tenants/:id/restore', ({ params }) => {
    const found = mockTenants.find((x) => x.detail.id === params.id)
    if (found) found.detail.isDeleted = false
    return HttpResponse.json({ success: true, data: null })
  }),

  http.post('*/api/Tenants/:id/members', async ({ params, request }) => {
    const body = (await request.json()) as {
      role: TenantMember['role']
      fullName?: string
      email?: string
    }
    const found = mockTenants.find((x) => x.detail.id === params.id)
    const member: TenantMember = {
      id: `m-${Date.now()}`,
      userId: 'u-new',
      fullName: body.fullName ?? 'Existing User',
      email: body.email ?? 'existing@taboor.com',
      phoneNumber: '+20100000000',
      role: body.role,
      jobTitle: null,
      isActive: true,
      hasPendingInvitation: false,
      joinedAt: new Date().toISOString(),
    }
    found?.detail.members.push(member)
    return HttpResponse.json({ success: true, data: member })
  }),

  http.patch('*/api/Tenants/:id/members/:userId/activate', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.patch('*/api/Tenants/:id/members/:userId/deactivate', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.patch('*/api/Tenants/:id/members/:userId', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.delete('*/api/Tenants/:id/members/:userId', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.post('*/api/Tenants/:id/ownership/transfer', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.post('*/api/Tenants/:id/subscription', () =>
    HttpResponse.json({ success: true, data: { id: 'sub-new' } }),
  ),

  http.put('*/api/Tenants/:id/subscription/plan', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.post('*/api/Tenants/:id/subscription/renew', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.post('*/api/Tenants/:id/subscription/cancel', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
]
