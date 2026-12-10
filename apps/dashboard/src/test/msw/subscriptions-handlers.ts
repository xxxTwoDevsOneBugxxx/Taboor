import { HttpResponse, http } from 'msw'
import type {
  PlanChangeEligibility,
  PlatformSubscriptionDetail,
  PlatformSubscriptionListItem,
  PlatformSubscriptionsSummary,
  SubscriptionActivityItem,
  SubscriptionFilterMetadata,
} from '#/feature/subscriptions/types/subscription-types'

export const sampleSubscriptions: PlatformSubscriptionListItem[] = [
  {
    id: '11111111-1111-1111-1111-111111111111',
    tenantId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantName: 'Cairo Care Clinic',
    tenantSlug: 'cairo-care-clinic',
    tenantLogoUrl: null,
    tenantStatus: 'Active',
    tenantIsDeleted: false,
    planId: 2,
    planName: 'Growth Plan',
    planIsActive: true,
    planPriceId: 'p-2-m',
    agreedPrice: 750,
    currency: 'EGP',
    billingCycle: 'Monthly',
    status: 'Active',
    startDate: '2026-12-01T00:00:00Z',
    endDate: '2027-01-01T00:00:00Z',
    trialEndsAt: null,
    wasTrial: true,
    autoRenew: true,
    cancelAtPeriodEnd: true,
    scheduledCancellationEffectiveAt: '2027-01-01T00:00:00Z',
    canceledAt: null,
    cancellationReason: null,
    isEffectivelyExpired: false,
    effectiveAccessMode: 'Normal',
    concurrencyStamp: 'stamp-1',
    createdAt: '2026-12-01T00:00:00Z',
    updatedAt: '2026-12-05T10:00:00Z',
  },
  {
    id: '22222222-2222-2222-2222-222222222222',
    tenantId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    tenantName: 'Nile Salon',
    tenantSlug: 'nile-salon',
    tenantLogoUrl: null,
    tenantStatus: 'Active',
    tenantIsDeleted: false,
    planId: 1,
    planName: 'Starter Plan',
    planIsActive: true,
    planPriceId: 'p-1-m',
    agreedPrice: 300,
    currency: 'EGP',
    billingCycle: 'Monthly',
    status: 'Trialing',
    startDate: '2026-12-05T00:00:00Z',
    endDate: '2026-12-19T00:00:00Z',
    trialEndsAt: '2026-12-19T00:00:00Z',
    wasTrial: true,
    autoRenew: false,
    cancelAtPeriodEnd: false,
    scheduledCancellationEffectiveAt: null,
    canceledAt: null,
    cancellationReason: null,
    isEffectivelyExpired: false,
    effectiveAccessMode: 'Normal',
    concurrencyStamp: 'stamp-2',
    createdAt: '2026-12-05T00:00:00Z',
    updatedAt: null,
  },
]

export const sampleSubscriptionSummary: PlatformSubscriptionsSummary = {
  totalSubscriptions: 2,
  activeCount: 1,
  trialingCount: 1,
  expiringSoonCount: 1,
  expiredCount: 0,
  canceledCount: 0,
  pastDueCount: 0,
}

export const sampleSubscriptionDetail: PlatformSubscriptionDetail = {
  ...sampleSubscriptions[0],
  scheduledCancellationRequestedAt: '2026-12-05T10:00:00Z',
  scheduledCancellationRequestedByUserId: 'admin-1',
  scheduledCancellationReason: 'Budget review',
  externalSubscriptionId: null,
  termsCapturedAt: '2026-12-01T00:00:00Z',
  nextRenewalEligibleAt: '2027-01-01T00:00:00Z',
  concurrencyStamp: 'stamp-1',
  limits: {
    maxBranches: 5,
    maxStaff: 20,
    maxStaffPerBranch: 10,
    maxServices: 30,
    maxServicesPerBranch: 15,
    maxCounters: 5,
    maxCountersPerBranch: 3,
    maxMonthlyTickets: 1000,
    maxMonthlyAppointments: 500,
  },
  usage: {
    metrics: [
      { key: 'MaxBranches', used: 2, limit: 5, remaining: 3, isUnlimited: false, isSupported: true, status: 'Normal' },
      { key: 'MaxStaff', used: 6, limit: 20, remaining: 14, isUnlimited: false, isSupported: true, status: 'Normal' },
      { key: 'MaxStaffPerBranch', used: null, limit: 10, remaining: null, isUnlimited: false, isSupported: false, status: 'Unavailable' },
      { key: 'MaxServices', used: 4, limit: 30, remaining: 26, isUnlimited: false, isSupported: true, status: 'Normal' },
      { key: 'MaxServicesPerBranch', used: 2, limit: 15, remaining: 13, isUnlimited: false, isSupported: true, status: 'Normal' },
      { key: 'MaxCounters', used: null, limit: 5, remaining: null, isUnlimited: false, isSupported: false, status: 'Unavailable' },
      { key: 'MaxCountersPerBranch', used: null, limit: 3, remaining: null, isUnlimited: false, isSupported: false, status: 'Unavailable' },
      { key: 'MaxMonthlyTickets', used: null, limit: 1000, remaining: null, isUnlimited: false, isSupported: false, status: 'Unavailable' },
      { key: 'MaxMonthlyAppointments', used: null, limit: 500, remaining: null, isUnlimited: false, isSupported: false, status: 'Unavailable' },
    ],
  },
  termHistory: [
    {
      id: 'h-1',
      tenantSubscriptionId: sampleSubscriptions[0].id,
      planId: 2,
      planName: 'Growth Plan',
      planPriceId: 'p-2-m',
      agreedPrice: 750,
      currency: 'EGP',
      billingCycle: 'Monthly',
      maxBranches: 5,
      maxStaff: 20,
      maxStaffPerBranch: 10,
      maxServices: 30,
      maxServicesPerBranch: 15,
      maxCounters: 5,
      maxCountersPerBranch: 3,
      maxMonthlyTickets: 1000,
      maxMonthlyAppointments: 500,
      periodStartDate: '2026-12-01T00:00:00Z',
      periodEndDate: '2027-01-01T00:00:00Z',
      termsCapturedAt: '2026-12-01T00:00:00Z',
      supersededAt: '2026-12-05T10:00:00Z',
      changeType: 'CancellationScheduled',
      actorUserId: 'admin-1',
      reason: 'Budget review',
    },
  ],
  canRenew: true,
  canChangePlan: true,
  canExtendTrial: false,
  canConvertTrial: false,
  canScheduleCancellation: false,
  canUndoCancellation: true,
}

export const sampleFilterMetadata: SubscriptionFilterMetadata = {
  plans: [
    { id: 1, name: 'Starter Plan', isActive: true },
    { id: 2, name: 'Growth Plan', isActive: true },
  ],
}

export const sampleBlockedEligibility: PlanChangeEligibility = {
  isEligible: false,
  direction: 'Downgrade',
  currentPlanId: 2,
  currentPlanName: 'Growth Plan',
  targetPlanId: 1,
  targetPlanName: 'Starter Plan',
  targetPlanPriceId: 'p-1-m',
  targetPrice: 300,
  targetCurrency: 'EGP',
  targetBillingCycle: 'Monthly',
  effectiveAt: '2026-12-10T00:00:00Z',
  currentEndDate: '2027-01-01T00:00:00Z',
  violations: [
    {
      resourceKey: 'MaxBranches',
      branchId: null,
      branchName: null,
      currentUsage: 2,
      targetLimit: 1,
      excessUsage: 1,
    },
  ],
  unavailableResources: ['MaxStaffPerBranch', 'MaxCounters'],
}

export const sampleEligibleUpgrade: PlanChangeEligibility = {
  ...sampleBlockedEligibility,
  isEligible: true,
  direction: 'Upgrade',
  violations: [],
}

export const subscriptionsHandlers = [
  http.get('/api/platform/subscriptions/summary', () =>
    HttpResponse.json({
      success: true,
      data: sampleSubscriptionSummary,
    }),
  ),
  http.get('/api/platform/subscriptions/filter-metadata', () =>
    HttpResponse.json({
      success: true,
      data: sampleFilterMetadata,
    }),
  ),
  http.get('/api/platform/subscriptions', ({ request }) => {
    const url = new URL(request.url)
    const search = url.searchParams.get('search')?.toLowerCase() ?? ''
    const status = url.searchParams.get('status')
    const filtered = sampleSubscriptions.filter((s) => {
      if (search && !s.tenantName.toLowerCase().includes(search) && !s.id.includes(search)) {
        return false
      }
      if (status && s.status !== status) return false
      return true
    })
    return HttpResponse.json({
      success: true,
      data: {
        items: filtered,
        pageNumber: 1,
        pageSize: 20,
        totalCount: filtered.length,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    })
  }),
  http.get('/api/platform/subscriptions/:id/plan-change-eligibility', ({ request }) => {
    const url = new URL(request.url)
    const targetPlanId = Number(url.searchParams.get('targetPlanId') ?? 1)
    return HttpResponse.json({
      success: true,
      data: targetPlanId === 1 ? sampleBlockedEligibility : sampleEligibleUpgrade,
    })
  }),
  http.get('/api/platform/subscriptions/:id/activity', () => {
    const items: SubscriptionActivityItem[] = [
      {
        id: 'act-1',
        action: 'Subscription.CancellationScheduled',
        actorUserId: 'admin-1',
        actorName: 'Platform Admin',
        actorEmail: 'admin@taboor.com',
        isSystemActor: false,
        createdAt: '2026-12-05T10:00:00Z',
        eventKey: 'subscriptions.cancellation_scheduled',
        actionKey: 'cancel',
        eventTitle: 'Scheduled subscription cancellation',
        actionLabel: 'Cancel',
        reason: 'Budget review',
        changes: [],
      },
    ]
    return HttpResponse.json({
      success: true,
      data: {
        items,
        pageNumber: 1,
        pageSize: 15,
        totalCount: 1,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    })
  }),
  http.get('/api/platform/subscriptions/:id', () =>
    HttpResponse.json({
      success: true,
      data: sampleSubscriptionDetail,
    }),
  ),
  http.post('/api/platform/subscriptions', () =>
    HttpResponse.json(
      { success: true, data: { id: '33333333-3333-3333-3333-333333333333' } },
      { status: 201 },
    ),
  ),
  http.post('/api/platform/subscriptions/:id/renew', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
  http.put('/api/platform/subscriptions/:id/plan', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
  http.post('/api/platform/subscriptions/:id/extend-trial', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
  http.post('/api/platform/subscriptions/:id/convert-trial', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
  http.post('/api/platform/subscriptions/:id/cancel', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
  http.post('/api/platform/subscriptions/:id/undo-cancellation', () =>
    HttpResponse.json({ success: true, data: null }),
  ),
]
