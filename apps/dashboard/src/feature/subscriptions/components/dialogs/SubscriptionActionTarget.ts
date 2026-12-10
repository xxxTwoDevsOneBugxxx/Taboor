import type {
  BillingCycle,
  SubscriptionStatus,
} from '#/feature/tenants/types/tenant-types'

export interface SubscriptionActionTarget {
  id: string
  tenantId: string
  tenantName: string
  planId: number
  planName: string
  planPriceId: string | null
  agreedPrice: number
  currency: string
  billingCycle: BillingCycle
  status: SubscriptionStatus
  startDate: string
  endDate: string
  trialEndsAt: string | null
  autoRenew: boolean
  cancelAtPeriodEnd: boolean
  scheduledCancellationEffectiveAt: string | null
  concurrencyStamp: string
}
