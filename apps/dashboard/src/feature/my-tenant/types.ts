export type TenantStatus = 'Active' | 'Suspended'

export type TenantRole = 'Owner' | 'Admin' | 'Staff'

export type BillingCycle = 'Monthly' | 'Yearly'

export type SubscriptionStatus =
  | 'Trialing'
  | 'Active'
  | 'PastDue'
  | 'Canceled'
  | 'Expired'

export interface MyTenantSubscription {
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
  isOperational: boolean
  maxBranches: number | null
  maxServices: number | null
  maxServicesPerBranch: number | null
}

export interface MyTenantUsage {
  branchesCount: number
  servicesCount: number
  membersCount: number
}

export interface MyTenant {
  id: string
  name: string
  slug: string
  logoUrl?: string | null
  contactEmail: string
  contactPhone: string
  status: TenantStatus
  role: TenantRole
  jobTitle?: string | null
  createdAt: string
  updatedAt?: string | null
  subscription?: MyTenantSubscription | null
  usage: MyTenantUsage
}

export interface UpdateMyTenantPayload {
  name: string
  contactEmail: string
  contactPhone: string
  logoUrl?: string | null
}
