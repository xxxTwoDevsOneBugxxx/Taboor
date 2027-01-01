export interface HistorySummary {
  totalRecords: number
  todayActivity: number
  dataChanges: number
  viewActivity: number
}

export interface HistoryChangeItem {
  fieldKey: string
  fieldLabel: string
  previousValue: string | null
  newValue: string | null
  valueType: string
  isSensitive: boolean
}

export interface HistoryItem {
  id: string
  createdAt: string
  actorUserId: string | null
  actorDisplayName: string
  actorEmail: string | null
  eventKey: string
  actionKey: string
  moduleKey: string
  actionLabel: string
  eventTitle: string
  moduleLabel: string
  entityType: string
  entityId: string
  resourceName: string | null
  targetUserId: string | null
  tenantId: string | null
  scope: string
  outcome: string
  outcomeLabel: string
  canNavigateToResource: boolean
  resourceRoute: string | null
  hasChanges: boolean
  changeCount: number
}

export interface HistoryDetail extends HistoryItem {
  branchId: string | null
  scopeLabel: string
  reason: string | null
  canViewSensitiveData: boolean
  ipAddress: string | null
  userAgent: string | null
  correlationId: string | null
  retentionExpiresAt: string | null
  retentionPolicyVersion: number
  changes: HistoryChangeItem[]
  metadata: Record<string, string | null> | null
}

export interface HistoryPagedResponse {
  items: HistoryItem[]
  totalCount: number
  pageNumber: number
  pageSize: number
  totalPages: number
}

export interface HistoryFilterOption {
  key: string
  label: string
}

export interface HistoryFiltersResponse {
  modules: HistoryFilterOption[]
  actions: HistoryFilterOption[]
}

export interface HistoryActorOption {
  actorUserId: string
  displayName: string
  email: string | null
}

export type HistoryDatePreset =
  | 'all'
  | 'today'
  | 'yesterday'
  | 'last7days'
  | 'last30days'
  | 'custom'
export type HistorySortBy = 'createdAt' | 'actor' | 'module' | 'action'
export type HistorySortDirection = 'asc' | 'desc'

export interface HistoryQueryParams {
  search?: string
  moduleKey?: string
  actionKey?: string
  actorUserId?: string
  datePreset?: string
  fromUtc?: string
  toUtc?: string
  tzOffsetMinutes?: number
  viewsOnly?: boolean
  sortBy?: HistorySortBy
  sortDirection?: HistorySortDirection
  pageNumber?: number
  pageSize?: number
}

export interface RecordHistoryViewPayload {
  moduleKey: 'roles' | 'users' | 'plans' | 'tenants' | 'subscriptions' | 'features' | 'history' | 'reports' | 'support'
  entityType: string
  entityId: string
  resourceName?: string | null
  interactionId: string
  targetUserId?: string | null
  tenantId?: string | null
}
