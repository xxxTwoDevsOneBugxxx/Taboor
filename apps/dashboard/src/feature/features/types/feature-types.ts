import type { TenantStatus } from '#/feature/tenants/types/tenant-types'
import type { SubscriptionAccessMode } from '#/feature/subscriptions/types/subscription-types'

export type FeatureLifecycleStatus = 'Planned' | 'Available' | 'Deprecated' | 'Retired'

export type FeatureAccessMode = 'Normal' | 'Restricted' | 'FullDisable' | 'Unavailable'

export type FeatureOverrideState = 'Inherit' | 'Enabled' | 'Disabled'

export type FeatureRestrictionMode = 'None' | 'Restricted' | 'FullDisable'

export type FeatureOverrideScope = 'Tenant' | 'Branch'

export interface FeatureRegistryItem {
  key: string
  name: string
  description: string
  category: string
  categoryLabel: string
  lifecycleStatus: FeatureLifecycleStatus
  supportsPlanEntitlement: boolean
  supportsTenantOverride: boolean
  supportsBranchOverride: boolean
  supportsRestrictedMode: boolean
  dependencies: string[]
  dependents: string[]
  globalIsEnabled: boolean
  globalRestrictionMode: FeatureRestrictionMode
  globalReason?: string | null
  globalExpiresAt?: string | null
  globalUpdatedAt?: string | null
  globalConcurrencyStamp?: string | null
  contractualSubscriptionCount?: number | null
  affectedTenantCount?: number | null
  affectedBranchOverrideCount?: number | null
}

export interface FeatureSummary {
  totalFeatures: number
  availableFeatures: number
  plannedFeatures: number
  globallyRestrictedCount: number
  activeTenantOverridesCount: number
  activeBranchOverridesCount: number
}

export interface FeatureGlobalImpact {
  featureKey: string
  contractualSubscriptionCount: number
  affectedActiveTenantCount: number
  affectedBranchOverrideCount: number
  dependentFeatureKeys: string[]
}

export interface PlanEntitlementItem {
  featureKey: string
  featureName: string
  categoryLabel: string
  lifecycleStatus: FeatureLifecycleStatus
  isIncluded: boolean
  dependencies: string[]
}

export interface PlanEntitlements {
  planId: number
  planName: string
  planIsActive: boolean
  concurrencyStamp: string
  entitledFeatureKeys: string[]
  features: PlanEntitlementItem[]
}

export interface FeatureOverrideItem {
  id: string
  featureKey: string
  featureName: string
  scope: FeatureOverrideScope
  tenantId: string
  tenantName: string
  branchId?: string | null
  branchName?: string | null
  state: FeatureOverrideState
  restrictionMode: FeatureRestrictionMode
  reason: string
  effectiveFrom: string
  expiresAt?: string | null
  isActive: boolean
  isExpired: boolean
  revokedAt?: string | null
  revocationReason?: string | null
  createdAt: string
  updatedAt?: string | null
  concurrencyStamp: string
  effectiveAccessMode: FeatureAccessMode
  effectiveReasonCode: string
  effectiveReasonMessage: string
}

export interface TenantFeatureAvailability {
  featureKey: string
  featureName: string
  description: string
  category: string
  categoryLabel: string
  lifecycleStatus: FeatureLifecycleStatus
  effectiveAccessMode: FeatureAccessMode
  reasonCode: string
  reasonMessage: string
  hasContractualEntitlement: boolean
  isEnabledByOverride: boolean
  isRestrictedByDependency: boolean
  blockingDependencyKey?: string | null
  restrictionExpiresAt?: string | null
  dependencies: string[]
}

export interface TenantFeaturesOverview {
  tenantId: string
  tenantName: string
  subscriptionAccessMode: SubscriptionAccessMode
  features: TenantFeatureAvailability[]
}

export interface FeatureBranchOption {
  id: string
  name: string
  isActive: boolean
}

export interface FeatureActivityItem {
  id: string
  action: string
  actorUserId?: string | null
  actorName?: string | null
  actorEmail?: string | null
  isSystemActor: boolean
  createdAt: string
  eventKey?: string | null
  actionKey?: string | null
  eventTitle: string
  actionLabel: string
  resourceName?: string | null
  reason?: string | null
}

export interface PagedFeaturesResult<T> {
  items: T[]
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
  hasPreviousPage: boolean
  hasNextPage: boolean
}

export interface FeaturesRegistryQueryParams {
  search?: string
  category?: string
  lifecycleStatus?: FeatureLifecycleStatus
  globalStatus?: string
}

export interface FeatureOverridesQueryParams {
  scope?: FeatureOverrideScope
  tenantId?: string
  branchId?: string
  featureKey?: string
  state?: FeatureOverrideState
  activeOnly?: boolean
  search?: string
  pageNumber?: number
  pageSize?: number
}

export interface UpdateGlobalFeatureFlagPayload {
  isEnabled: boolean
  restrictionMode: FeatureRestrictionMode
  reason?: string
  expiresAt?: string | null
  expectedConcurrencyStamp?: string | null
}

export interface UpdatePlanEntitlementsPayload {
  featureKeys: string[]
  expectedConcurrencyStamp?: string | null
}

export interface UpsertFeatureOverridePayload {
  featureKey: string
  scope: FeatureOverrideScope
  tenantId: string
  branchId?: string | null
  state: FeatureOverrideState
  restrictionMode: FeatureRestrictionMode
  reason: string
  expiresAt?: string | null
  expectedConcurrencyStamp?: string | null
}

export interface RevokeFeatureOverridePayload {
  reason: string
  expectedConcurrencyStamp?: string | null
}

export type FeatureTenantRef = {
  id: string
  name: string
  slug: string
  status: TenantStatus
}
