import {
  CheckCircle2Icon,
  ClockIcon,
  FolderOpenIcon,
  InfoIcon,
  ShieldCheckIcon,
  StarIcon,
  TicketIcon,
  TrendingDownIcon,
  TrendingUpIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Card, CardContent } from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import { cn } from '#/lib/utils'
import type { SupportReportDto } from '../../types/support-types'

export function formatDurationMinutes(
  minutes: number | null | undefined,
  t: (k: string, opts?: Record<string, unknown>) => string,
): string {
  if (minutes === null || minutes === undefined || Number.isNaN(minutes)) {
    return '—'
  }
  if (minutes < 1) {
    return t('reports.secShort', { count: Math.max(1, Math.round(minutes * 60)) })
  }
  const rounded = Math.round(minutes)
  if (rounded < 60) {
    return t('reports.minShort', { count: rounded })
  }
  const hours = Math.floor(rounded / 60)
  const mins = rounded % 60
  if (mins === 0) {
    return t('reports.hrShort', { hours })
  }
  return t('reports.hrMinShort', { hours, minutes: mins })
}

function DeltaIndicator({
  current,
  previous,
  higherIsBetter = true,
  isPercentPoint = false,
  suffix = '',
  locale,
  vsLabel,
}: {
  current: number | null | undefined
  previous: number | null | undefined
  higherIsBetter?: boolean
  isPercentPoint?: boolean
  suffix?: string
  locale: string
  vsLabel: string
}) {
  if (
    current === null ||
    current === undefined ||
    previous === null ||
    previous === undefined
  ) {
    return null
  }
  if (previous === 0 && current === 0) {
    return (
      <span className="text-[12px] text-muted-foreground">0% {vsLabel}</span>
    )
  }

  const diff = isPercentPoint
    ? Number((current - previous).toFixed(1))
    : previous > 0
      ? Math.round(((current - previous) / previous) * 100)
      : null

  if (diff === null) return null

  const isBeneficial = higherIsBetter ? diff > 0 : diff < 0
  const isNeutral = diff === 0
  const sign = diff > 0 ? '+' : ''
  const formatted = `${sign}${new Intl.NumberFormat(locale).format(diff)}${isPercentPoint ? suffix : '%'}`

  return (
    <span
      className={cn(
        'inline-flex items-center gap-1 text-[12.5px] font-medium tabular-nums',
        isNeutral
          ? 'text-muted-foreground'
          : isBeneficial
            ? 'text-emerald-700 dark:text-emerald-400'
            : 'text-rose-600 dark:text-rose-400',
      )}
    >
      {!isNeutral &&
        (diff > 0 ? (
          <TrendingUpIcon className="size-3.5" />
        ) : (
          <TrendingDownIcon className="size-3.5" />
        ))}
      <span dir="ltr">{formatted}</span>
      <span className="text-muted-foreground font-normal">{vsLabel}</span>
    </span>
  )
}

interface SupportAnalyticsKpiRowProps {
  data?: SupportReportDto
  isLoading: boolean
  compareEnabled: boolean
}

export function SupportAnalyticsKpiRow({
  data,
  isLoading,
  compareEnabled,
}: SupportAnalyticsKpiRowProps) {
  const { t, i18n } = useTranslation('support')
  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'
  const fmt = (n: number) => new Intl.NumberFormat(locale).format(n)

  if (isLoading || !data) {
    return (
      <div className="@container/kpi">
        <div className="grid grid-cols-1 gap-3.5 @[480px]/kpi:grid-cols-2 @[960px]/kpi:grid-cols-3 @[1500px]/kpi:grid-cols-6">
          {Array.from({ length: 6 }).map((_, idx) => (
            <Card key={idx} className="border-border/70">
              <CardContent className="space-y-2.5 p-5">
                <Skeleton className="h-4 w-28" />
                <Skeleton className="h-9 w-20" />
                <Skeleton className="h-3.5 w-24" />
              </CardContent>
            </Card>
          ))}
        </div>
      </div>
    )
  }

  const slaValue = data.slaCompliancePercent
  const vsLabel = t('reports.vsPrevious')
  const showDelta = Boolean(compareEnabled && data.canCompare)

  return (
    <TooltipProvider>
      <div className="@container/kpi">
        <div className="grid grid-cols-1 gap-3.5 @[480px]/kpi:grid-cols-2 @[960px]/kpi:grid-cols-3 @[1500px]/kpi:grid-cols-6">
          {/* 1. Total Tickets */}
          <Card className="border-border/80 bg-card shadow-2xs">
            <CardContent className="flex h-full flex-col justify-between gap-2.5 p-5">
              <div className="flex items-center justify-between gap-2">
                <span className="text-sm font-medium text-muted-foreground">
                  {t('reports.totalTickets')}
                </span>
                <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
                  <TicketIcon className="size-4.5" />
                </span>
              </div>
              <div className="text-[30px] leading-tight font-bold tracking-tight tabular-nums text-foreground">
                {fmt(data.totalTickets)}
              </div>
              <div className="min-h-[18px]">
                {showDelta ? (
                  <DeltaIndicator
                    current={data.totalTickets}
                    previous={data.previousTotalTickets}
                    higherIsBetter
                    locale={locale}
                    vsLabel={vsLabel}
                  />
                ) : (
                  <span className="text-[12.5px] text-muted-foreground">
                    {t('reports.periodCohort')}
                  </span>
                )}
              </div>
            </CardContent>
          </Card>

          {/* 2. Open Tickets (Current Snapshot) */}
          <Card className="border-border/80 bg-card shadow-2xs">
            <CardContent className="flex h-full flex-col justify-between gap-2.5 p-5">
              <div className="flex items-center justify-between gap-2">
                <span className="text-sm font-medium text-muted-foreground">
                  {t('reports.openTickets')}
                </span>
                <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-sky-500/10 text-sky-700 dark:text-sky-400">
                  <FolderOpenIcon className="size-4.5" />
                </span>
              </div>
              <div className="text-[30px] leading-tight font-bold tracking-tight tabular-nums text-foreground">
                {fmt(data.openTickets)}
              </div>
              <div className="text-[12.5px] text-muted-foreground">
                {t('reports.currentSnapshot')}
              </div>
            </CardContent>
          </Card>

          {/* 3. Resolution Rate */}
          <Card className="border-border/80 bg-card shadow-2xs">
            <CardContent className="flex h-full flex-col justify-between gap-2.5 p-5">
              <div className="flex items-center justify-between gap-2">
                <span className="flex items-center gap-1 text-sm font-medium text-muted-foreground">
                  {t('reports.resolutionRate')}
                  <Tooltip>
                    <TooltipTrigger
                      type="button"
                      aria-label={t('reports.resolutionRuleNote')}
                      className="text-muted-foreground/70 hover:text-foreground"
                    >
                      <InfoIcon className="size-3.5" />
                    </TooltipTrigger>
                    <TooltipContent className="max-w-xs text-xs">
                      {t('reports.resolutionRuleNote')}
                    </TooltipContent>
                  </Tooltip>
                </span>
                <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-emerald-500/10 text-emerald-700 dark:text-emerald-400">
                  <CheckCircle2Icon className="size-4.5" />
                </span>
              </div>
              <div className="text-[30px] leading-tight font-bold tracking-tight tabular-nums text-foreground">
                {data.resolutionRatePercent !== null
                  ? `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(data.resolutionRatePercent)}%`
                  : '—'}
              </div>
              <div className="min-h-[18px]">
                {showDelta ? (
                  <DeltaIndicator
                    current={data.resolutionRatePercent}
                    previous={data.previousResolutionRatePercent}
                    higherIsBetter
                    isPercentPoint
                    suffix="%"
                    locale={locale}
                    vsLabel={vsLabel}
                  />
                ) : (
                  <span className="text-[12.5px] text-muted-foreground">
                    {fmt(data.resolvedTickets ?? 0)} {t('reports.resolved')}
                  </span>
                )}
              </div>
            </CardContent>
          </Card>

          {/* 4. SLA Compliance */}
          <Card className="border-border/80 bg-card shadow-2xs">
            <CardContent className="flex h-full flex-col justify-between gap-2 p-5">
              <div className="flex items-center justify-between gap-2">
                <span className="flex items-center gap-1 text-sm font-medium text-muted-foreground">
                  {t('reports.slaCompliance')}
                  <Tooltip>
                    <TooltipTrigger
                      type="button"
                      aria-label={t('reports.slaRuleNote')}
                      className="text-muted-foreground/70 hover:text-foreground"
                    >
                      <InfoIcon className="size-3.5" />
                    </TooltipTrigger>
                    <TooltipContent className="max-w-xs text-xs">
                      {t('reports.slaRuleNote')}
                    </TooltipContent>
                  </Tooltip>
                </span>
                <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-emerald-500/10 text-emerald-700 dark:text-emerald-400">
                  <ShieldCheckIcon className="size-4.5" />
                </span>
              </div>
              <div className="text-[30px] leading-tight font-bold tracking-tight tabular-nums text-foreground">
                {slaValue !== null
                  ? `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(slaValue)}%`
                  : '—'}
              </div>
              <div className="space-y-1.5">
                {slaValue !== null && (
                  <div className="bg-muted h-1.5 w-full overflow-hidden rounded-full">
                    <div
                      className={cn(
                        'h-full rounded-full transition-all',
                        slaValue >= 90
                          ? 'bg-emerald-600'
                          : slaValue >= 75
                            ? 'bg-amber-500'
                            : 'bg-rose-500',
                      )}
                      style={{ width: `${Math.min(100, Math.max(0, slaValue))}%` }}
                    />
                  </div>
                )}
                {showDelta ? (
                  <DeltaIndicator
                    current={slaValue}
                    previous={data.previousSlaCompliancePercent}
                    higherIsBetter
                    isPercentPoint
                    suffix="%"
                    locale={locale}
                    vsLabel={vsLabel}
                  />
                ) : (
                  <span className="block text-[12.5px] text-muted-foreground">
                    {slaValue === null
                      ? t('reports.noSlaData')
                      : `${fmt(data.slaBreaches ?? 0)} ${t('reports.slaBreaches')}`}
                  </span>
                )}
              </div>
            </CardContent>
          </Card>

          {/* 5. Avg First Response */}
          <Card className="border-border/80 bg-card shadow-2xs">
            <CardContent className="flex h-full flex-col justify-between gap-2.5 p-5">
              <div className="flex items-center justify-between gap-2">
                <span className="flex items-center gap-1 text-sm font-medium text-muted-foreground">
                  {t('reports.avgFirstResponse')}
                  <Tooltip>
                    <TooltipTrigger
                      type="button"
                      aria-label={t('reports.firstResponseRuleNote')}
                      className="text-muted-foreground/70 hover:text-foreground"
                    >
                      <InfoIcon className="size-3.5" />
                    </TooltipTrigger>
                    <TooltipContent className="max-w-xs text-xs">
                      {t('reports.firstResponseRuleNote')}
                    </TooltipContent>
                  </Tooltip>
                </span>
                <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
                  <ClockIcon className="size-4.5" />
                </span>
              </div>
              <div className="text-[28px] leading-tight font-bold tracking-tight tabular-nums text-foreground">
                {formatDurationMinutes(data.avgFirstResponseMinutes, t)}
              </div>
              <div className="min-h-[18px]">
                {showDelta ? (
                  <DeltaIndicator
                    current={data.avgFirstResponseMinutes}
                    previous={data.previousAvgFirstResponseMinutes}
                    higherIsBetter={false}
                    locale={locale}
                    vsLabel={vsLabel}
                  />
                ) : (
                  <span className="text-[12.5px] text-muted-foreground">
                    {t('reports.periodCohort')}
                  </span>
                )}
              </div>
            </CardContent>
          </Card>

          {/* 6. Customer Satisfaction */}
          <Card className="border-border/80 bg-card shadow-2xs">
            <CardContent className="flex h-full flex-col justify-between gap-2.5 p-5">
              <div className="flex items-center justify-between gap-2">
                <span className="text-sm font-medium text-muted-foreground">
                  {t('reports.avgCsat')}
                </span>
                <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-amber-500/12 text-amber-600 dark:text-amber-400">
                  <StarIcon className="size-4.5" />
                </span>
              </div>
              <div className="flex items-baseline gap-1.5">
                <span className="text-[30px] leading-tight font-bold tracking-tight tabular-nums text-foreground">
                  {data.csatAverage !== null
                    ? `${new Intl.NumberFormat(locale, { maximumFractionDigits: 2 }).format(data.csatAverage)} / 5`
                    : '—'}
                </span>
              </div>
              <div className="space-y-1">
                {data.csatAverage !== null ? (
                  <>
                    <div className="flex items-center gap-0.5" aria-hidden="true">
                      {[1, 2, 3, 4, 5].map((star) => (
                        <StarIcon
                          key={star}
                          className={cn(
                            'size-3.5',
                            star <= Math.round(data.csatAverage ?? 0)
                              ? 'fill-amber-400 text-amber-500'
                              : 'text-muted-foreground/30',
                          )}
                        />
                      ))}
                      <span className="ms-1.5 text-[12px] text-muted-foreground tabular-nums">
                        ({t('reports.ratingsCount', { count: data.csatResponseCount ?? 0 })})
                      </span>
                    </div>
                    {showDelta && (
                      <DeltaIndicator
                        current={data.csatAverage}
                        previous={data.previousCsatAverage}
                        higherIsBetter
                        isPercentPoint
                        locale={locale}
                        vsLabel={vsLabel}
                      />
                    )}
                  </>
                ) : (
                  <span className="text-[12.5px] text-muted-foreground">
                    {t('reports.noRatings')}
                  </span>
                )}
              </div>
            </CardContent>
          </Card>
        </div>
      </div>
    </TooltipProvider>
  )
}
