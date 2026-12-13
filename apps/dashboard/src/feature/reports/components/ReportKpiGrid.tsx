import { useTranslation } from 'react-i18next'
import { TrendingDown, TrendingUp, Minus, Info } from 'lucide-react'
import { Card, CardContent } from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import { cn } from '#/lib/utils'
import type { ReportKpiCard } from '../types/report-types'

interface ReportKpiGridProps {
  kpis?: ReportKpiCard[]
  isLoading?: boolean
  columns?: 4 | 5 | 6
}

function formatKpiValue(kpi: ReportKpiCard, locale: string, unavailableLabel: string) {
  if (kpi.valueType === 'unavailable') {
    return kpi.displayValue || unavailableLabel
  }
  if (kpi.displayValue) {
    return kpi.displayValue
  }
  if (kpi.numericValue === null || kpi.numericValue === undefined) {
    return '—'
  }
  if (kpi.valueType === 'currency') {
    return `${new Intl.NumberFormat(locale, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(kpi.numericValue)} EGP`
  }
  if (kpi.valueType === 'percent') {
    return `${new Intl.NumberFormat(locale, {
      minimumFractionDigits: 1,
      maximumFractionDigits: 2,
    }).format(kpi.numericValue)}%`
  }
  return new Intl.NumberFormat(locale).format(kpi.numericValue)
}

export function ReportKpiGrid({
  kpis,
  isLoading = false,
  columns = 6,
}: ReportKpiGridProps) {
  const { t, i18n } = useTranslation('reports')
  const locale = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
    ? 'ar-EG'
    : 'en-US'

  const gridClass =
    columns === 4
      ? 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-4'
      : columns === 5
        ? 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5'
        : 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6'

  if (isLoading) {
    return (
      <div className={cn('grid gap-3', gridClass)}>
        {Array.from({ length: columns }).map((_, idx) => (
          <Card key={idx} className="border-border/60">
            <CardContent className="p-4 space-y-2">
              <Skeleton className="h-3.5 w-24" />
              <Skeleton className="h-7 w-20" />
              <Skeleton className="h-3 w-16" />
            </CardContent>
          </Card>
        ))}
      </div>
    )
  }

  if (!kpis?.length) {
    return null
  }

  return (
    <TooltipProvider>
      <div className={cn('grid gap-3', gridClass)}>
        {kpis.map((kpi) => {
          const hasDelta =
            kpi.isPeriodMetric &&
            kpi.changePercent !== null &&
            kpi.changePercent !== undefined
          const isPositive = (kpi.changePercent ?? 0) > 0
          const isNegative = (kpi.changePercent ?? 0) < 0

          return (
            <Card
              key={kpi.key}
              className="border-border/70 bg-card/95 transition-colors hover:border-border"
            >
              <CardContent className="p-4 flex flex-col justify-between gap-2 h-full">
                <div className="flex items-start justify-between gap-1.5">
                  <span className="text-xs font-medium text-muted-foreground leading-snug">
                    {kpi.label}
                  </span>
                  {kpi.note && (
                    <Tooltip>
                      <TooltipTrigger
                        type="button"
                        aria-label={kpi.note}
                        className="text-muted-foreground/70 hover:text-foreground shrink-0"
                      >
                        <Info className="h-3.5 w-3.5" />
                      </TooltipTrigger>
                      <TooltipContent side="top" className="max-w-xs text-xs">
                        {kpi.note}
                      </TooltipContent>
                    </Tooltip>
                  )}
                </div>

                <div className="text-xl font-bold tracking-tight tabular-nums text-foreground">
                  {formatKpiValue(kpi, locale, t('states.unavailable'))}
                </div>

                {hasDelta ? (
                  <div
                    className={cn(
                      'inline-flex items-center gap-1 text-[11px] font-medium tabular-nums',
                      isPositive
                        ? 'text-emerald-600 dark:text-emerald-400'
                        : isNegative
                          ? 'text-rose-600 dark:text-rose-400'
                          : 'text-muted-foreground',
                    )}
                  >
                    {isPositive ? (
                      <TrendingUp className="h-3 w-3" />
                    ) : isNegative ? (
                      <TrendingDown className="h-3 w-3" />
                    ) : (
                      <Minus className="h-3 w-3" />
                    )}
                    <span>
                      {isPositive ? '+' : ''}
                      {new Intl.NumberFormat(locale, {
                        maximumFractionDigits: 1,
                      }).format(kpi.changePercent!)}
                      %
                    </span>
                    <span className="text-muted-foreground font-normal">
                      {t('periods.vsPrevious')}
                    </span>
                  </div>
                ) : (
                  <div className="text-[11px] text-muted-foreground/70">
                    {kpi.isPeriodMetric
                      ? t('periods.periodMetric')
                      : t('periods.snapshotMetric')}
                  </div>
                )}
              </CardContent>
            </Card>
          )
        })}
      </div>
    </TooltipProvider>
  )
}
