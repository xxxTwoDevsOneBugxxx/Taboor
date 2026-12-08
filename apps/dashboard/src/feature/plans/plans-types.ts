import type { HistoryChangeItem } from '#/feature/history/history-types'

export enum BillingCycle {
  Monthly = 1,
  Yearly = 2,
}

export interface PlanPrice {
  id: string
  billingCycle: BillingCycle | 'Monthly' | 'Yearly'
  amount: number
  currency: string
  isActive: boolean
  createdAt: string
  updatedAt?: string | null
  concurrencyStamp: string
}

export interface PlanLimits {
  maxBranches: number | null
  maxStaff: number | null
  maxStaffPerBranch: number | null
  maxServices: number | null
  maxServicesPerBranch: number | null
  maxCounters: number | null
  maxCountersPerBranch: number | null
  maxMonthlyTickets: number | null
  maxMonthlyAppointments: number | null
}

export interface Plan {
  id: number
  name: string
  description?: string | null
  isActive: boolean
  createdAt: string
  updatedAt?: string | null
  concurrencyStamp: string
  limits: PlanLimits
  prices: PlanPrice[]
  monthlyPrice: number | null
  yearlyPrice: number | null
  yearlyMonthlyEquivalent: number | null
  annualSavingsPercent: number | null
  currency: string
  activeSubscribersCount?: number | null
  trialingSubscribersCount?: number | null
  totalSubscriptionsCount?: number | null
}

export interface PlanPriceInput {
  billingCycle: BillingCycle
  amount: number
  currency: string
  isActive: boolean
}

export interface CreatePlanInput {
  name: string
  description?: string
  isActive: boolean
  prices: PlanPriceInput[]
  limits: PlanLimits
}

export interface UpdatePlanInput {
  name: string
  description?: string
  prices?: PlanPriceInput[]
  limits?: PlanLimits
  concurrencyStamp?: string
}

export interface PlansSummary {
  totalPlans: number
  activePlans: number
  inactivePlans: number
  activeSubscribers?: number | null
}

export interface PlanDeletionEligibility {
  planId: number
  canDelete: boolean
  isActive: boolean
  blockingReasonCode?: string | null
  blockingReason?: string | null
  activeSubscribersCount?: number | null
  totalSubscriptionsCount?: number | null
}

export interface PlanSubscriber {
  subscriptionId: string
  tenantId: string
  tenantName: string
  tenantSlug: string
  tenantStatus: string | number
  status: string | number
  billingCycle: BillingCycle | string
  agreedPrice: number
  currency: string
  startDate: string
  endDate: string
  trialEndsAt?: string | null
  termsCapturedAt: string
}

export interface PlanActivity {
  id: string
  action: string
  actorUserId?: string | null
  actorName?: string | null
  actorEmail?: string | null
  previousValuesJson?: string | null
  newValuesJson?: string | null
  createdAt: string
  eventKey?: string | null
  actionKey?: string | null
  eventTitle?: string | null
  actionLabel?: string | null
  changes?: HistoryChangeItem[] | null
}

export interface PlansQueryParams {
  pageNumber?: number
  pageSize?: number
  search?: string
  status?: 'all' | 'active' | 'inactive'
  billing?: 'all' | 'monthly' | 'yearly' | 'both'
  sortBy?: 'name' | 'monthlyPrice' | 'yearlyPrice' | 'createdAt' | 'subscribers'
  sortDescending?: boolean
  onlyActivated?: boolean
}

export interface PagedResult<T> {
  items: T[]
  totalCount: number
  pageNumber: number
  pageSize: number
  totalPages: number
}

export type { ApiResponse } from '#/types/api'
