import { useState } from 'react'
import { createFileRoute, Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { ArrowLeft, ArrowRight, Search, ShieldAlert } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Input } from '#/components/ui/input'
import { Button, buttonVariants } from '#/components/ui/button'
import { Badge } from '#/components/ui/badge'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { useDebounce } from '#/hooks/use-debounce'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { ReportPeriodToolbar } from '#/feature/reports/components/ReportPeriodToolbar'
import { ReportKpiGrid } from '#/feature/reports/components/ReportKpiGrid'
import { ReportChartCard } from '#/feature/reports/components/ReportChartCard'
import { ReportTablePagination } from '#/feature/reports/components/ReportTablePagination'
import {
  useSubscriptionsReport,
  useSubscriptionsReportTable,
} from '#/feature/reports/hooks/use-reports'
import type { ReportFilterState } from '#/feature/reports/types/report-types'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/platform-reports/subscriptions',
)({
  component: SubscriptionsReportPage,
})

export function SubscriptionsReportPage() {
  const { t, i18n } = useTranslation('reports')
  const isArabic = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
  const locale = isArabic ? 'ar-EG' : 'en-US'

  const { isLoading: isPermsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission(
    'Platform.Reports.ViewSubscriptions',
  )
  const canExport = useHasPlatformPermission('Platform.Reports.Export')

  const [filter, setFilter] = useState<ReportFilterState>({
    preset: 'Last30Days',
    compare: false,
  })
  const [search, setSearch] = useState('')
  const debouncedSearch = useDebounce(search, 300)
  const [statusFilter, setStatusFilter] = useState<string | undefined>()
  const [billingCycleFilter, setBillingCycleFilter] = useState<
    string | undefined
  >()
  const [planIdFilter, setPlanIdFilter] = useState<string | undefined>()
  const [expiringSoonDays, setExpiringSoonDays] = useState<number | undefined>()
  const [pageNumber, setPageNumber] = useState(1)
  const [exportOpen, setExportOpen] = useState(false)

  const reportQuery = useSubscriptionsReport(filter, canView)
  const tableQuery = useSubscriptionsReportTable(
    {
      ...filter,
      status: statusFilter,
      billingCycle: billingCycleFilter,
      planId: planIdFilter,
      expiringSoonDays,
      search: debouncedSearch || undefined,
      pageNumber,
      pageSize: 10,
    },
    canView,
  )

  useIntentionalViewTracking(
    canView && !isPermsLoading,
    {
      moduleKey: 'reports',
      entityType: 'PlatformReport',
      entityId: 'subscriptions',
      resourceName: 'Subscriptions Report',
    },
    'report-subscriptions',
    { skipOnReload: true },
  )

  const handleDrillDown = (key?: string | null, value?: string | null) => {
    if (!key || !value) return
    setPageNumber(1)
    if (key === 'status') {
      setStatusFilter((prev) => (prev === value ? undefined : value))
    } else if (key === 'billingCycle') {
      setBillingCycleFilter((prev) => (prev === value ? undefined : value))
    } else if (key === 'planId') {
      setPlanIdFilter((prev) => (prev === value ? undefined : value))
    } else if (key === 'expiringSoonDays') {
      const parsed = Number(value)
      setExpiringSoonDays((prev) => (prev === parsed ? undefined : parsed))
    }
  }

  const clearDrillDown = () => {
    setStatusFilter(undefined)
    setBillingCycleFilter(undefined)
    setPlanIdFilter(undefined)
    setExpiringSoonDays(undefined)
    setPageNumber(1)
  }

  const activeFilterKey = statusFilter
    ? 'status'
    : billingCycleFilter
      ? 'billingCycle'
      : planIdFilter
        ? 'planId'
        : expiringSoonDays
          ? 'expiringSoonDays'
          : undefined
  const activeFilterValue =
    statusFilter ||
    billingCycleFilter ||
    planIdFilter ||
    (expiringSoonDays ? String(expiringSoonDays) : undefined)

  if (!isPermsLoading && !canView) {
    return (
      <div className="flex flex-col items-center justify-center py-20 text-center space-y-3">
        <ShieldAlert className="h-10 w-10 text-destructive" />
        <h2 className="text-lg font-semibold">{t('states.unauthorizedTitle')}</h2>
        <p className="text-sm text-muted-foreground">
          {t('states.unauthorizedDescription')}
        </p>
      </div>
    )
  }

  const BackArrow = isArabic ? ArrowRight : ArrowLeft

  return (
    <div className="space-y-6 p-4 md:p-6">
      <PageHeader
        title={t('subscriptions.title')}
        description={t('subscriptions.subtitle')}
        actions={
          <Link
            to="/platform-reports"
            className={buttonVariants({ variant: 'outline', size: 'sm', className: 'h-8 gap-1.5' })}
          >
            <BackArrow className="h-3.5 w-3.5" />
            {t('actions.backToReports')}
          </Link>
        }
      />

      <ReportPeriodToolbar
        filter={filter}
        onChange={(next) => {
          setFilter(next)
          setPageNumber(1)
        }}
        period={reportQuery.data?.period}
        canExport={canExport}
        onExportClick={() => setExportOpen(true)}
      />

      <ReportKpiGrid
        kpis={reportQuery.data?.kpis}
        isLoading={reportQuery.isLoading}
        columns={6}
      />

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {(reportQuery.data?.charts ?? []).map((chart) => (
          <ReportChartCard
            key={chart.key}
            chart={chart}
            isLoading={reportQuery.isLoading}
            activeFilterKey={activeFilterKey}
            activeFilterValue={activeFilterValue}
            onDrillDown={handleDrillDown}
            onClearDrillDown={clearDrillDown}
          />
        ))}
      </div>

      <Card className="border-border/70">
        <CardHeader className="pb-3 flex flex-col sm:flex-row sm:items-center justify-between gap-3 space-y-0">
          <div className="flex items-center gap-2">
            <CardTitle className="text-base">
              {t('subscriptions.tableTitle')}
            </CardTitle>
            {activeFilterValue && (
              <Button
                type="button"
                variant="secondary"
                size="sm"
                onClick={clearDrillDown}
                className="h-7 text-xs"
              >
                {t('actions.clearFilter')}
              </Button>
            )}
          </div>
          <div className="relative w-full sm:w-64">
            <Search className="pointer-events-none absolute start-2.5 top-2.5 h-4 w-4 text-muted-foreground" />
            <Input
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                setPageNumber(1)
              }}
              placeholder={t('table.searchPlaceholder')}
              className="ps-8 h-9 text-sm"
            />
          </div>
        </CardHeader>
        <CardContent className="p-0">
          <div className="overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('subscriptions.columns.tenant')}</TableHead>
                  <TableHead>{t('subscriptions.columns.plan')}</TableHead>
                  <TableHead>{t('subscriptions.columns.cycle')}</TableHead>
                  <TableHead>{t('subscriptions.columns.status')}</TableHead>
                  <TableHead>{t('subscriptions.columns.agreedPrice')}</TableHead>
                  <TableHead>{t('subscriptions.columns.endDate')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {tableQuery.isLoading ? (
                  <TableRow>
                    <TableCell colSpan={6} className="h-24 text-center text-sm text-muted-foreground">
                      {t('states.loading')}
                    </TableCell>
                  </TableRow>
                ) : !tableQuery.data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={6} className="h-24 text-center text-sm text-muted-foreground">
                      {t('states.empty')}
                    </TableCell>
                  </TableRow>
                ) : (
                  tableQuery.data.items.map((row) => (
                    <TableRow key={row.id}>
                      <TableCell className="font-medium">
                        {row.tenantName}
                      </TableCell>
                      <TableCell>{row.planName}</TableCell>
                      <TableCell>{row.billingCycleLabel}</TableCell>
                      <TableCell>
                        <div className="flex items-center gap-1.5">
                          <Badge variant="outline">{row.statusLabel}</Badge>
                          {row.cancelAtPeriodEnd && (
                            <Badge variant="secondary" className="text-[10px]">
                              {t('subscriptions.scheduledCancel')}
                            </Badge>
                          )}
                        </div>
                      </TableCell>
                      <TableCell className="font-mono tabular-nums">
                        {new Intl.NumberFormat(locale, {
                          minimumFractionDigits: 2,
                          maximumFractionDigits: 2,
                        }).format(row.agreedPrice)}{' '}
                        {row.currency}
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {new Intl.DateTimeFormat(locale, {
                          dateStyle: 'medium',
                        }).format(new Date(row.endDate))}
                      </TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </div>
          {tableQuery.data && (
            <ReportTablePagination
              pageNumber={tableQuery.data.pageNumber}
              totalPages={tableQuery.data.totalPages}
              totalCount={tableQuery.data.totalCount}
              onPageChange={setPageNumber}
            />
          )}
        </CardContent>
      </Card>

      <ExportDialog
        moduleKey="reports.subscriptions"
        open={exportOpen}
        onOpenChange={setExportOpen}
        parameters={{
          preset: filter.preset,
          startDate: filter.startDate,
          endDate: filter.endDate,
          compare: filter.compare,
          search: debouncedSearch || undefined,
          filters: {
            status: statusFilter,
            billingCycle: billingCycleFilter,
            planId: planIdFilter,
            expiringSoonDays: expiringSoonDays
              ? String(expiringSoonDays)
              : undefined,
          },
        }}
      />
    </div>
  )
}
