export type TenantStatus = 'Pending' | 'Active' | 'Suspended'

export type BusinessCategory =
  | 'Unspecified'
  | 'Healthcare'
  | 'Banking'
  | 'Telecommunications'
  | 'Government'
  | 'Retail'
  | 'Restaurants'
  | 'Other'

export type TenantCreationSource = 'Unknown' | 'PlatformAdmin' | 'SelfService'

export type SubscriptionStatus =
  | 'Trialing'
  | 'Active'
  | 'PastDue'
  | 'Canceled'
  | 'Expired'

export type BillingCycle = 'Monthly' | 'Yearly'

export function normalizeBillingCycle(cycle: unknown): BillingCycle | null {
  if (cycle === 'Monthly' || cycle === 1) return 'Monthly'
  if (cycle === 'Yearly' || cycle === 2) return 'Yearly'
  return null
}

export type RenewalMode = 'KeepExistingTerms' | 'ApplyCurrentPlanTerms'

export type TenantRole = 'Owner' | 'Admin' | 'Staff'

export interface TenantListItem {
  id: string
  name: string
  slug: string
  logoUrl?: string | null
  category: BusinessCategory
  creationSource: TenantCreationSource
  contactEmail?: string | null
  contactPhone?: string | null
  status: TenantStatus
  isDeleted: boolean
  deletedAt?: string | null
  createdAt: string
  ownerName?: string | null
  additionalOwnersCount: number
  ownerEmail?: string | null
  ownerPhone?: string | null
  branchesCount?: number | null
  membersCount?: number | null
  planId?: number | null
  planName?: string | null
  planPrice?: number | null
  currency?: string | null
  billingCycle?: BillingCycle | null
  subscriptionStatus?: SubscriptionStatus | null
  subscriptionStartDate?: string | null
  subscriptionEndDate?: string | null
  autoRenew: boolean
  concurrencyStamp: string
  subscriptionConcurrencyStamp?: string | null
}

export interface TenantSummary {
  totalCompanies: number
  activeCompanies: number
  pendingCompanies: number
  suspendedCompanies: number
  deletedCompanies: number
}

export interface TenantSubscription {
  id: string
  planId: number
  planName: string
  price: number
  billingCycle: BillingCycle
  status: SubscriptionStatus
  startDate: string
  endDate: string
  trialEndsAt?: string | null
  autoRenew: boolean
  externalSubscriptionId?: string | null
  canceledAt?: string | null
  cancellationReason?: string | null
  maxBranches?: number | null
  maxServices?: number | null
  maxServicesPerBranch?: number | null
  currency?: string
  planPriceId?: string | null
  maxStaff?: number | null
  maxStaffPerBranch?: number | null
  maxCounters?: number | null
  maxCountersPerBranch?: number | null
  maxMonthlyTickets?: number | null
  maxMonthlyAppointments?: number | null
  cancelAtPeriodEnd?: boolean
  scheduledCancellationEffectiveAt?: string | null
  scheduledCancellationReason?: string | null
  wasTrial?: boolean
  concurrencyStamp?: string | null
}

export interface TenantMember {
  id: string
  userId: string
  fullName: string
  email?: string | null
  phoneNumber?: string | null
  role: TenantRole
  jobTitle?: string | null
  isActive: boolean
  hasPendingInvitation: boolean
  joinedAt: string
}

export type TenantQuotaStatus =
  | 'Unlimited'
  | 'Normal'
  | 'NearLimit'
  | 'AtLimit'
  | 'OverLimit'
  | 'Unavailable'

export interface TenantQuotaMetric {
  key: string
  used?: number | null
  limit?: number | null
  remaining?: number | null
  isUnlimited: boolean
  isSupported: boolean
  status: TenantQuotaStatus
}

export interface TenantUsage {
  metrics: TenantQuotaMetric[]
}

export interface TenantDetail {
  id: string
  name: string
  slug: string
  logoUrl?: string | null
  category: BusinessCategory
  description?: string | null
  headquartersAddress?: string | null
  websiteUrl?: string | null
  countryCode: string
  defaultLanguage: string
  timeZone: string
  currency: string
  creationSource: TenantCreationSource
  contactEmail?: string | null
  contactPhone?: string | null
  status: TenantStatus
  createdAt: string
  updatedAt?: string | null
  suspendedAt?: string | null
  suspensionReason?: string | null
  isDeleted: boolean
  deletedAt?: string | null
  deletionReason?: string | null
  concurrencyStamp: string
  currentSubscription?: TenantSubscription | null
  subscriptions: TenantSubscription[]
  members: TenantMember[]
  usage?: TenantUsage | null
}

export interface TenantActivityChange {
  fieldKey: string
  fieldLabel: string
  previousValue?: string | null
  newValue?: string | null
  isSensitive: boolean
}

export interface TenantActivityItem {
  id: string
  action: string
  actorUserId?: string | null
  actorName?: string | null
  actorEmail?: string | null
  createdAt: string
  eventKey?: string | null
  actionKey?: string | null
  moduleKey?: string | null
  eventTitle: string
  actionLabel: string
  moduleLabel: string
  reason?: string | null
  changes: TenantActivityChange[]
}

export interface TenantPermanentDeleteEligibility {
  tenantId: string
  name: string
  slug: string
  isDeleted: boolean
  canPermanentlyDelete: boolean
  blockingReasons: string[]
  protectedRecords: string[]
  disposableRecords: string[]
  subscriptionsCount: number
  termHistoryCount: number
  branchesCount: number
  servicesCount: number
  membersCount: number
  invitationsCount: number
}

export interface TenantsQueryParams {
  pageNumber?: number
  pageSize?: number
  search?: string
  status?: TenantStatus
  subStatus?: SubscriptionStatus
  noSubscription?: boolean
  planId?: number
  category?: BusinessCategory
  creationSource?: TenantCreationSource
  deletedOnly?: boolean
  hasBranchesOnly?: boolean
  sortBy?: 'createdAt' | 'name' | 'status' | 'planName'
  sortDescending?: boolean
}

export interface PagedTenantsResult {
  items: TenantListItem[]
  totalCount: number
  pageNumber: number
  pageSize: number
  totalPages: number
}
