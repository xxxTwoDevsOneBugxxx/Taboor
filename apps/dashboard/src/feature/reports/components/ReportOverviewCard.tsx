import { useId } from 'react'
import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import {
  ArrowDown,
  ArrowLeft,
  ArrowRight,
  ArrowUp,
  Building2,
  CreditCard,
  Flag,
  Layers,
  LifeBuoy,
  Minus,
  TrendingUp,
  Users,
} from 'lucide-react'
import { Card, CardContent } from '#/components/ui/card'
import { buttonVariants } from '#/components/ui/button'
import { cn } from '#/lib/utils'
import type {
  ReportLandingCard,
  ReportLandingSegment,
} from '../types/report-types'
import {
  formatLandingMetric,
  formatReportNumber,
} from '../utils/format-report-value'

const CARD_ICONS: Record<string, React.ComponentType<{ className?: string }>> = {
  tenants: Building2,
  subscriptions: CreditCard,
  plans: Layers,
  users: Users,
  features: Flag,
  commercial: TrendingUp,
  support: LifeBuoy,
}

const SEGMENT_TONE_CLASSES: Record<string, { bar: string; dot: string }> = {
  primary: { bar: 'bg-primary', dot: 'bg-primary' },
  success: { bar: 'bg-emerald-600 dark:bg-emerald-500', dot: 'bg-emerald-600 dark:bg-emerald-500' },
  warning: { bar: 'bg-amber-500', dot: 'bg-amber-500' },
  danger: { bar: 'bg-rose-600 dark:bg-rose-500', dot: 'bg-rose-600 dark:bg-rose-500' },
  muted: { bar: 'bg-muted-foreground/45', dot: 'bg-muted-foreground/45' },
}

function hasMeaningfulTrend(values: number[]): boolean {
  if (values.length < 2) return false
  const nonZero = values.filter((v) => v > 0).length
  const distinct = new Set(values).size
  return nonZero >= 2 && distinct >= 2
}

function SegmentedDistribution({
  segments,
  isArabic,
}: {
  segments: ReportLandingSegment[]
  isArabic: boolean
}) {
  const nonZero = segments.filter((s) => s.value > 0)
  const total = nonZero.reduce((sum, s) => sum + s.value, 0)
  if (total <= 0) return null

  return (
    <div
      className="flex h-[78px] flex-col justify-center gap-2.5"
      role="img"
      aria-label={segments
        .map((s) => `${s.label}: ${formatReportNumber(s.value, isArabic)}`)
        .join(', ')}
    >
      <div className="flex h-3 w-full overflow-hidden rounded-full bg-muted/60">
        {nonZero.map((seg, idx) => {
          const pct = (seg.value / total) * 100
          const tone =
            SEGMENT_TONE_CLASSES[seg.tone ?? 'primary'] ??
            SEGMENT_TONE_CLASSES.primary
          return (
            <div
              key={`${seg.label}-${idx}`}
              style={{ width: `${Math.max(pct, 4)}%` }}
              className={cn(
                'h-full transition-all motion-reduce:transition-none',
                tone.bar,
                idx > 0 && 'border-s border-card/80',
              )}
            />
          )
        })}
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
        {segments.map((seg, idx) => {
          const tone =
            SEGMENT_TONE_CLASSES[seg.tone ?? 'primary'] ??
            SEGMENT_TONE_CLASSES.primary
          return (
            <div
              key={`${seg.label}-${idx}`}
              className="flex items-center gap-1.5 text-xs text-foreground/80"
            >
              <span className={cn('h-2 w-2 shrink-0 rounded-full', tone.dot)} />
              <span className="truncate">{seg.label}</span>
              <bdi className="font-semibold tabular-nums text-foreground">
                {formatReportNumber(seg.value, isArabic)}
              </bdi>
            </div>
          )
        })}
      </div>
    </div>
  )
}

function CardVisualization({
  card,
  isArabic,
  noDataLabel,
}: {
  card: ReportLandingCard
  isArabic: boolean
  noDataLabel: string
}) {
  const gradientId = useId().replace(/:/g, '')
  const values = card.sparkline
  const segments = card.segments ?? []
  const hasSegments = segments.some((s) => s.value > 0)

  const canRenderArea =
    card.chartType === 'area' && hasMeaningfulTrend(values)
  const canRenderBar =
    card.chartType === 'bar' && values.filter((v) => v > 0).length >= 2

  if (canRenderArea) {
    const viewW = 280
    const viewH = 78
    const padY = 8
    const maxVal = Math.max(1, ...values)
    const minVal = Math.min(0, ...values)
    const range = Math.max(1, maxVal - minVal)
    const usableH = viewH - padY * 2

    const coords = values.map((val, idx) => {
      const x = (idx / (values.length - 1)) * viewW
      const y = viewH - padY - ((val - minVal) / range) * usableH
      return { x, y }
    })

    const linePoints = coords
      .map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`)
      .join(' ')
    const areaPoints = `0,${viewH} ${linePoints} ${viewW},${viewH}`

    return (
      <div className="h-[78px] w-full">
        <svg
          viewBox={`0 0 ${viewW} ${viewH}`}
          preserveAspectRatio="none"
          className="h-full w-full overflow-visible"
          role="img"
          aria-label={card.title}
        >
          <defs>
            <linearGradient
              id={`area-${gradientId}`}
              x1="0"
              y1="0"
              x2="0"
              y2="1"
            >
              <stop offset="0%" stopColor="#0f766e" stopOpacity="0.24" />
              <stop offset="100%" stopColor="#0f766e" stopOpacity="0.02" />
            </linearGradient>
          </defs>
          <polygon points={areaPoints} fill={`url(#area-${gradientId})`} />
          <polyline
            fill="none"
            stroke="#0f766e"
            strokeWidth="2.25"
            strokeLinecap="round"
            strokeLinejoin="round"
            points={linePoints}
          />
        </svg>
      </div>
    )
  }

  if (canRenderBar) {
    const count = values.length
    const viewW = 280
    const viewH = 78
    const maxVal = Math.max(1, ...values)
    const slotW = viewW / count
    const barW = Math.min(22, Math.max(7, slotW * 0.56))

    return (
      <div className="h-[78px] w-full">
        <svg
          viewBox={`0 0 ${viewW} ${viewH}`}
          preserveAspectRatio="none"
          className="h-full w-full overflow-visible"
          role="img"
          aria-label={card.title}
        >
          <line
            x1="0"
            y1={viewH - 2}
            x2={viewW}
            y2={viewH - 2}
            stroke="currentColor"
            className="text-border"
            strokeWidth="1"
          />
          {values.map((val, idx) => {
            const ratio = Math.max(0, val) / maxVal
            const h = val > 0 ? Math.max(7, ratio * (viewH - 12)) : 3
            const x = idx * slotW + (slotW - barW) / 2
            const y = viewH - 2 - h
            return (
              <rect
                key={idx}
                x={x}
                y={y}
                width={barW}
                height={h}
                rx="3"
                className={
                  val > 0 ? 'fill-primary/75' : 'fill-muted-foreground/20'
                }
              />
            )
          })}
        </svg>
      </div>
    )
  }

  if (hasSegments) {
    return <SegmentedDistribution segments={segments} isArabic={isArabic} />
  }

  return (
    <div className="flex h-[78px] w-full items-center justify-center rounded-lg border border-dashed border-border/70 bg-muted/25 px-3 text-center text-xs text-foreground/65">
      {noDataLabel}
    </div>
  )
}

interface ReportOverviewCardProps {
  card: ReportLandingCard
  compareEnabled: boolean
  canComparePeriod: boolean
  isArabic: boolean
}

export function ReportOverviewCard({
  card,
  compareEnabled,
  canComparePeriod,
  isArabic,
}: ReportOverviewCardProps) {
  const { t } = useTranslation('reports')
  const Icon = CARD_ICONS[card.key] ?? TrendingUp
  const NavArrow = isArabic ? ArrowLeft : ArrowRight

  const showTrend =
    compareEnabled &&
    canComparePeriod &&
    card.trendPercent !== null &&
    card.trendPercent !== undefined

  const isPositive = (card.trendPercent ?? 0) > 0
  const isNegative = (card.trendPercent ?? 0) < 0

  const headline = formatLandingMetric(
    card.headlineValue,
    card.headlineNumericValue,
    card.headlineValueType,
    isArabic,
  )

  const secondaryMetrics =
    card.secondaryMetrics && card.secondaryMetrics.length > 0
      ? card.secondaryMetrics.slice(0, 3)
      : card.secondaryLabel
        ? [
            {
              label: card.secondaryLabel,
              value: card.secondaryValue ?? '—',
            },
          ]
        : []

  const trendText = `${isPositive ? '+' : ''}${card.trendPercent}%`
  const trendAria = `${trendText} ${t('periods.vsPrevious')}`

  return (
    <Card className="flex h-full flex-col rounded-[15px] border-border/80 bg-card shadow-xs transition-shadow duration-150 hover:border-primary/40 hover:shadow-sm motion-reduce:transition-none">
      <CardContent className="flex flex-1 flex-col gap-5 p-6">
        {/* Section A — Header: Icon + Title grouped together, readable description */}
        <div className="flex items-start gap-3.5">
          <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary">
            <Icon className="h-[22px] w-[22px]" />
          </div>
          <div className="min-w-0 flex-1">
            <h2 className="text-[20px] font-semibold leading-snug text-foreground">
              {card.title}
            </h2>
            <p className="mt-1 line-clamp-2 text-[13.5px] leading-5 text-foreground/75">
              {card.description}
            </p>
          </div>
        </div>

        {/* Section B — Primary Metric + Comparison Badge */}
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <div className="text-[34px] font-bold leading-none tracking-tight text-foreground tabular-nums sm:text-[36px]">
              {headline.numericPart && headline.unitPart ? (
                <span className="inline-flex flex-wrap items-baseline gap-x-1.5">
                  <bdi dir="ltr">{headline.numericPart}</bdi>{' '}
                  <span className="text-[22px] font-semibold">{headline.unitPart}</span>
                </span>
              ) : headline.isNumericOrCurrency ? (
                <bdi dir="ltr">{headline.text}</bdi>
              ) : (
                <bdi dir="auto">{headline.text}</bdi>
              )}
            </div>
            <div className="mt-1.5 text-[13.5px] font-medium text-foreground/70">
              {card.headlineLabel}
            </div>
          </div>

          {showTrend && (
            <div
              className="flex shrink-0 flex-col items-end gap-1"
              aria-label={trendAria}
            >
              <span
                className={cn(
                  'inline-flex items-center gap-1 rounded-md px-2.5 py-1 text-[13px] font-semibold tabular-nums',
                  isPositive
                    ? 'bg-emerald-500/12 text-emerald-700 dark:text-emerald-300'
                    : isNegative
                      ? 'bg-rose-500/12 text-rose-700 dark:text-rose-300'
                      : 'bg-muted text-foreground/75',
                )}
              >
                {isPositive ? (
                  <ArrowUp className="h-3.5 w-3.5" aria-hidden="true" />
                ) : isNegative ? (
                  <ArrowDown className="h-3.5 w-3.5" aria-hidden="true" />
                ) : (
                  <Minus className="h-3.5 w-3.5" aria-hidden="true" />
                )}
                <bdi dir="ltr">{trendText}</bdi>
              </span>
              <span className="text-[11px] font-medium text-foreground/65">
                {t('periods.vsPrevious')}
              </span>
            </div>
          )}
        </div>

        {/* Section C — Visualization (78px compact height, data-appropriate) */}
        <CardVisualization
          card={card}
          isArabic={isArabic}
          noDataLabel={t('states.noChartData')}
        />

        {/* Section D — Secondary Metrics (3 evenly distributed columns, or 2 if fewer) */}
        {secondaryMetrics.length > 0 && (
          <div
            className={cn(
              'grid border-t border-border/50 pt-3.5',
              secondaryMetrics.length === 1
                ? 'grid-cols-1'
                : secondaryMetrics.length === 2
                  ? 'grid-cols-2'
                  : 'grid-cols-3',
            )}
          >
            {secondaryMetrics.map((metric, idx) => {
              const formatted = formatLandingMetric(
                metric.value,
                metric.numericValue,
                metric.valueType,
                isArabic,
              )
              return (
                <div
                  key={idx}
                  className={cn(
                    'min-w-0',
                    idx > 0 && 'border-s border-border/50 ps-3',
                    idx < secondaryMetrics.length - 1 && 'pe-2',
                  )}
                >
                  <div className="text-[15px] font-semibold leading-snug text-foreground tabular-nums">
                    {formatted.numericPart && formatted.unitPart ? (
                      <span className="inline-flex flex-wrap items-baseline gap-x-1">
                        <bdi dir="ltr">{formatted.numericPart}</bdi>{' '}
                        <span className="text-[12px] font-medium text-foreground/80">
                          {formatted.unitPart}
                        </span>
                      </span>
                    ) : formatted.isNumericOrCurrency ? (
                      <bdi dir="ltr">{formatted.text}</bdi>
                    ) : (
                      <bdi dir="auto">{formatted.text}</bdi>
                    )}
                  </div>
                  <div className="mt-1 line-clamp-2 text-[12px] font-medium leading-snug text-foreground/70">
                    {metric.label}
                  </div>
                </div>
              )
            })}
          </div>
        )}

        {/* Section E — Footer: Content-width View Report button aligned to logical end */}
        <div className="mt-auto flex justify-end border-t border-border/60 pt-4">
          <Link
            to={card.route as never}
            className={cn(
              buttonVariants({ variant: 'default' }),
              'inline-flex h-10 w-full items-center justify-center gap-2 px-5 text-sm font-medium sm:w-auto',
            )}
          >
            <span>{t('landing.viewReport')}</span>
            <NavArrow className="h-4 w-4" aria-hidden="true" />
          </Link>
        </div>
      </CardContent>
    </Card>
  )
}
