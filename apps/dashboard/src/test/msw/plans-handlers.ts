import { http, HttpResponse } from 'msw'
import {
  BillingCycle
  
  
  
  
  
  
  
} from '#/feature/plans/plans-types'
import type {CreatePlanInput, Plan, PlanActivity, PlanDeletionEligibility, PlansSummary, PlanSubscriber, UpdatePlanInput} from '#/feature/plans/plans-types';

const INITIAL_PLANS: Plan[] = [
  {
    id: 1,
    name: 'Starter',
    description: 'Essential queue tools for single-branch teams.',
    isActive: true,
    createdAt: '2026-01-10T10:00:00Z',
    updatedAt: null,
    concurrencyStamp: 'stamp-1',
    limits: {
      maxBranches: 1,
      maxStaff: 3,
      maxStaffPerBranch: 3,
      maxServices: 5,
      maxServicesPerBranch: 5,
      maxCounters: 2,
      maxCountersPerBranch: 2,
      maxMonthlyTickets: 500,
      maxMonthlyAppointments: 100,
    },
    prices: [
      {
        id: 'price-1-m',
        billingCycle: BillingCycle.Monthly,
        amount: 0,
        currency: 'EGP',
        isActive: true,
        createdAt: '2026-01-10T10:00:00Z',
        updatedAt: null,
        concurrencyStamp: 'pstamp-1-m',
      },
      {
        id: 'price-1-y',
        billingCycle: BillingCycle.Yearly,
        amount: 0,
        currency: 'EGP',
        isActive: true,
        createdAt: '2026-01-10T10:00:00Z',
        updatedAt: null,
        concurrencyStamp: 'pstamp-1-y',
      },
    ],
    monthlyPrice: 0,
    yearlyPrice: 0,
    yearlyMonthlyEquivalent: 0,
    annualSavingsPercent: null,
    currency: 'EGP',
    activeSubscribersCount: 2,
    trialingSubscribersCount: 1,
    totalSubscriptionsCount: 3,
  },
  {
    id: 2,
    name: 'Pro',
    description: 'Multi-branch growth tier with annual savings.',
    isActive: true,
    createdAt: '2026-02-10T10:00:00Z',
    updatedAt: '2026-03-01T12:00:00Z',
    concurrencyStamp: 'stamp-2',
    limits: {
      maxBranches: 5,
      maxStaff: 25,
      maxStaffPerBranch: 10,
      maxServices: 30,
      maxServicesPerBranch: 15,
      maxCounters: 15,
      maxCountersPerBranch: 5,
      maxMonthlyTickets: 5000,
      maxMonthlyAppointments: 1000,
    },
    prices: [
      {
        id: 'price-2-m',
        billingCycle: BillingCycle.Monthly,
        amount: 500,
        currency: 'EGP',
        isActive: true,
        createdAt: '2026-02-10T10:00:00Z',
        updatedAt: null,
        concurrencyStamp: 'pstamp-2-m',
      },
      {
        id: 'price-2-y',
        billingCycle: BillingCycle.Yearly,
        amount: 4800,
        currency: 'EGP',
        isActive: true,
        createdAt: '2026-02-10T10:00:00Z',
        updatedAt: null,
        concurrencyStamp: 'pstamp-2-y',
      },
    ],
    monthlyPrice: 500,
    yearlyPrice: 4800,
    yearlyMonthlyEquivalent: 400,
    annualSavingsPercent: 20,
    currency: 'EGP',
    activeSubscribersCount: 4,
    trialingSubscribersCount: 0,
    totalSubscriptionsCount: 5,
  },
  {
    id: 3,
    name: 'Enterprise',
    description: 'Unlimited scale with dedicated onboarding.',
    isActive: false,
    createdAt: '2026-03-01T10:00:00Z',
    updatedAt: null,
    concurrencyStamp: 'stamp-3',
    limits: {
      maxBranches: null,
      maxStaff: null,
      maxStaffPerBranch: null,
      maxServices: null,
      maxServicesPerBranch: null,
      maxCounters: null,
      maxCountersPerBranch: null,
      maxMonthlyTickets: null,
      maxMonthlyAppointments: null,
    },
    prices: [
      {
        id: 'price-3-y',
        billingCycle: BillingCycle.Yearly,
        amount: 24000,
        currency: 'EGP',
        isActive: true,
        createdAt: '2026-03-01T10:00:00Z',
        updatedAt: null,
        concurrencyStamp: 'pstamp-3-y',
      },
    ],
    monthlyPrice: null,
    yearlyPrice: 24000,
    yearlyMonthlyEquivalent: 2000,
    annualSavingsPercent: null,
    currency: 'EGP',
    activeSubscribersCount: 0,
    trialingSubscribersCount: 0,
    totalSubscriptionsCount: 0,
  },
]

const INITIAL_SUBSCRIBERS: Record<number, PlanSubscriber[]> = {
  1: [
    {
      subscriptionId: 'sub-1',
      tenantId: 't-1',
      tenantName: 'Cairo Clinic',
      tenantSlug: 'cairo-clinic',
      tenantStatus: 'Active',
      status: 'Active',
      billingCycle: 'Monthly',
      agreedPrice: 0,
      currency: 'EGP',
      startDate: '2026-01-15T00:00:00Z',
      endDate: '2026-02-15T00:00:00Z',
      trialEndsAt: null,
      termsCapturedAt: '2026-01-15T00:00:00Z',
    },
  ],
  2: [
    {
      subscriptionId: 'sub-2',
      tenantId: 't-2',
      tenantName: 'Alexandria Dental',
      tenantSlug: 'alex-dental',
      tenantStatus: 'Active',
      status: 'Active',
      billingCycle: 'Yearly',
      agreedPrice: 4800,
      currency: 'EGP',
      startDate: '2026-02-15T00:00:00Z',
      endDate: '2027-02-15T00:00:00Z',
      trialEndsAt: null,
      termsCapturedAt: '2026-02-15T00:00:00Z',
    },
  ],
  3: [],
}

const INITIAL_ACTIVITY: Record<number, PlanActivity[]> = {
  2: [
    {
      id: 'act-1',
      action: 'Updated',
      actorUserId: 'u-1',
      actorName: 'Taboor Admin',
      actorEmail: 'admin@taboor.com',
      previousValuesJson: '{"monthlyPrice":450}',
      newValuesJson: '{"monthlyPrice":500}',
      createdAt: '2026-03-01T12:00:00Z',
    },
  ],
}

let mockPlans: Plan[] = structuredClone(INITIAL_PLANS)
let mockSubscribers: Record<number, PlanSubscriber[]> = structuredClone(
  INITIAL_SUBSCRIBERS,
)
let mockActivity: Record<number, PlanActivity[]> = structuredClone(
  INITIAL_ACTIVITY,
)
let nextPlanId = 4
export let mockPlansConcurrencyConflict = false

export function setMockPlansConcurrencyConflict(enabled: boolean) {
  mockPlansConcurrencyConflict = enabled
}

export function resetMockPlansStore() {
  mockPlans = structuredClone(INITIAL_PLANS)
  mockSubscribers = structuredClone(INITIAL_SUBSCRIBERS)
  mockActivity = structuredClone(INITIAL_ACTIVITY)
  nextPlanId = 4
  mockPlansConcurrencyConflict = false
}

export function getMockPlans(): Plan[] {
  return mockPlans
}

export function setMockPlans(next: Plan[]) {
  mockPlans = structuredClone(next)
}

function wrapApiResponse<T>(data: T, message = 'Success', statusCode = 200) {
  return HttpResponse.json(
    {
      success: true,
      message,
      statusCode,
      data,
    },
    { status: statusCode },
  )
}

function computePricingFields(prices: Plan['prices']) {
  const m = prices.find(
    (p) =>
      p.isActive &&
      (p.billingCycle === BillingCycle.Monthly || p.billingCycle === 'Monthly'),
  )
  const y = prices.find(
    (p) =>
      p.isActive &&
      (p.billingCycle === BillingCycle.Yearly || p.billingCycle === 'Yearly'),
  )
  const monthlyPrice = m ? m.amount : null
  const yearlyPrice = y ? y.amount : null
  const yearlyMonthlyEquivalent =
    yearlyPrice !== null ? Math.round((yearlyPrice / 12) * 100) / 100 : null
  const annualSavingsPercent =
    monthlyPrice !== null &&
    monthlyPrice > 0 &&
    yearlyPrice !== null &&
    yearlyPrice < monthlyPrice * 12
      ? Math.round((1 - yearlyPrice / (monthlyPrice * 12)) * 100)
      : null
  return {
    monthlyPrice,
    yearlyPrice,
    yearlyMonthlyEquivalent,
    annualSavingsPercent,
  }
}

export const plansHandlers = [
  http.get('*/api/Plans/summary', () => {
    const summary: PlansSummary = {
      totalPlans: mockPlans.length,
      activePlans: mockPlans.filter((p) => p.isActive).length,
      inactivePlans: mockPlans.filter((p) => !p.isActive).length,
      activeSubscribers: mockPlans.reduce(
        (sum, p) => sum + (p.activeSubscribersCount ?? 0),
        0,
      ),
    }
    return wrapApiResponse(summary)
  }),

  http.get('*/api/Plans', ({ request }) => {
    const url = new URL(request.url)
    const search = (url.searchParams.get('search') ?? '').trim().toLowerCase()
    const status = url.searchParams.get('status') ?? 'all'
    const billing = url.searchParams.get('billing') ?? 'all'
    const sortBy = url.searchParams.get('sortBy') ?? 'createdAt'
    const sortDescending = url.searchParams.get('sortDescending') === 'true'
    const pageNumber = Number(url.searchParams.get('pageNumber') ?? '1')
    const pageSize = Number(url.searchParams.get('pageSize') ?? '12')

    let filtered = [...mockPlans]

    if (search) {
      filtered = filtered.filter(
        (p) =>
          p.name.toLowerCase().includes(search) ||
          (p.description ?? '').toLowerCase().includes(search),
      )
    }
    if (status === 'active') {
      filtered = filtered.filter((p) => p.isActive)
    } else if (status === 'inactive') {
      filtered = filtered.filter((p) => !p.isActive)
    }
    if (billing === 'monthly') {
      filtered = filtered.filter((p) => p.monthlyPrice !== null)
    } else if (billing === 'yearly') {
      filtered = filtered.filter((p) => p.yearlyPrice !== null)
    } else if (billing === 'both') {
      filtered = filtered.filter(
        (p) => p.monthlyPrice !== null && p.yearlyPrice !== null,
      )
    }

    filtered.sort((a, b) => {
      let cmp = 0
      if (sortBy === 'name') {
        cmp = a.name.localeCompare(b.name)
      } else if (sortBy === 'monthlyPrice') {
        cmp = (a.monthlyPrice ?? -1) - (b.monthlyPrice ?? -1)
      } else if (sortBy === 'yearlyPrice') {
        cmp = (a.yearlyPrice ?? -1) - (b.yearlyPrice ?? -1)
      } else if (sortBy === 'subscribers') {
        cmp = (a.activeSubscribersCount ?? 0) - (b.activeSubscribersCount ?? 0)
      } else {
        cmp = new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime()
      }
      return sortDescending ? -cmp : cmp
    })

    const totalCount = filtered.length
    const totalPages = Math.max(1, Math.ceil(totalCount / pageSize))
    const start = (pageNumber - 1) * pageSize
    const items = filtered.slice(start, start + pageSize)

    return wrapApiResponse({
      items,
      totalCount,
      pageNumber,
      pageSize,
      totalPages,
    })
  }),

  http.get('*/api/Plans/:id/delete-eligibility', ({ params }) => {
    const id = Number(params.id)
    const plan = mockPlans.find((p) => p.id === id)
    if (!plan) {
      return HttpResponse.json(
        { success: false, message: 'Plan not found.', statusCode: 404 },
        { status: 404 },
      )
    }
    const activeSubs = plan.activeSubscribersCount ?? 0
    const totalSubs = plan.totalSubscriptionsCount ?? 0
    const canDelete = !plan.isActive && totalSubs === 0
    const eligibility: PlanDeletionEligibility = {
      planId: plan.id,
      canDelete,
      isActive: plan.isActive,
      blockingReasonCode: plan.isActive
        ? 'PlanIsActive'
        : totalSubs > 0
          ? 'PlanHasSubscriptions'
          : null,
      blockingReason: plan.isActive
        ? 'Deactivate this plan before deleting it.'
        : totalSubs > 0
          ? `Plan is referenced by ${totalSubs} subscription(s).`
          : null,
      activeSubscribersCount: activeSubs,
      totalSubscriptionsCount: totalSubs,
    }
    return wrapApiResponse(eligibility)
  }),

  http.get('*/api/Plans/:id/subscribers', ({ params, request }) => {
    const id = Number(params.id)
    const url = new URL(request.url)
    const search = (url.searchParams.get('search') ?? '').trim().toLowerCase()
    const list = mockSubscribers[id] ?? []
    const items = search
      ? list.filter(
          (s) =>
            s.tenantName.toLowerCase().includes(search) ||
            s.tenantSlug.toLowerCase().includes(search),
        )
      : list
    return wrapApiResponse({
      items,
      totalCount: items.length,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 1,
    })
  }),

  http.get('*/api/Plans/:id/activity', ({ params }) => {
    const id = Number(params.id)
    const items = mockActivity[id] ?? []
    return wrapApiResponse({
      items,
      totalCount: items.length,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 1,
    })
  }),

  http.get('*/api/Plans/:id', ({ params }) => {
    const id = Number(params.id)
    const plan = mockPlans.find((p) => p.id === id)
    if (!plan) {
      return HttpResponse.json(
        { success: false, message: 'Plan not found.', statusCode: 404 },
        { status: 404 },
      )
    }
    return wrapApiResponse(plan)
  }),

  http.post('*/api/Plans', async ({ request }) => {
    const body = (await request.json()) as CreatePlanInput
    if (
      mockPlans.some(
        (p) => p.name.toLowerCase() === body.name.trim().toLowerCase(),
      )
    ) {
      return HttpResponse.json(
        {
          success: false,
          message: 'A plan with this name already exists.',
          statusCode: 409,
        },
        { status: 409 },
      )
    }
    const id = nextPlanId++
    const now = new Date().toISOString()
    const prices = body.prices.map((p, idx) => ({
      id: `price-${id}-${idx}`,
      billingCycle: p.billingCycle,
      amount: p.amount,
      currency: p.currency,
      isActive: p.isActive,
      createdAt: now,
      updatedAt: null,
      concurrencyStamp: `pstamp-${id}-${idx}`,
    }))
    const newPlan: Plan = {
      id,
      name: body.name.trim(),
      description: body.description?.trim() ?? null,
      isActive: body.isActive,
      createdAt: now,
      updatedAt: null,
      concurrencyStamp: `stamp-${id}`,
      limits: { ...body.limits },
      prices,
      ...computePricingFields(prices),
      currency: 'EGP',
      activeSubscribersCount: 0,
      trialingSubscribersCount: 0,
      totalSubscriptionsCount: 0,
    }
    mockPlans = [newPlan, ...mockPlans]
    return wrapApiResponse(newPlan, 'Plan created successfully.', 201)
  }),

  http.put('*/api/Plans/:id', async ({ params, request }) => {
    if (mockPlansConcurrencyConflict) {
      return HttpResponse.json(
        {
          success: false,
          message: 'The plan was modified by another administrator.',
          statusCode: 409,
        },
        { status: 409 },
      )
    }
    const id = Number(params.id)
    const idx = mockPlans.findIndex((p) => p.id === id)
    if (idx === -1) {
      return HttpResponse.json(
        { success: false, message: 'Plan not found.', statusCode: 404 },
        { status: 404 },
      )
    }
    const body = (await request.json()) as UpdatePlanInput
    const existing = mockPlans[idx]
    const now = new Date().toISOString()
    const prices = body.prices
      ? body.prices.map((p, i) => ({
          id: `price-${id}-${i}`,
          billingCycle: p.billingCycle,
          amount: p.amount,
          currency: p.currency,
          isActive: p.isActive,
          createdAt: now,
          updatedAt: now,
          concurrencyStamp: `pstamp-${id}-${i}-u`,
        }))
      : existing.prices
    const updated: Plan = {
      ...existing,
      name: body.name.trim(),
      description: body.description?.trim() ?? null,
      updatedAt: now,
      concurrencyStamp: `${existing.concurrencyStamp}-u`,
      limits: body.limits ? { ...body.limits } : existing.limits,
      prices,
      ...computePricingFields(prices),
    }
    mockPlans[idx] = updated
    return wrapApiResponse(updated, 'Plan updated successfully.')
  }),

  http.patch('*/api/Plans/:id/activate', ({ params }) => {
    const id = Number(params.id)
    const plan = mockPlans.find((p) => p.id === id)
    if (plan) {
      plan.isActive = true
    }
    return wrapApiResponse(null, 'Plan activated successfully.')
  }),

  http.patch('*/api/Plans/:id/deactivate', ({ params }) => {
    const id = Number(params.id)
    const plan = mockPlans.find((p) => p.id === id)
    if (plan) {
      plan.isActive = false
    }
    return wrapApiResponse(null, 'Plan deactivated successfully.')
  }),

  http.delete('*/api/Plans/:id', ({ params }) => {
    const id = Number(params.id)
    const plan = mockPlans.find((p) => p.id === id)
    if (!plan) {
      return HttpResponse.json(
        { success: false, message: 'Plan not found.', statusCode: 404 },
        { status: 404 },
      )
    }
    if (plan.isActive || (plan.totalSubscriptionsCount ?? 0) > 0) {
      return HttpResponse.json(
        {
          success: false,
          message: 'Plan cannot be deleted.',
          statusCode: 409,
        },
        { status: 409 },
      )
    }
    mockPlans = mockPlans.filter((p) => p.id !== id)
    return wrapApiResponse(null, 'Plan deleted successfully.')
  }),
]
