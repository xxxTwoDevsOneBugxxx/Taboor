import { useState } from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Calendar, ShieldAlert } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Card, CardContent } from '#/components/ui/card'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Skeleton } from '#/components/ui/skeleton'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { ReportOverviewCard } from '#/feature/reports/components/ReportOverviewCard'
import { useReportsLanding } from '#/feature/reports/hooks/use-reports'
import type {
  ReportFilterState,
  ReportPreset,
} from '#/feature/reports/types/report-types'
import { cn } from '#/lib/utils'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/platform-reports/',
)({
  component: PlatformReportsLandingPage,
})

const LANDING_PRESETS: ReportPreset[] = [
  'Today',
  'Last7Days',
  'Last30Days',
  'Last90Days',
  'ThisYear',
  'AllTime',
  'Custom',
]

export function PlatformReportsLandingPage() {
  const { t, i18n } = useTranslation('reports')
  const isArabic = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
  const [filter, setFilter] = useState<ReportFilterState>({
    preset: 'Last30Days',
    compare: true,
  })

  const { isLoading: isPermsLoading } = useMyPlatformPermissions()
  const canViewAny = useHasPlatformPermission('Platform.Reports.View')

  const isInvalidCustomRange =
    filter.preset === 'Custom' &&
    Boolean(filter.startDate && filter.endDate && filter.startDate > filter.endDate)

  const { data, isLoading, isError, refetch } = useReportsLanding(
    filter,
    canViewAny && !isInvalidCustomRange,
  )

  useIntentionalViewTracking(
    canViewAny && !isPermsLoading,
    {
      moduleKey: 'reports',
      entityType: 'PlatformReport',
      entityId: 'landing',
      resourceName: 'Platform Reports',
    },
    'reports-landing',
    { skipOnReload: true },
  )

  const canComparePeriod = filter.preset !== 'AllTime'

  const handlePresetChange = (preset: ReportPreset) => {
    const today = new Date().toISOString().slice(0, 10)
    const thirtyDaysAgo = new Date(Date.now() - 29 * 86400000)
      .toISOString()
      .slice(0, 10)
    setFilter((prev) => ({
      ...prev,
      preset,
      startDate: preset === 'Custom' ? (prev.startDate ?? thirtyDaysAgo) : undefined,
      endDate: preset === 'Custom' ? (prev.endDate ?? today) : undefined,
      compare: preset === 'AllTime' ? false : prev.compare,
    }))
  }

  if (isPermsLoading) {
    return (
      <div className="@container/landing space-y-6 px-6 py-6 lg:px-8">
        <Skeleton className="h-10 w-64" />
        <Skeleton className="h-14 w-full rounded-[15px]" />
        <div className="grid grid-cols-1 gap-5 @[720px]/landing:grid-cols-2 @[1120px]/landing:grid-cols-3">
          {Array.from({ length: 6 }).map((_, i) => (
            <Skeleton key={i} className="h-[360px] rounded-[15px]" />
          ))}
        </div>
      </div>
    )
  }

  if (!canViewAny) {
    return (
      <div className="flex flex-col items-center justify-center space-y-3 py-20 text-center">
        <ShieldAlert className="h-10 w-10 text-destructive" />
        <h2 className="text-lg font-semibold">{t('states.unauthorizedTitle')}</h2>
        <p className="max-w-md text-sm text-muted-foreground">
          {t('states.unauthorizedDescription')}
        </p>
      </div>
    )
  }

  return (
    <div className="@container/landing space-y-6 px-6 py-6 lg:px-8">
      <PageHeader
        title={t('landing.title')}
        description={t('landing.subtitle')}
      />

      {/* Period Filter Toolbar */}
      <div className="flex flex-col gap-3 rounded-[15px] border border-border/80 bg-card px-4 py-3 shadow-xs lg:flex-row lg:items-center lg:justify-between">
        <div className="flex flex-wrap items-center gap-2">
          {LANDING_PRESETS.map((p) => {
            const isSelected = filter.preset === p
            return (
              <Button
                key={p}
                type="button"
                size="sm"
                variant={isSelected ? 'default' : 'outline'}
                onClick={() => handlePresetChange(p)}
                className={cn(
                  'h-9 rounded-lg px-3.5 text-[13px] font-medium',
                  isSelected
                    ? 'shadow-xs'
                    : 'border-border/80 bg-background/80 text-foreground/85 hover:bg-muted/60 hover:text-foreground',
                )}
              >
                {p === 'Custom' && (
                  <Calendar className="h-4 w-4" aria-hidden="true" />
                )}
                {t(`periods.${p}`)}
              </Button>
            )
          })}
        </div>

        <div className="flex flex-wrap items-center gap-3.5">
          {filter.preset === 'Custom' && (
            <div className="flex flex-wrap items-center gap-2">
              <Input
                type="date"
                aria-label={t('periods.startDate')}
                value={filter.startDate ?? ''}
                onChange={(e) =>
                  setFilter((prev) => ({ ...prev, startDate: e.target.value }))
                }
                className="h-9 w-[148px] text-[13px]"
              />
              <span className="text-xs text-foreground/60">–</span>
              <Input
                type="date"
                aria-label={t('periods.endDate')}
                value={filter.endDate ?? ''}
                onChange={(e) =>
                  setFilter((prev) => ({ ...prev, endDate: e.target.value }))
                }
                className="h-9 w-[148px] text-[13px]"
              />
            </div>
          )}

          <div className="flex items-center gap-2.5">
            <button
              type="button"
              role="switch"
              id="landing-compare-switch"
              aria-checked={Boolean(filter.compare && canComparePeriod)}
              aria-label={t('periods.compare')}
              disabled={!canComparePeriod}
              onClick={() =>
                setFilter((prev) => ({ ...prev, compare: !prev.compare }))
              }
              className={cn(
                'relative inline-flex h-6 w-11 shrink-0 cursor-pointer items-center rounded-full border border-transparent transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50 motion-reduce:transition-none',
                filter.compare && canComparePeriod
                  ? 'bg-primary'
                  : 'bg-muted-foreground/30',
              )}
            >
              <span
                className={cn(
                  'pointer-events-none block h-5 w-5 rounded-full bg-background shadow-sm transition-transform motion-reduce:transition-none',
                  filter.compare && canComparePeriod
                    ? isArabic
                      ? '-translate-x-5'
                      : 'translate-x-5'
                    : 'translate-x-0.5 rtl:-translate-x-0.5',
                )}
              />
            </button>
            <label
              htmlFor="landing-compare-switch"
              className={cn(
                'cursor-pointer select-none text-[13px] font-medium text-foreground/85',
                !canComparePeriod && 'cursor-not-allowed opacity-50',
              )}
            >
              {t('periods.compare')}
            </label>
          </div>
        </div>
      </div>

      {isInvalidCustomRange && (
        <div
          role="alert"
          className="rounded-lg border border-destructive/40 bg-destructive/10 px-4 py-2.5 text-[13px] text-destructive"
        >
          {t('periods.invalidRange')}
        </div>
      )}

      {isError && (
        <Card className="border-destructive/40 bg-destructive/5">
          <CardContent className="flex items-center justify-between p-4 text-sm">
            <span>{t('states.errorLoading')}</span>
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {t('actions.retry')}
            </Button>
          </CardContent>
        </Card>
      )}

      {isLoading ? (
        <div className="grid grid-cols-1 gap-5 @[720px]/landing:grid-cols-2 @[1120px]/landing:grid-cols-3">
          {Array.from({ length: 6 }).map((_, i) => (
            <Card key={i} className="flex h-full flex-col rounded-[15px]">
              <CardContent className="space-y-5 p-6">
                <div className="flex items-start gap-3.5">
                  <Skeleton className="h-11 w-11 rounded-xl" />
                  <div className="flex-1 space-y-2">
                    <Skeleton className="h-5 w-40" />
                    <Skeleton className="h-4 w-full" />
                  </div>
                </div>
                <Skeleton className="h-10 w-32" />
                <Skeleton className="h-[78px] w-full" />
                <div className="grid grid-cols-3 gap-3">
                  <Skeleton className="h-11 w-full" />
                  <Skeleton className="h-11 w-full" />
                  <Skeleton className="h-11 w-full" />
                </div>
                <div className="flex justify-end pt-2">
                  <Skeleton className="h-10 w-36" />
                </div>
              </CardContent>
            </Card>
          ))}
        </div>
      ) : !data?.cards.length ? (
        <Card className="rounded-[15px]">
          <CardContent className="py-16 text-center text-sm text-muted-foreground">
            {t('states.noAuthorizedReports')}
          </CardContent>
        </Card>
      ) : (
        <div className="grid grid-cols-1 gap-5 @[720px]/landing:grid-cols-2 @[1120px]/landing:grid-cols-3">
          {data.cards.map((card) => (
            <ReportOverviewCard
              key={card.key}
              card={card}
              compareEnabled={Boolean(filter.compare)}
              canComparePeriod={canComparePeriod}
              isArabic={isArabic}
            />
          ))}
        </div>
      )}
    </div>
  )
}
