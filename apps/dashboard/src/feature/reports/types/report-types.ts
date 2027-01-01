export type ReportPreset =
  | 'Today'
  | 'Last7Days'
  | 'Last30Days'
  | 'Last90Days'
  | 'ThisMonth'
  | 'LastMonth'
  | 'ThisYear'
  | 'AllTime'
  | 'Custom'

export interface ReportFilterState {
  preset: ReportPreset
  startDate?: string
  endDate?: string
  compare?: boolean
}

export interface ReportKpiCard {
  key: string
  label: string
  numericValue?: number | null
  displayValue?: string | null
  valueType: 'number' | 'currency' | 'percent' | 'text' | 'unavailable' | string
  previousNumericValue?: number | null
  changePercent?: number | null
  isPeriodMetric: boolean
  note?: string | null
}

export interface ReportChartPoint {
  key: string
  label: string
  value: number
  secondaryValue?: number | null
  filterKey?: string | null
  filterValue?: string | null
}

export interface ReportChartSeries {
  key: string
  title: string
  chartType: 'line' | 'bar' | 'donut' | string
  points: ReportChartPoint[]
  primarySeriesLabel?: string | null
  secondarySeriesLabel?: string | null
  note?: string | null
}

export interface ReportLandingSecondaryMetric {
  label: string
  value: string
  numericValue?: number | null
  valueType?: 'number' | 'currency' | 'text' | string
}

export interface ReportLandingSegment {
  label: string
  value: number
  tone?: 'primary' | 'success' | 'warning' | 'danger' | 'muted' | string
}

export interface ReportLandingCard {
  key: string
  route: string
  title: string
  description: string
  headlineLabel: string
  headlineValue: string
  secondaryLabel?: string | null
  secondaryValue?: string | null
  trendPercent?: number | null
  sparkline: number[]
  chartType?: 'area' | 'bar' | 'segmented' | string
  secondaryMetrics?: ReportLandingSecondaryMetric[] | null
  canCompare?: boolean
  headlineNumericValue?: number | null
  headlineValueType?: 'number' | 'currency' | 'text' | string
  segments?: ReportLandingSegment[] | null
}

export interface ReportsLandingResponse {
  cards: ReportLandingCard[]
  generatedAtUtc: string
}

export interface ReportPeriodMetadata {
  preset: string
  startDateCairo?: string | null
  endDateCairo: string
  canCompare: boolean
  compareEnabled: boolean
  granularity: string
  timeZoneId: string
  instrumentationStartedAtUtc?: string | null
  hasFullPeriodCoverage?: boolean | null
}

export interface AnalyticsReportResponse {
  period: ReportPeriodMetadata
  kpis: ReportKpiCard[]
  charts: ReportChartSeries[]
  engagementKpis?: ReportKpiCard[]
}

export interface PagedReportResult<T> {
  items: T[]
  totalCount: number
  pageNumber: number
  pageSize: number
  totalPages: number
}

export interface TenantReportRow {
  id: string
  name: string
  logoUrl?: string | null
  category: string
  categoryLabel: string
  status: string
  statusLabel: string
  planName?: string | null
  branchesCount?: number | null
  membersCount?: number | null
  createdAt: string
}

export interface SubscriptionReportRow {
  id: string
  tenantId: string
  tenantName: string
  planName: string
  billingCycle: string
  billingCycleLabel: string
  status: string
  statusLabel: string
  cancelAtPeriodEnd: boolean
  agreedPrice: number
  currency: string
  startDate: string
  endDate: string
  cancellationReason?: string | null
}

export interface PlanQuotaUtilizationItem {
  limitKey: string
  limitLabel: string
  used?: number | null
  limit?: number | null
  utilizationPercent?: number | null
  state: 'Normal' | 'Approaching' | 'Exceeded' | 'Unlimited' | 'Unavailable' | string
}

export interface TenantQuotaUtilizationRow {
  tenantId: string
  tenantName: string
  planName: string
  subscriptionStatus: string
  limits: PlanQuotaUtilizationItem[]
  approachingCount: number
  exceededCount: number
}

export interface UserReportRow {
  id: string
  fullName: string
  email?: string | null
  phoneNumber?: string | null
  accountStatus: string
  accountStatusLabel: string
  roles: string[]
  tenantsCount: number
  createdAt: string
  lastLoginAt?: string | null
}

export interface FeatureReportRow {
  featureKey: string
  featureName: string
  category: string
  categoryLabel: string
  lifecycleStatus: string
  lifecycleLabel: string
  globalStatusLabel: string
  entitledCompaniesCount: number
  permittedCompaniesCount: number
  usingCompaniesCount: number
  entitledPercent?: number | null
  tenantOverridesCount: number
  branchOverridesCount: number
}

export interface CommercialReportRow {
  subscriptionId: string
  tenantId: string
  tenantName: string
  planName: string
  billingCycle: string
  billingCycleLabel: string
  status: string
  statusLabel: string
  cancelAtPeriodEnd: boolean
  agreedPrice: number
  monthlyEquivalentEgp: number
  annualizedValueEgp: number
  currency: string
  startDate: string
  endDate: string
}

export interface TenantsReportTableParams extends ReportFilterState {
  status?: string
  category?: string
  planId?: string
  branchSizeBucket?: string
  search?: string
  sortBy?: string
  sortDescending?: boolean
  pageNumber?: number
  pageSize?: number
}

export interface SubscriptionsReportTableParams extends ReportFilterState {
  status?: string
  billingCycle?: string
  planId?: string
  cancelAtPeriodEnd?: boolean
  expiringSoonDays?: number
  search?: string
  sortBy?: string
  sortDescending?: boolean
  pageNumber?: number
  pageSize?: number
}

export interface PlansUtilizationParams extends ReportFilterState {
  planId?: string
  approachingThresholdPercent?: number
  search?: string
  pageNumber?: number
  pageSize?: number
}

export interface UsersReportTableParams extends ReportFilterState {
  accountStatus?: string
  roleName?: string
  search?: string
  pageNumber?: number
  pageSize?: number
}

export interface FeaturesReportTableParams extends ReportFilterState {
  category?: string
  lifecycleStatus?: string
  search?: string
  pageNumber?: number
  pageSize?: number
}

export interface CommercialReportTableParams extends ReportFilterState {
  planId?: string
  billingCycle?: string
  search?: string
  pageNumber?: number
  pageSize?: number
}
