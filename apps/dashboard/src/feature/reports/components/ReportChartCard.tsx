import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Skeleton } from '#/components/ui/skeleton'
import { cn } from '#/lib/utils'
import type { ReportChartPoint, ReportChartSeries } from '../types/report-types'

interface ReportChartCardProps {
  chart: ReportChartSeries
  isLoading?: boolean
  activeFilterKey?: string
  activeFilterValue?: string
  onDrillDown?: (filterKey?: string | null, filterValue?: string | null) => void
  onClearDrillDown?: () => void
}

const PALETTE = [
  '#0f766e', // Taboor teal
  '#b45309', // Taboor amber/gold
  '#1d4ed8', // Cobalt
  '#047857', // Emerald
  '#7c3aed', // Violet
  '#be123c', // Rose
  '#475569', // Slate
]

export function ReportChartCard({
  chart,
  isLoading = false,
  activeFilterKey,
  activeFilterValue,
  onDrillDown,
  onClearDrillDown,
}: ReportChartCardProps) {
  const { t, i18n } = useTranslation('reports')
  const [hoveredIdx, setHoveredIdx] = useState<number | null>(null)
  const locale = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
    ? 'ar-EG'
    : 'en-US'

  const formatNum = (v: number) =>
    new Intl.NumberFormat(locale, { maximumFractionDigits: 2 }).format(v)

  if (isLoading) {
    return (
      <Card className="border-border/70">
        <CardHeader className="pb-2">
          <Skeleton className="h-4 w-40" />
        </CardHeader>
        <CardContent>
          <Skeleton className="h-48 w-full" />
        </CardContent>
      </Card>
    )
  }

  const points = chart.points
  const hasDrillDown = points.some((p) => p.filterKey && p.filterValue)
  const isChartFiltered =
    Boolean(activeFilterKey && activeFilterValue) &&
    points.some(
      (p) =>
        p.filterKey === activeFilterKey && p.filterValue === activeFilterValue,
    )

  const handlePointActivate = (p: ReportChartPoint) => {
    if (!onDrillDown || !p.filterKey || !p.filterValue) return
    onDrillDown(p.filterKey, p.filterValue)
  }

  return (
    <Card className="border-border/70 bg-card/95 flex flex-col">
      <CardHeader className="pb-2 flex flex-row items-center justify-between gap-2 space-y-0">
        <div>
          <CardTitle className="text-sm font-semibold">{chart.title}</CardTitle>
          {chart.note && (
            <p className="text-[11px] text-muted-foreground mt-0.5">
              {chart.note}
            </p>
          )}
        </div>
        {isChartFiltered && onClearDrillDown && (
          <Button
            type="button"
            variant="ghost"
            size="sm"
            onClick={onClearDrillDown}
            className="h-7 px-2 text-xs"
          >
            {t('actions.clearFilter')}
          </Button>
        )}
      </CardHeader>

      <CardContent className="flex-1 pt-2">
        {points.length === 0 ? (
          <div className="flex h-44 items-center justify-center rounded-lg border border-dashed border-border/70 text-xs text-muted-foreground">
            {t('states.noChartData')}
          </div>
        ) : chart.chartType === 'donut' ? (
          <DonutChart
            points={points}
            formatNum={formatNum}
            activeFilterKey={activeFilterKey}
            activeFilterValue={activeFilterValue}
            onActivate={handlePointActivate}
            hasDrillDown={hasDrillDown}
          />
        ) : chart.chartType === 'line' ? (
          <LineChart
            points={points}
            formatNum={formatNum}
            hoveredIdx={hoveredIdx}
            setHoveredIdx={setHoveredIdx}
            primaryLabel={chart.primarySeriesLabel}
            secondaryLabel={chart.secondarySeriesLabel}
          />
        ) : (
          <BarChart
            points={points}
            formatNum={formatNum}
            activeFilterKey={activeFilterKey}
            activeFilterValue={activeFilterValue}
            onActivate={handlePointActivate}
            hasDrillDown={hasDrillDown}
          />
        )}
      </CardContent>
    </Card>
  )
}

function LineChart({
  points,
  formatNum,
  hoveredIdx,
  setHoveredIdx,
  primaryLabel,
  secondaryLabel,
}: {
  points: ReportChartPoint[]
  formatNum: (v: number) => string
  hoveredIdx: number | null
  setHoveredIdx: (idx: number | null) => void
  primaryLabel?: string | null
  secondaryLabel?: string | null
}) {
  const width = 560
  const height = 180
  const padX = 20
  const padY = 18
  const innerW = width - padX * 2
  const innerH = height - padY * 2

  const maxVal = Math.max(
    1,
    ...points.map((p) => Math.max(p.value, p.secondaryValue ?? 0)),
  )

  const coords = points.map((p, i) => {
    const x =
      points.length === 1
        ? padX + innerW / 2
        : padX + (i / (points.length - 1)) * innerW
    const y = padY + innerH - (p.value / maxVal) * innerH
    const y2 =
      p.secondaryValue !== null && p.secondaryValue !== undefined
        ? padY + innerH - (p.secondaryValue / maxVal) * innerH
        : null
    return { x, y, y2, point: p }
  })

  const pathD = coords
    .map((c, i) => `${i === 0 ? 'M' : 'L'} ${c.x.toFixed(1)} ${c.y.toFixed(1)}`)
    .join(' ')

  const hasSecondary = coords.some((c) => c.y2 !== null)
  const secondaryPathD = hasSecondary
    ? coords
        .map(
          (c, i) =>
            `${i === 0 ? 'M' : 'L'} ${c.x.toFixed(1)} ${(c.y2 ?? padY + innerH).toFixed(1)}`,
        )
        .join(' ')
    : ''

  const activePoint =
    hoveredIdx !== null ? coords[hoveredIdx] : coords[coords.length - 1]

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <div className="flex items-center gap-3">
          <span className="inline-flex items-center gap-1.5">
            <span className="h-2 w-2 rounded-full bg-[#0f766e]" />
            {primaryLabel || activePoint.point.label}
          </span>
          {hasSecondary && secondaryLabel && (
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2 w-2 rounded-full bg-[#b45309]" />
              {secondaryLabel}
            </span>
          )}
        </div>
        <Badge variant="secondary" className="font-mono text-[11px]">
          {activePoint.point.label}: {formatNum(activePoint.point.value)}
          {activePoint.point.secondaryValue !== null &&
          activePoint.point.secondaryValue !== undefined
            ? ` / ${formatNum(activePoint.point.secondaryValue)}`
            : ''}
        </Badge>
      </div>

      <svg
        viewBox={`0 0 ${width} ${height}`}
        className="h-44 w-full overflow-visible"
        role="img"
        aria-label={primaryLabel || 'Line chart'}
      >
        {[0.25, 0.5, 0.75, 1].map((frac) => {
          const y = padY + innerH * (1 - frac)
          return (
            <line
              key={frac}
              x1={padX}
              x2={width - padX}
              y1={y}
              y2={y}
              stroke="currentColor"
              strokeOpacity="0.1"
              strokeDasharray="3 3"
            />
          )
        })}

        <path
          d={pathD}
          fill="none"
          stroke="#0f766e"
          strokeWidth="2.5"
          strokeLinecap="round"
          strokeLinejoin="round"
        />

        {hasSecondary && (
          <path
            d={secondaryPathD}
            fill="none"
            stroke="#b45309"
            strokeWidth="2"
            strokeDasharray="4 3"
            strokeLinecap="round"
          />
        )}

        {coords.map((c, idx) => (
          <g key={c.point.key}>
            <circle
              cx={c.x}
              cy={c.y}
              r={hoveredIdx === idx ? 5 : 3}
              fill="#0f766e"
              className="cursor-pointer transition-all"
              onMouseEnter={() => setHoveredIdx(idx)}
              onMouseLeave={() => setHoveredIdx(null)}
            />
          </g>
        ))}
      </svg>
    </div>
  )
}

function BarChart({
  points,
  formatNum,
  activeFilterKey,
  activeFilterValue,
  onActivate,
  hasDrillDown,
}: {
  points: ReportChartPoint[]
  formatNum: (v: number) => string
  activeFilterKey?: string
  activeFilterValue?: string
  onActivate: (p: ReportChartPoint) => void
  hasDrillDown: boolean
}) {
  const maxVal = Math.max(1, ...points.map((p) => p.value))

  return (
    <div className="space-y-2.5">
      {points.map((p, idx) => {
        const pct = Math.max(4, Math.round((p.value / maxVal) * 100))
        const isActive =
          Boolean(activeFilterKey && activeFilterValue) &&
          p.filterKey === activeFilterKey &&
          p.filterValue === activeFilterValue
        const clickable = hasDrillDown && Boolean(p.filterKey && p.filterValue)
        const color = PALETTE[idx % PALETTE.length]

        return (
          <button
            key={p.key}
            type="button"
            disabled={!clickable}
            onClick={() => clickable && onActivate(p)}
            className={cn(
              'w-full text-start rounded-md p-1.5 transition-colors',
              clickable
                ? 'hover:bg-muted/60 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring'
                : 'cursor-default',
              isActive && 'bg-primary/10 ring-1 ring-primary/40',
            )}
          >
            <div className="flex items-center justify-between text-xs mb-1 gap-2">
              <span className="truncate font-medium text-foreground">
                {p.label}
              </span>
              <span className="font-mono tabular-nums text-muted-foreground shrink-0">
                {formatNum(p.value)}
              </span>
            </div>
            <div className="h-2 w-full rounded-full bg-muted overflow-hidden">
              <div
                className="h-full rounded-full transition-all"
                style={{ width: `${pct}%`, backgroundColor: color }}
              />
            </div>
          </button>
        )
      })}
    </div>
  )
}

function DonutChart({
  points,
  formatNum,
  activeFilterKey,
  activeFilterValue,
  onActivate,
  hasDrillDown,
}: {
  points: ReportChartPoint[]
  formatNum: (v: number) => string
  activeFilterKey?: string
  activeFilterValue?: string
  onActivate: (p: ReportChartPoint) => void
  hasDrillDown: boolean
}) {
  const total = points.reduce((acc, p) => acc + Math.max(0, p.value), 0)
  const radius = 44
  const circumference = 2 * Math.PI * radius
  let cumulative = 0

  return (
    <div className="flex flex-col sm:flex-row items-center gap-4">
      <svg viewBox="0 0 120 120" className="h-32 w-32 shrink-0 -rotate-90">
        {total === 0 ? (
          <circle
            cx="60"
            cy="60"
            r={radius}
            fill="none"
            stroke="currentColor"
            strokeOpacity="0.15"
            strokeWidth="16"
          />
        ) : (
          points.map((p, idx) => {
            const fraction = Math.max(0, p.value) / total
            const dash = fraction * circumference
            const offset = -cumulative * circumference
            cumulative += fraction
            const color = PALETTE[idx % PALETTE.length]
            return (
              <circle
                key={p.key}
                cx="60"
                cy="60"
                r={radius}
                fill="none"
                stroke={color}
                strokeWidth="16"
                strokeDasharray={`${dash} ${circumference}`}
                strokeDashoffset={offset}
              />
            )
          })
        )}
      </svg>

      <div className="flex-1 w-full space-y-1.5">
        {points.map((p, idx) => {
          const pct = total > 0 ? Math.round((p.value / total) * 100) : 0
          const color = PALETTE[idx % PALETTE.length]
          const clickable =
            hasDrillDown && Boolean(p.filterKey && p.filterValue)
          const isActive =
            Boolean(activeFilterKey && activeFilterValue) &&
            p.filterKey === activeFilterKey &&
            p.filterValue === activeFilterValue

          return (
            <button
              key={p.key}
              type="button"
              disabled={!clickable}
              onClick={() => clickable && onActivate(p)}
              className={cn(
                'flex w-full items-center justify-between gap-2 rounded-md px-2 py-1 text-xs transition-colors',
                clickable
                  ? 'hover:bg-muted/60 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring'
                  : 'cursor-default',
                isActive && 'bg-primary/10 ring-1 ring-primary/40',
              )}
            >
              <span className="flex items-center gap-2 truncate">
                <span
                  className="h-2.5 w-2.5 rounded-full shrink-0"
                  style={{ backgroundColor: color }}
                />
                <span className="truncate">{p.label}</span>
              </span>
              <span className="font-mono tabular-nums text-muted-foreground shrink-0">
                {formatNum(p.value)} ({pct}%)
              </span>
            </button>
          )
        })}
      </div>
    </div>
  )
}
