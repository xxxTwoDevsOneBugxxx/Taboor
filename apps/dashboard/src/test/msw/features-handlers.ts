import { HttpResponse, http } from 'msw'
import type {
  FeatureBranchOption,
  FeatureGlobalImpact,
  FeatureOverrideItem,
  FeatureRegistryItem,
  FeatureSummary,
  PlanEntitlements,
  TenantFeaturesOverview,
} from '#/feature/features/types/feature-types'

export const sampleFeaturesRegistry: FeatureRegistryItem[] = [
  {
    key: 'Features.BranchManagement',
    name: 'Branch Management',
    description: 'Create, configure, and manage company branches.',
    category: 'Operations',
    categoryLabel: 'Operations',
    lifecycleStatus: 'Available',
    supportsPlanEntitlement: true,
    supportsTenantOverride: true,
    supportsBranchOverride: false,
    supportsRestrictedMode: true,
    dependencies: [],
    dependents: ['Features.QueueManagement'],
    globalIsEnabled: true,
    globalRestrictionMode: 'None',
    globalReason: null,
    globalExpiresAt: null,
    globalUpdatedAt: null,
    globalConcurrencyStamp: null,
    contractualSubscriptionCount: 2,
    affectedTenantCount: 2,
    affectedBranchOverrideCount: 0,
  },
  {
    key: 'Features.ServiceManagement',
    name: 'Service Management',
    description: 'Create service catalogs and branch assignments.',
    category: 'Operations',
    categoryLabel: 'Operations',
    lifecycleStatus: 'Available',
    supportsPlanEntitlement: true,
    supportsTenantOverride: true,
    supportsBranchOverride: true,
    supportsRestrictedMode: true,
    dependencies: [],
    dependents: ['Features.QueueManagement'],
    globalIsEnabled: true,
    globalRestrictionMode: 'None',
    globalReason: null,
    globalExpiresAt: null,
    globalUpdatedAt: null,
    globalConcurrencyStamp: null,
    contractualSubscriptionCount: 1,
    affectedTenantCount: 1,
    affectedBranchOverrideCount: 1,
  },
  {
    key: 'Features.QueueManagement',
    name: 'Queue Management',
    description: 'Issue, call, serve, and manage live queue tickets.',
    category: 'Operations',
    categoryLabel: 'Operations',
    lifecycleStatus: 'Planned',
    supportsPlanEntitlement: true,
    supportsTenantOverride: true,
    supportsBranchOverride: true,
    supportsRestrictedMode: true,
    dependencies: ['Features.BranchManagement', 'Features.ServiceManagement'],
    dependents: [],
    globalIsEnabled: true,
    globalRestrictionMode: 'None',
    globalReason: null,
    globalExpiresAt: null,
    globalUpdatedAt: null,
    globalConcurrencyStamp: null,
    contractualSubscriptionCount: 0,
    affectedTenantCount: 0,
    affectedBranchOverrideCount: 0,
  },
]

export const sampleFeaturesSummary: FeatureSummary = {
  totalFeatures: 3,
  availableFeatures: 2,
  plannedFeatures: 1,
  globallyRestrictedCount: 0,
  activeTenantOverridesCount: 1,
  activeBranchOverridesCount: 1,
}

export const sampleOverrides: FeatureOverrideItem[] = [
  {
    id: 'ov-tenant-1',
    featureKey: 'Features.ServiceManagement',
    featureName: 'Service Management',
    scope: 'Tenant',
    tenantId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantName: 'Cairo Care Clinic',
    branchId: null,
    branchName: null,
    state: 'Enabled',
    restrictionMode: 'None',
    reason: 'Pilot grant',
    effectiveFrom: '2026-12-01T00:00:00Z',
    expiresAt: '2027-01-01T00:00:00Z',
    isActive: true,
    isExpired: false,
    revokedAt: null,
    revocationReason: null,
    createdAt: '2026-12-01T00:00:00Z',
    updatedAt: '2026-12-01T00:00:00Z',
    concurrencyStamp: 'ov-stamp-1',
    effectiveAccessMode: 'Normal',
    effectiveReasonCode: 'Available',
    effectiveReasonMessage: 'Feature is available.',
  },
  {
    id: 'ov-branch-1',
    featureKey: 'Features.ServiceManagement',
    featureName: 'Service Management',
    scope: 'Branch',
    tenantId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantName: 'Cairo Care Clinic',
    branchId: 'br-1',
    branchName: 'Nasr City Branch',
    state: 'Disabled',
    restrictionMode: 'Restricted',
    reason: 'Branch maintenance',
    effectiveFrom: '2026-12-05T00:00:00Z',
    expiresAt: '2027-01-05T00:00:00Z',
    isActive: true,
    isExpired: false,
    revokedAt: null,
    revocationReason: null,
    createdAt: '2026-12-05T00:00:00Z',
    updatedAt: '2026-12-05T00:00:00Z',
    concurrencyStamp: 'ov-stamp-2',
    effectiveAccessMode: 'Restricted',
    effectiveReasonCode: 'BranchRestricted',
    effectiveReasonMessage: 'This feature is currently restricted for this branch.',
  },
]

let currentPlanEntitlements: PlanEntitlements = {
  planId: 1,
  planName: 'Starter',
  planIsActive: true,
  concurrencyStamp: 'plan-stamp-1',
  entitledFeatureKeys: ['Features.BranchManagement'],
  features: [
    {
      featureKey: 'Features.BranchManagement',
      featureName: 'Branch Management',
      categoryLabel: 'Operations',
      lifecycleStatus: 'Available',
      isIncluded: true,
      dependencies: [],
    },
    {
      featureKey: 'Features.ServiceManagement',
      featureName: 'Service Management',
      categoryLabel: 'Operations',
      lifecycleStatus: 'Available',
      isIncluded: false,
      dependencies: [],
    },
    {
      featureKey: 'Features.QueueManagement',
      featureName: 'Queue Management',
      categoryLabel: 'Operations',
      lifecycleStatus: 'Planned',
      isIncluded: false,
      dependencies: ['Features.BranchManagement', 'Features.ServiceManagement'],
    },
  ],
}

export const featuresHandlers = [
  http.get('*/platform/features', ({ request }) => {
    const url = new URL(request.url)
    const search = url.searchParams.get('search')?.toLowerCase() ?? ''
    const lifecycle = url.searchParams.get('lifecycleStatus') ?? ''
    const filtered = sampleFeaturesRegistry.filter((f) => {
      if (lifecycle && f.lifecycleStatus !== lifecycle) return false
      if (search && !f.name.toLowerCase().includes(search) && !f.key.toLowerCase().includes(search)) {
        return false
      }
      return true
    })
    return HttpResponse.json({ success: true, data: filtered })
  }),

  http.get('*/platform/features/summary', () =>
    HttpResponse.json({ success: true, data: sampleFeaturesSummary }),
  ),

  http.get('*/platform/features/:featureKey/impact', ({ params }) => {
    const impact: FeatureGlobalImpact = {
      featureKey: String(params.featureKey),
      contractualSubscriptionCount: 2,
      affectedActiveTenantCount: 2,
      affectedBranchOverrideCount: 1,
      dependentFeatureKeys: ['Features.QueueManagement'],
    }
    return HttpResponse.json({ success: true, data: impact })
  }),

  http.put('*/platform/features/:featureKey/global', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.get('*/platform/features/plans/:planId', () =>
    HttpResponse.json({ success: true, data: currentPlanEntitlements }),
  ),

  http.put('*/platform/features/plans/:planId', async ({ request }) => {
    const body = (await request.json()) as { featureKeys: string[] }
    currentPlanEntitlements = {
      ...currentPlanEntitlements,
      entitledFeatureKeys: body.featureKeys,
      features: currentPlanEntitlements.features.map((f) => ({
        ...f,
        isIncluded: body.featureKeys.includes(f.featureKey),
      })),
    }
    return HttpResponse.json({
      success: true,
      data: currentPlanEntitlements,
    })
  }),

  http.get('*/platform/features/overrides', ({ request }) => {
    const url = new URL(request.url)
    const scope = url.searchParams.get('scope')
    const items = scope
      ? sampleOverrides.filter((o) => o.scope === scope)
      : sampleOverrides
    return HttpResponse.json({
      success: true,
      data: {
        items,
        pageNumber: 1,
        pageSize: 10,
        totalCount: items.length,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    })
  }),

  http.post('*/platform/features/overrides', () =>
    HttpResponse.json({ success: true, data: { id: 'ov-new-1' } }),
  ),

  http.put('*/platform/features/overrides/:id', ({ params }) =>
    HttpResponse.json({ success: true, data: { id: String(params.id) } }),
  ),

  http.post('*/platform/features/overrides/:id/revoke', () =>
    HttpResponse.json({ success: true, data: null }),
  ),

  http.get('*/platform/features/tenants/:tenantId/branches', () => {
    const branches: FeatureBranchOption[] = [
      { id: 'br-1', name: 'Nasr City Branch', isActive: true },
    ]
    return HttpResponse.json({ success: true, data: branches })
  }),

  http.get('*/platform/features/tenants/:tenantId/effective', ({ params }) => {
    const overview: TenantFeaturesOverview = {
      tenantId: String(params.tenantId),
      tenantName: 'Cairo Care Clinic',
      subscriptionAccessMode: 'Normal',
      features: [
        {
          featureKey: 'Features.BranchManagement',
          featureName: 'Branch Management',
          description: 'Manage branches',
          category: 'Operations',
          categoryLabel: 'Operations',
          lifecycleStatus: 'Available',
          effectiveAccessMode: 'Normal',
          reasonCode: 'Available',
          reasonMessage: 'Feature is available.',
          hasContractualEntitlement: true,
          isEnabledByOverride: false,
          isRestrictedByDependency: false,
          blockingDependencyKey: null,
          restrictionExpiresAt: null,
          dependencies: [],
        },
      ],
    }
    return HttpResponse.json({ success: true, data: overview })
  }),

  http.get('*/platform/features/activity', () =>
    HttpResponse.json({
      success: true,
      data: {
        items: [],
        pageNumber: 1,
        pageSize: 15,
        totalCount: 0,
        totalPages: 0,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    }),
  ),
]
