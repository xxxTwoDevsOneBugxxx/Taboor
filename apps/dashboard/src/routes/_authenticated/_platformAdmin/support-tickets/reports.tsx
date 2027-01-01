import { useState } from 'react'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { DownloadIcon, ShieldAlert } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { ReportPeriodToolbar } from '#/feature/reports/components/ReportPeriodToolbar'
import type { ReportFilterState } from '#/feature/reports/types/report-types'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { SupportAnalyticsCharts } from '#/feature/support/components/reports/SupportAnalyticsCharts'
import type { DrillDownFilter } from '#/feature/support/components/reports/SupportAnalyticsCharts'
import { SupportAnalyticsKpiRow } from '#/feature/support/components/reports/SupportAnalyticsKpiRow'
import { SupportAnalyticsPerformance } from '#/feature/support/components/reports/SupportAnalyticsPerformance'
import { useSupportReports } from '#/feature/support/hooks/use-support'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/support-tickets/reports',
)({
  component: SupportReportsPage,
})

export function SupportReportsPage() {
  const { t } = useTranslation('support')
  const navigate = useNavigate()
  const { isLoading: permsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission('Platform.Support.ViewReports')
  const canExport = useHasPlatformPermission('Platform.Support.Export')

  const [periodFilter, setPeriodFilter] = useState<ReportFilterState>({
    preset: 'Last30Days',
    compare: true,
  })
  const [exportOpen, setExportOpen] = useState(false)

  const { data, isLoading } = useSupportReports(
    {
      preset: periodFilter.preset,
      startDate: periodFilter.startDate,
      endDate: periodFilter.endDate,
    },
    canView,
  )

  if (!permsLoading && !canView) {
    return (
      <Card>
        <CardContent className="flex flex-col items-center gap-3 py-12 text-center">
          <ShieldAlert className="text-muted-foreground size-10" />
          <p className="text-sm font-medium">{t('reports.title')}</p>
        </CardContent>
      </Card>
    )
  }

  const handleDrillDown = (drill: DrillDownFilter) => {
    try {
      window.localStorage.setItem('taboor.support.viewMode', 'table')
    } catch {
      // ignore storage errors
    }
    void navigate({
      to: '/support-tickets',
      search: drill as never,
    })
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title={t('reports.title')}
        description={t('reports.description')}
        actions={
          canExport ? (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => setExportOpen(true)}
            >
              <DownloadIcon className="me-1.5 size-4" />
              {t('actions.export')}
            </Button>
          ) : null
        }
      />

      <ReportPeriodToolbar
        filter={periodFilter}
        onChange={setPeriodFilter}
        period={
          data
            ? {
                preset: periodFilter.preset,
                startDateCairo: data.periodStartUtc?.slice(0, 10) ?? null,
                endDateCairo:
                  data.periodEndUtc?.slice(0, 10) ??
                  new Date().toISOString().slice(0, 10),
                canCompare: data.canCompare ?? periodFilter.preset !== 'AllTime',
                compareEnabled: Boolean(periodFilter.compare),
                granularity: 'Daily',
                timeZoneId: data.timeZoneId ?? 'Africa/Cairo',
              }
            : undefined
        }
      />

      <SupportAnalyticsKpiRow
        data={data}
        isLoading={isLoading}
        compareEnabled={Boolean(periodFilter.compare)}
      />

      <SupportAnalyticsCharts
        data={data}
        isLoading={isLoading}
        onDrillDown={handleDrillDown}
      />

      <SupportAnalyticsPerformance
        data={data}
        isLoading={isLoading}
        onDrillDown={handleDrillDown}
      />

      <ExportDialog
        moduleKey="reports.support"
        parameters={{
          preset: periodFilter.preset,
          startDate: periodFilter.startDate,
          endDate: periodFilter.endDate,
          filters: {
            compare: String(Boolean(periodFilter.compare)),
          },
        }}
        open={exportOpen}
        onOpenChange={setExportOpen}
      />
    </div>
  )
}
