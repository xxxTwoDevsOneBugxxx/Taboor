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
  usePlansReport,
  usePlansUtilization,
} from '#/feature/reports/hooks/use-reports'
import type { ReportFilterState } from '#/feature/reports/types/report-types'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/platform-reports/plans',
)({
  component: PlansReportPage,
})

export function PlansReportPage() {
  const { t, i18n } = useTranslation('reports')
  const isArabic = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')

  const { isLoading: isPermsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission('Platform.Reports.ViewPlans')
  const canExport = useHasPlatformPermission('Platform.Reports.Export')

  const [filter, setFilter] = useState<ReportFilterState>({
    preset: 'Last30Days',
    compare: false,
  })
  const [search, setSearch] = useState('')
  const debouncedSearch = useDebounce(search, 300)
  const [planIdFilter, setPlanIdFilter] = useState<string | undefined>()
  const [pageNumber, setPageNumber] = useState(1)
  const [exportOpen, setExportOpen] = useState(false)

  const reportQuery = usePlansReport(filter, canView)
  const tableQuery = usePlansUtilization(
    {
      ...filter,
      planId: planIdFilter,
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
      entityId: 'plans',
      resourceName: 'Plans Report',
    },
    'report-plans',
    { skipOnReload: true },
  )

  const handleDrillDown = (key?: string | null, value?: string | null) => {
    if (key === 'planId' && value) {
      setPageNumber(1)
      setPlanIdFilter((prev) => (prev === value ? undefined : value))
    }
  }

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
        title={t('plans.title')}
        description={t('plans.subtitle')}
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
        columns={5}
      />

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {(reportQuery.data?.charts ?? []).map((chart) => (
          <ReportChartCard
            key={chart.key}
            chart={chart}
            isLoading={reportQuery.isLoading}
            activeFilterKey={planIdFilter ? 'planId' : undefined}
            activeFilterValue={planIdFilter}
            onDrillDown={handleDrillDown}
            onClearDrillDown={() => setPlanIdFilter(undefined)}
          />
        ))}
      </div>

      <Card className="border-border/70">
        <CardHeader className="pb-3 flex flex-col sm:flex-row sm:items-center justify-between gap-3 space-y-0">
          <div className="flex items-center gap-2">
            <CardTitle className="text-base">{t('plans.tableTitle')}</CardTitle>
            {planIdFilter && (
              <Button
                type="button"
                variant="secondary"
                size="sm"
                onClick={() => setPlanIdFilter(undefined)}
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
                  <TableHead>{t('plans.columns.tenant')}</TableHead>
                  <TableHead>{t('plans.columns.plan')}</TableHead>
                  <TableHead>{t('plans.columns.status')}</TableHead>
                  <TableHead>{t('plans.columns.approaching')}</TableHead>
                  <TableHead>{t('plans.columns.exceeded')}</TableHead>
                  <TableHead>{t('plans.columns.topLimits')}</TableHead>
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
                    <TableRow key={row.tenantId}>
                      <TableCell className="font-medium">
                        {row.tenantName}
                      </TableCell>
                      <TableCell>{row.planName}</TableCell>
                      <TableCell>
                        <Badge variant="outline">{row.subscriptionStatus}</Badge>
                      </TableCell>
                      <TableCell className="tabular-nums">
                        {row.approachingCount > 0 ? (
                          <Badge variant="secondary">{row.approachingCount}</Badge>
                        ) : (
                          '0'
                        )}
                      </TableCell>
                      <TableCell className="tabular-nums">
                        {row.exceededCount > 0 ? (
                          <Badge variant="destructive">{row.exceededCount}</Badge>
                        ) : (
                          '0'
                        )}
                      </TableCell>
                      <TableCell>
                        <div className="flex flex-wrap gap-1">
                          {row.limits
                            .filter((l) => l.state !== 'Unavailable')
                            .slice(0, 3)
                            .map((lim) => (
                              <Badge
                                key={lim.limitKey}
                                variant="outline"
                                className="text-[10px] font-normal"
                              >
                                {lim.limitLabel}: {lim.used ?? 0}/
                                {lim.limit ?? '∞'}
                              </Badge>
                            ))}
                        </div>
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
        moduleKey="reports.plans"
        open={exportOpen}
        onOpenChange={setExportOpen}
        parameters={{
          preset: filter.preset,
          startDate: filter.startDate,
          endDate: filter.endDate,
          compare: filter.compare,
          search: debouncedSearch || undefined,
          filters: {
            planId: planIdFilter,
          },
        }}
      />
    </div>
  )
}
