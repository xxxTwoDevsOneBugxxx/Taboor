export type DashboardPeriod = 'Last7Days' | 'Last30Days' | 'Last90Days'
export type DashboardEnvironment = 'Live' | 'Test'

export type DashboardWidgetState =
  | 'Available'
  | 'Empty'
  | 'Unavailable'
  | 'Stale'
  | 'Error'

export type DashboardReasonCode =
  | 'LIVE_MODE_DISABLED'
  | 'AUDIT_PERSISTENCE_FAILED'
  | 'SOURCE_ERROR'
  | 'UNSUPPORTED_CURRENCY'
  | 'FORBIDDEN'
  | (string & {})

export interface DashboardWidgetEnvelope<T> {
  state: DashboardWidgetState
  data: T | null
  reasonCode?: DashboardReasonCode | null
  dataAsOfUtc?: string | null
}

export interface CurrencyMetricValueDto {
  currency: string
  amount: number
}

export interface PlatformDashboardDateRangeDto {
  preset: string
  startDate: string
  endDate: string
  fromUtc: string
  toUtc: string
  timeZoneId: string
}

export interface PlatformDashboardSummaryDto {
  generatedAtUtc: string
  period: DashboardPeriod | string
  environment: DashboardEnvironment | string
  currency: string
  isTestPreview: boolean
  dateRange: PlatformDashboardDateRangeDto
  activeTenants: DashboardWidgetEnvelope<number> | null
  activePaidSubscriptions: DashboardWidgetEnvelope<number> | null
  activeTrials: DashboardWidgetEnvelope<number> | null
  monthlyRecurringContractedValue:
    | DashboardWidgetEnvelope<CurrencyMetricValueDto[]>
    | null
  netCollections: DashboardWidgetEnvelope<CurrencyMetricValueDto[]> | null
  outstandingBalance: DashboardWidgetEnvelope<CurrencyMetricValueDto[]> | null
}

export interface PlatformDashboardSummaryParams {
  period?: DashboardPeriod
  environment?: DashboardEnvironment
  currency?: string
  interactionId?: string
  previousEnvironment?: DashboardEnvironment | 'None'
}

export interface DashboardActionItemDto {
  id: string
  priority: 'High' | 'Medium' | 'Low' | string
  category: string
  count: number
  labelKey: string
  targetRoute: string
  filterParams?: Record<string, string> | null
}

export interface PlatformDashboardActionsDto {
  generatedAtUtc: string
  environment: DashboardEnvironment | string
  currency: string
  isTestPreview: boolean
  assignedToMe: DashboardWidgetEnvelope<DashboardActionItemDto[]> | null
  platformWide: DashboardWidgetEnvelope<DashboardActionItemDto[]> | null
}

export interface PlatformDashboardActionsParams {
  environment?: DashboardEnvironment
  currency?: string
  limit?: number
  interactionId?: string
  previousEnvironment?: DashboardEnvironment | 'None'
}

export interface DashboardTrendPointDto {
  key: string
  label: string
  value: number
}

export interface DashboardTrendSeriesDto {
  key: string
  title: string
  chartType: 'line' | 'bar' | 'donut' | string
  points: DashboardTrendPointDto[]
  unit?: string | null
  currency?: string | null
}

export interface PlatformDashboardTrendsDto {
  generatedAtUtc: string
  period: DashboardPeriod | string
  environment: DashboardEnvironment | string
  currency: string
  isTestPreview: boolean
  dateRange: PlatformDashboardDateRangeDto
  tenantGrowth: DashboardWidgetEnvelope<DashboardTrendSeriesDto> | null
  collectionsTrend: DashboardWidgetEnvelope<DashboardTrendSeriesDto> | null
  subscriptionDistribution:
    | DashboardWidgetEnvelope<DashboardTrendSeriesDto>
    | null
}

export interface PlatformDashboardTrendsParams {
  period?: DashboardPeriod
  environment?: DashboardEnvironment
  currency?: string
  interactionId?: string
  previousEnvironment?: DashboardEnvironment | 'None'
}

export interface DashboardActivityItemDto {
  id: string
  eventKey: string
  actionKey: string
  moduleKey: string
  title: string
  actorName?: string | null
  resourceName?: string | null
  outcome: string
  createdAtUtc: string
  environmentScope: 'Global' | 'Live' | 'Test' | string
}

export interface PlatformDashboardActivityDto {
  generatedAtUtc: string
  environment: DashboardEnvironment | string
  items: DashboardWidgetEnvelope<DashboardActivityItemDto[]>
}

export interface PlatformDashboardActivityParams {
  limit?: number
  environment?: DashboardEnvironment
}

export interface DashboardHealthComponentDto {
  key: string
  name: string
  status: 'Healthy' | 'Degraded' | 'Unhealthy' | 'Unknown' | string
  summary: string
  latencyMs?: number | null
  checkedAtUtc: string
}

export interface PlatformDashboardHealthDto {
  generatedAtUtc: string
  hasWarnings: boolean
  overallState: string
  components: DashboardWidgetEnvelope<DashboardHealthComponentDto[]>
}
