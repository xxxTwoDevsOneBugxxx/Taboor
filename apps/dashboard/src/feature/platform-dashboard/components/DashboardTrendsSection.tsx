import { BarChart3Icon, AlertTriangleIcon, BanIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'
import { ReportChartCard } from '#/feature/reports/components/ReportChartCard'
import type {
  DashboardTrendSeriesDto,
  DashboardWidgetEnvelope,
  PlatformDashboardTrendsDto,
} from '../platform-dashboard-types'

export interface DashboardTrendsSectionProps {
  trends: PlatformDashboardTrendsDto | undefined
  isLoading: boolean
  isError: boolean
}

function TrendWidgetSlot({
  title,
  envelope,
  dateRange,
  isSnapshot = false,
  localizePointLabel,
  testId,
}: {
  title: string
  envelope: DashboardWidgetEnvelope<DashboardTrendSeriesDto>
  dateRange?: { startDate: string; endDate: string }
  isSnapshot?: boolean
  localizePointLabel?: (key: string, label: string) => string
  testId: string
}) {
  const { t } = useTranslation('platformDashboard')
  const reasonText = envelope.reasonCode
    ? t(`reasons.${envelope.reasonCode}`, { defaultValue: envelope.reasonCode })
    : null

  if (envelope.state === 'Unavailable' || envelope.state === 'Error') {
    const StateIcon = envelope.state === 'Error' ? AlertTriangleIcon : BanIcon
    return (
      <Card
        data-testid={testId}
        data-state={envelope.state}
        className="flex h-full flex-col"
      >
        <CardHeader className="pb-2">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <CardTitle className="text-sm font-semibold">{title}</CardTitle>
            <Badge
              variant={envelope.state === 'Error' ? 'destructive' : 'secondary'}
              className="text-[10px]"
            >
              {envelope.state === 'Error'
                ? t('states.error')
                : t('states.unavailable')}
            </Badge>
          </div>
        </CardHeader>
        <CardContent className="flex flex-1 flex-col items-center justify-center gap-2 py-8 text-center min-h-[180px]">
          <div className="flex size-10 items-center justify-center rounded-full bg-muted text-muted-foreground">
            <StateIcon className="size-4" aria-hidden="true" />
          </div>
          {reasonText && (
            <p className="max-w-xs text-xs text-muted-foreground">
              {reasonText}
            </p>
          )}
        </CardContent>
      </Card>
    )
  }

  if (
    envelope.state === 'Empty' ||
    !envelope.data ||
    envelope.data.points.length === 0
  ) {
    return (
      <Card
        data-testid={testId}
        data-state={envelope.state}
        className="flex h-full flex-col"
      >
        <CardHeader className="pb-2">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <CardTitle className="text-sm font-semibold">{title}</CardTitle>
            <Badge variant="outline" className="text-[10px]">
              {t('states.empty')}
            </Badge>
          </div>
        </CardHeader>
        <CardContent className="flex flex-1 flex-col items-center justify-center gap-2 py-8 text-center min-h-[180px]">
          <div className="flex size-10 items-center justify-center rounded-full bg-muted text-muted-foreground">
            <BarChart3Icon className="size-4" aria-hidden="true" />
          </div>
          <p className="max-w-xs text-xs text-muted-foreground">
            {isSnapshot ? t('trends.emptySnapshot') : t('trends.empty')}
          </p>
          {!isSnapshot && dateRange && (
            <p className="text-[11px] text-muted-foreground/80 tabular-nums" dir="ltr">
              {t('trends.emptyRange', {
                start: dateRange.startDate,
                end: dateRange.endDate,
              })}
            </p>
          )}
        </CardContent>
      </Card>
    )
  }

  const series = envelope.data
  return (
    <div
      data-testid={testId}
      data-state={envelope.state}
      className="flex h-full flex-col gap-1.5"
    >
      {envelope.state === 'Stale' && (
        <div className="flex justify-end">
          <Badge
            variant="outline"
            className="border-amber-500/40 bg-amber-500/10 text-[10px] text-amber-700 dark:text-amber-400"
          >
            {t('states.stale')}
          </Badge>
        </div>
      )}
      <ReportChartCard
        chart={{
          key: series.key,
          title,
          chartType: series.chartType,
          points: series.points.map((p) => ({
            key: p.key,
            label: localizePointLabel ? localizePointLabel(p.key, p.label) : p.label,
            value: p.value,
          })),
          primarySeriesLabel: series.currency
            ? `${title} (${series.currency})`
            : title,
          note: series.currency ?? undefined,
        }}
      />
    </div>
  )
}

export function DashboardTrendsSection({
  trends,
  isLoading,
  isError,
}: DashboardTrendsSectionProps) {
  const { t, i18n } = useTranslation('platformDashboard')
  const formatDatePoint = (key: string, label: string) => {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(key)) return label
    const date = new Date(`${key}T00:00:00Z`)
    if (Number.isNaN(date.getTime())) return label
    return new Intl.DateTimeFormat(i18n.language, {
      day: 'numeric',
      month: 'short',
      timeZone: 'UTC',
    }).format(date)
  }

  if (isLoading) {
    return (
      <div className="grid min-w-0 grid-cols-1 gap-4 lg:grid-cols-3 [&>*]:min-w-0" aria-busy="true">
        {Array.from({ length: 3 }).map((_, idx) => (
          <Card key={idx}>
            <CardHeader className="pb-2">
              <Skeleton className="h-4 w-36" />
            </CardHeader>
            <CardContent className="pb-6">
              <Skeleton className="h-44 w-full" />
            </CardContent>
          </Card>
        ))}
      </div>
    )
  }

  if (isError) {
    return (
      <Card className="border-destructive/30">
        <CardHeader>
          <CardTitle className="text-base">{t('trends.title')}</CardTitle>
          <CardDescription>{t('reasons.SOURCE_ERROR')}</CardDescription>
        </CardHeader>
      </Card>
    )
  }

  if (
    !trends ||
    (!trends.tenantGrowth &&
      !trends.collectionsTrend &&
      !trends.subscriptionDistribution)
  ) {
    return null
  }

  return (
    <section
      aria-label={t('trends.title')}
      data-testid="dashboard-trends-section"
      className="space-y-3"
    >
      <div className="space-y-0.5 text-start">
        <h2 className="text-base font-semibold text-foreground">
          {t('trends.title')}
        </h2>
        <p className="text-xs text-muted-foreground">{t('trends.subtitle')}</p>
      </div>
      <div className="grid min-w-0 grid-cols-1 gap-4 lg:grid-cols-3 [&>*]:min-w-0">
        {trends.tenantGrowth && (
          <TrendWidgetSlot
            title={t('trends.tenantGrowth')}
            envelope={trends.tenantGrowth}
            dateRange={trends.dateRange}
            localizePointLabel={formatDatePoint}
            testId="trend-tenant-growth"
          />
        )}
        {trends.collectionsTrend && (
          <TrendWidgetSlot
            title={t('trends.collectionsTrend')}
            envelope={trends.collectionsTrend}
            dateRange={trends.dateRange}
            localizePointLabel={formatDatePoint}
            testId="trend-collections"
          />
        )}
        {trends.subscriptionDistribution && (
          <TrendWidgetSlot
            title={t('trends.subscriptionDistribution')}
            envelope={trends.subscriptionDistribution}
            isSnapshot
            localizePointLabel={(key, label) =>
              t(`trends.subscriptionStatus.${key}`, {
                defaultValue: t(`trends.subscriptionStatus.${label}`, {
                  defaultValue: label,
                }),
              })
            }
            testId="trend-subscription-distribution"
          />
        )}
      </div>
    </section>
  )
}
