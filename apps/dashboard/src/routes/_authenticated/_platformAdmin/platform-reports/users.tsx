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
  useUsersReport,
  useUsersReportTable,
} from '#/feature/reports/hooks/use-reports'
import type { ReportFilterState } from '#/feature/reports/types/report-types'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/platform-reports/users',
)({
  component: UsersReportPage,
})

export function UsersReportPage() {
  const { t, i18n } = useTranslation('reports')
  const isArabic = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
  const locale = isArabic ? 'ar-EG' : 'en-US'

  const { isLoading: isPermsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission('Platform.Reports.ViewUsers')
  const canExport = useHasPlatformPermission('Platform.Reports.Export')

  const [filter, setFilter] = useState<ReportFilterState>({
    preset: 'Last30Days',
    compare: false,
  })
  const [search, setSearch] = useState('')
  const debouncedSearch = useDebounce(search, 300)
  const [accountStatusFilter, setAccountStatusFilter] = useState<
    string | undefined
  >()
  const [roleNameFilter, setRoleNameFilter] = useState<string | undefined>()
  const [pageNumber, setPageNumber] = useState(1)
  const [exportOpen, setExportOpen] = useState(false)

  const reportQuery = useUsersReport(filter, canView)
  const tableQuery = useUsersReportTable(
    {
      ...filter,
      accountStatus: accountStatusFilter,
      roleName: roleNameFilter,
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
      entityId: 'users',
      resourceName: 'Users Report',
    },
    'report-users',
    { skipOnReload: true },
  )

  const handleDrillDown = (key?: string | null, value?: string | null) => {
    if (!key || !value) return
    setPageNumber(1)
    if (key === 'accountStatus') {
      setAccountStatusFilter((prev) => (prev === value ? undefined : value))
    } else if (key === 'roleName') {
      setRoleNameFilter((prev) => (prev === value ? undefined : value))
    }
  }

  const clearDrillDown = () => {
    setAccountStatusFilter(undefined)
    setRoleNameFilter(undefined)
    setPageNumber(1)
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
        title={t('users.title')}
        description={t('users.subtitle')}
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

      {!!reportQuery.data?.engagementKpis?.length && (
        <div className="space-y-2">
          <h3 className="text-sm font-semibold text-foreground">
            {t('users.engagementSection')}
          </h3>
          <ReportKpiGrid
            kpis={reportQuery.data.engagementKpis}
            isLoading={reportQuery.isLoading}
            columns={4}
          />
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {(reportQuery.data?.charts ?? []).map((chart) => (
          <ReportChartCard
            key={chart.key}
            chart={chart}
            isLoading={reportQuery.isLoading}
            activeFilterKey={
              accountStatusFilter
                ? 'accountStatus'
                : roleNameFilter
                  ? 'roleName'
                  : undefined
            }
            activeFilterValue={accountStatusFilter || roleNameFilter}
            onDrillDown={handleDrillDown}
            onClearDrillDown={clearDrillDown}
          />
        ))}
      </div>

      <Card className="border-border/70">
        <CardHeader className="pb-3 flex flex-col sm:flex-row sm:items-center justify-between gap-3 space-y-0">
          <div className="flex items-center gap-2">
            <CardTitle className="text-base">{t('users.tableTitle')}</CardTitle>
            {(accountStatusFilter || roleNameFilter) && (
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
                  <TableHead>{t('users.columns.name')}</TableHead>
                  <TableHead>{t('users.columns.email')}</TableHead>
                  <TableHead>{t('users.columns.status')}</TableHead>
                  <TableHead>{t('users.columns.roles')}</TableHead>
                  <TableHead>{t('users.columns.tenants')}</TableHead>
                  <TableHead>{t('users.columns.lastLogin')}</TableHead>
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
                        {row.fullName}
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {row.email ?? '—'}
                      </TableCell>
                      <TableCell>
                        <Badge variant="outline">{row.accountStatusLabel}</Badge>
                      </TableCell>
                      <TableCell>
                        <div className="flex flex-wrap gap-1">
                          {row.roles.map((r) => (
                            <Badge
                              key={r}
                              variant="secondary"
                              className="text-[10px]"
                            >
                              {r}
                            </Badge>
                          ))}
                        </div>
                      </TableCell>
                      <TableCell className="tabular-nums">
                        {row.tenantsCount}
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {row.lastLoginAt
                          ? new Intl.DateTimeFormat(locale, {
                              dateStyle: 'medium',
                              timeStyle: 'short',
                            }).format(new Date(row.lastLoginAt))
                          : '—'}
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
        moduleKey="reports.users"
        open={exportOpen}
        onOpenChange={setExportOpen}
        parameters={{
          preset: filter.preset,
          startDate: filter.startDate,
          endDate: filter.endDate,
          compare: filter.compare,
          search: debouncedSearch || undefined,
          filters: {
            status: accountStatusFilter,
            roleName: roleNameFilter,
          },
        }}
      />
    </div>
  )
}
