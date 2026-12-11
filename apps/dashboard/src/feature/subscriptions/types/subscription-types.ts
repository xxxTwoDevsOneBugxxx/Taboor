import type {
  BillingCycle,
  RenewalMode,
  SubscriptionStatus,
  TenantStatus,
  TenantUsage,
} from '#/feature/tenants/types/tenant-types'
import type { PlanLimits } from '#/feature/plans/plans-types'
import type { HistoryChangeItem } from '#/feature/history/history-types'

export interface PagedSubscriptionsResult<T> {
  items: T[]
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
  hasPreviousPage: boolean
  hasNextPage: boolean
}

export type SubscriptionAccessMode = 'Normal' | 'Restricted' | 'Denied'

export type ExpirationPreset = 'today' | 'within7days' | 'within14days' | 'within30days'

export interface PlatformSubscriptionListItem {
  id: string
  tenantId: string
  tenantName: string
  tenantSlug: string
  tenantLogoUrl: string | null
  tenantStatus: TenantStatus
  tenantIsDeleted: boolean
  planId: number
  planName: string
  planIsActive: boolean
  planPriceId: string | null
  agreedPrice: number
  currency: string
  billingCycle: BillingCycle
  status: SubscriptionStatus
  startDate: string
  endDate: string
  trialEndsAt: string | null
  wasTrial: boolean
  autoRenew: boolean
  cancelAtPeriodEnd: boolean
  scheduledCancellationEffectiveAt: string | null
  canceledAt: string | null
  cancellationReason: string | null
  isEffectivelyExpired: boolean
  effectiveAccessMode: SubscriptionAccessMode
  concurrencyStamp: string
  createdAt: string
  updatedAt: string | null
}

export interface PlatformSubscriptionsSummary {
  totalSubscriptions: number
  activeCount: number
  trialingCount: number
  expiringSoonCount: number
  expiredCount: number
  canceledCount: number
  pastDueCount: number
}

export interface SubscriptionTermHistory {
  id: string
  tenantSubscriptionId: string
  planId: number
  planName: string
  planPriceId: string | null
  agreedPrice: number
  currency: string
  billingCycle: BillingCycle
  maxBranches: number | null
  maxStaff: number | null
  maxStaffPerBranch: number | null
  maxServices: number | null
  maxServicesPerBranch: number | null
  maxCounters: number | null
  maxCountersPerBranch: number | null
  maxMonthlyTickets: number | null
  maxMonthlyAppointments: number | null
  periodStartDate: string
  periodEndDate: string
  termsCapturedAt: string
  supersededAt: string
  changeType: string
  actorUserId: string | null
  reason: string | null
  entitledFeatureKeys?: string[] | null
}

export interface PlatformSubscriptionDetail extends PlatformSubscriptionListItem {
  scheduledCancellationRequestedAt: string | null
  scheduledCancellationRequestedByUserId: string | null
  scheduledCancellationReason: string | null
  externalSubscriptionId: string | null
  termsCapturedAt: string
  nextRenewalEligibleAt: string | null
  concurrencyStamp: string
  limits: PlanLimits
  usage: TenantUsage | null
  termHistory: SubscriptionTermHistory[] | null
  canRenew: boolean
  canChangePlan: boolean
  canExtendTrial: boolean
  canConvertTrial: boolean
  canScheduleCancellation: boolean
  canUndoCancellation: boolean
  entitledFeatureKeys?: string[] | null
}

export interface QuotaViolation {
  resourceKey: string
  branchId: string | null
  branchName: string | null
  currentUsage: number
  targetLimit: number
  excessUsage: number
}

export interface PlanChangeEligibility {
  isEligible: boolean
  direction: 'Upgrade' | 'Downgrade' | 'Lateral'
  currentPlanId: number
  currentPlanName: string
  targetPlanId: number
  targetPlanName: string
  targetPlanPriceId: string
  targetPrice: number
  targetCurrency: string
  targetBillingCycle: BillingCycle
  effectiveAt: string
  currentEndDate: string
  violations: QuotaViolation[]
  unavailableResources: string[]
  addedFeatureKeys?: string[] | null
  removedFeatureKeys?: string[] | null
}

export interface SubscriptionPlanOption {
  id: number
  name: string
  isActive: boolean
}

export interface SubscriptionFilterMetadata {
  plans: SubscriptionPlanOption[]
}

export interface SubscriptionActivityItem {
  id: string
  action: string
  actorUserId: string | null
  actorName: string | null
  actorEmail: string | null
  isSystemActor: boolean
  createdAt: string
  eventKey: string | null
  actionKey: string | null
  eventTitle: string
  actionLabel: string
  reason: string | null
  changes: HistoryChangeItem[]
}

export interface SubscriptionsQueryParams {
  search?: string
  status?: SubscriptionStatus
  planId?: number
  billingCycle?: BillingCycle
  autoRenew?: boolean
  cancelAtPeriodEnd?: boolean
  expiringSoon?: boolean
  expirationPreset?: string
  expirationFrom?: string
  expirationTo?: string
  tenantId?: string
  sortBy?: string
  sortDirection?: 'asc' | 'desc'
  pageNumber?: number
  pageSize?: number
}

export interface CreateSubscriptionPayload {
  tenantId: string
  planId: number
  isTrial: boolean
  trialDays?: number
  billingCycle?: BillingCycle
  planPriceId?: string
}

export interface RenewSubscriptionPayload {
  billingCycle?: BillingCycle
  customDays?: number
  externalPaymentId?: string
  renewalMode: RenewalMode
  planPriceId?: string
  expectedConcurrencyStamp: string
}

export interface ChangeSubscriptionPlanPayload {
  newPlanId: number
  billingCycle?: BillingCycle
  customDays?: number
  planPriceId?: string
}

export interface ExtendTrialPayload {
  additionalDays: number
  reason: string
}

export interface ConvertTrialPayload {
  planId?: number
  planPriceId?: string
  billingCycle?: BillingCycle
  autoRenew: boolean
}

export interface ScheduleCancellationPayload {
  reason: string
}

export interface UndoCancellationPayload {
  restoreAutoRenew?: boolean
}
