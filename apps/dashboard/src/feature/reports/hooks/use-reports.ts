import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { reportsApi } from '../api/reports-api'
import type {
  CommercialReportTableParams,
  FeaturesReportTableParams,
  PlansUtilizationParams,
  ReportFilterState,
  SubscriptionsReportTableParams,
  TenantsReportTableParams,
  UsersReportTableParams,
} from '../types/report-types'

function useUiLanguage() {
  const { i18n } = useTranslation()
  return (i18n.resolvedLanguage ?? i18n.language).toLowerCase().startsWith('ar')
    ? 'ar'
    : 'en'
}

export const reportKeys = {
  all: ['platform-reports'] as const,
  landing: (lang: string, filter: ReportFilterState | string) =>
    [...reportKeys.all, 'landing', lang, filter] as const,
  tenants: (lang: string, filter: ReportFilterState) =>
    [...reportKeys.all, 'tenants', lang, filter] as const,
  tenantsTable: (lang: string, params: TenantsReportTableParams) =>
    [...reportKeys.all, 'tenants-table', lang, params] as const,
  subscriptions: (lang: string, filter: ReportFilterState) =>
    [...reportKeys.all, 'subscriptions', lang, filter] as const,
  subscriptionsTable: (lang: string, params: SubscriptionsReportTableParams) =>
    [...reportKeys.all, 'subscriptions-table', lang, params] as const,
  plans: (lang: string, filter: ReportFilterState) =>
    [...reportKeys.all, 'plans', lang, filter] as const,
  plansUtilization: (lang: string, params: PlansUtilizationParams) =>
    [...reportKeys.all, 'plans-utilization', lang, params] as const,
  users: (lang: string, filter: ReportFilterState) =>
    [...reportKeys.all, 'users', lang, filter] as const,
  usersTable: (lang: string, params: UsersReportTableParams) =>
    [...reportKeys.all, 'users-table', lang, params] as const,
  features: (lang: string, filter: ReportFilterState) =>
    [...reportKeys.all, 'features', lang, filter] as const,
  featuresTable: (lang: string, params: FeaturesReportTableParams) =>
    [...reportKeys.all, 'features-table', lang, params] as const,
  commercial: (lang: string, filter: ReportFilterState) =>
    [...reportKeys.all, 'commercial', lang, filter] as const,
  commercialTable: (lang: string, params: CommercialReportTableParams) =>
    [...reportKeys.all, 'commercial-table', lang, params] as const,
}

export function useReportsLanding(
  filter: ReportFilterState | string = 'Last30Days',
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.landing(lang, filter),
    queryFn: () => reportsApi.getLanding(filter),
    enabled,
  })
}

export function useTenantsReport(filter: ReportFilterState, enabled = true) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.tenants(lang, filter),
    queryFn: () => reportsApi.getTenantsReport(filter),
    enabled,
  })
}

export function useTenantsReportTable(
  params: TenantsReportTableParams,
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.tenantsTable(lang, params),
    queryFn: () => reportsApi.getTenantsTable(params),
    enabled,
  })
}

export function useSubscriptionsReport(filter: ReportFilterState, enabled = true) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.subscriptions(lang, filter),
    queryFn: () => reportsApi.getSubscriptionsReport(filter),
    enabled,
  })
}

export function useSubscriptionsReportTable(
  params: SubscriptionsReportTableParams,
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.subscriptionsTable(lang, params),
    queryFn: () => reportsApi.getSubscriptionsTable(params),
    enabled,
  })
}

export function usePlansReport(filter: ReportFilterState, enabled = true) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.plans(lang, filter),
    queryFn: () => reportsApi.getPlansReport(filter),
    enabled,
  })
}

export function usePlansUtilization(
  params: PlansUtilizationParams,
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.plansUtilization(lang, params),
    queryFn: () => reportsApi.getPlansUtilization(params),
    enabled,
  })
}

export function useUsersReport(filter: ReportFilterState, enabled = true) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.users(lang, filter),
    queryFn: () => reportsApi.getUsersReport(filter),
    enabled,
  })
}

export function useUsersReportTable(
  params: UsersReportTableParams,
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.usersTable(lang, params),
    queryFn: () => reportsApi.getUsersTable(params),
    enabled,
  })
}

export function useFeaturesReport(filter: ReportFilterState, enabled = true) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.features(lang, filter),
    queryFn: () => reportsApi.getFeaturesReport(filter),
    enabled,
  })
}

export function useFeaturesReportTable(
  params: FeaturesReportTableParams,
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.featuresTable(lang, params),
    queryFn: () => reportsApi.getFeaturesTable(params),
    enabled,
  })
}

export function useCommercialReport(filter: ReportFilterState, enabled = true) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.commercial(lang, filter),
    queryFn: () => reportsApi.getCommercialReport(filter),
    enabled,
  })
}

export function useCommercialReportTable(
  params: CommercialReportTableParams,
  enabled = true,
) {
  const lang = useUiLanguage()
  return useQuery({
    queryKey: reportKeys.commercialTable(lang, params),
    queryFn: () => reportsApi.getCommercialTable(params),
    enabled,
  })
}
