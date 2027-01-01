import { useId, useState } from 'react'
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
  const formatPercent = (fraction: number) =>
    new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: 0 }).format(fraction)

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
    <Card className="@container flex h-full min-w-0 flex-col border-border/70 bg-card/95">
      <CardHeader className="pb-2 flex flex-row items-center justify-between gap-2 space-y-0">
        <div className="min-w-0">
          <CardTitle className="text-sm font-semibold">{chart.title}</CardTitle>
          {chart.note && (
            <p className="text-[11px] text-muted-foreground mt-0.5 tabular-nums">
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
            className="h-7 px-2 text-xs shrink-0"
          >
            {t('actions.clearFilter')}
          </Button>
        )}
      </CardHeader>

      <CardContent className="flex min-w-0 flex-1 flex-col justify-center pt-2 pb-6">
        {points.length === 0 ? (
          <div className="flex h-44 items-center justify-center rounded-lg border border-dashed border-border/70 text-xs text-muted-foreground">
            {t('states.noChartData')}
          </div>
        ) : chart.chartType === 'donut' ? (
          <DonutChart
            points={points}
            formatNum={formatNum}
            formatPercent={formatPercent}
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
            primaryLabel={chart.primarySeriesLabel || chart.title || t('states.lineChart')}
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
  const gradientId = useId()
  const width = 560
  const height = 190
  const padLeft = 40
  const padRight = 24
  const padTop = 18
  const padBottom = 28
  const innerW = width - padLeft - padRight
  const innerH = height - padTop - padBottom

  const maxVal = Math.max(
    1,
    ...points.map((p) => Math.max(p.value, p.secondaryValue ?? 0)),
  )

  const coords = points.map((p, i) => {
    const x =
      points.length === 1
        ? padLeft + innerW / 2
        : padLeft + (i / (points.length - 1)) * innerW
    const y = padTop + innerH - (p.value / maxVal) * innerH
    const y2 =
      p.secondaryValue !== null && p.secondaryValue !== undefined
        ? padTop + innerH - (p.secondaryValue / maxVal) * innerH
        : null
    return { x, y, y2, point: p }
  })

  const pathD = coords
    .map((c, i) => `${i === 0 ? 'M' : 'L'} ${c.x.toFixed(1)} ${c.y.toFixed(1)}`)
    .join(' ')

  const baselineY = padTop + innerH
  const areaD =
    coords.length > 0
      ? `${pathD} L ${coords[coords.length - 1].x.toFixed(1)} ${baselineY.toFixed(1)} L ${coords[0].x.toFixed(1)} ${baselineY.toFixed(1)} Z`
      : ''

  const hasSecondary = coords.some((c) => c.y2 !== null)
  const secondaryPathD = hasSecondary
    ? coords
        .map(
          (c, i) =>
            `${i === 0 ? 'M' : 'L'} ${c.x.toFixed(1)} ${(c.y2 ?? baselineY).toFixed(1)}`,
        )
        .join(' ')
    : ''

  const activeIndex = hoveredIdx !== null && hoveredIdx < coords.length ? hoveredIdx : coords.length - 1
  const activePoint = coords[activeIndex]

  const firstLabel = coords[0]?.point.label
  const midLabel =
    coords.length > 2 ? coords[Math.floor((coords.length - 1) / 2)]?.point.label : null
  const lastLabel =
    coords.length > 1 ? coords[coords.length - 1]?.point.label : null

  return (
    <div className="min-w-0 space-y-2">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <div className="flex min-w-0 flex-wrap items-center gap-3">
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
        <Badge
          variant="secondary"
          dir="ltr"
          className="font-mono text-[11px] tabular-nums"
        >
          {activePoint.point.label}: {formatNum(activePoint.point.value)}
          {activePoint.point.secondaryValue !== null &&
          activePoint.point.secondaryValue !== undefined
            ? ` / ${formatNum(activePoint.point.secondaryValue)}`
            : ''}
        </Badge>
      </div>

      <div dir="ltr" className="relative">
        {hoveredIdx !== null && (
          <div
            role="tooltip"
            className="pointer-events-none absolute top-1 z-10 max-w-[70%] -translate-x-1/2 rounded-lg border border-border bg-popover px-3 py-2 text-xs text-popover-foreground shadow-lg transition-all motion-reduce:transition-none"
            style={{ left: `${Math.max(15, Math.min(85, (activePoint.x / width) * 100))}%` }}
          >
            <p className="font-medium">{activePoint.point.label}</p>
            <p className="mt-1 tabular-nums">{primaryLabel}: {formatNum(activePoint.point.value)}</p>
            {activePoint.point.secondaryValue != null && secondaryLabel && (
              <p className="tabular-nums">{secondaryLabel}: {formatNum(activePoint.point.secondaryValue)}</p>
            )}
          </div>
        )}
        <svg
          viewBox={`0 0 ${width} ${height}`}
          preserveAspectRatio="none"
          className="h-40 w-full overflow-hidden @md:h-48"
          role="img"
          aria-label={primaryLabel || 'Line chart'}
          onPointerMove={(event) => {
            const bounds = event.currentTarget.getBoundingClientRect()
            const position = ((event.clientX - bounds.left) / bounds.width) * width
            const index = Math.round(((position - padLeft) / innerW) * (coords.length - 1))
            setHoveredIdx(Math.max(0, Math.min(coords.length - 1, index)))
          }}
          onPointerLeave={() => setHoveredIdx(null)}
        >
        <defs>
          <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor="#0f766e" stopOpacity="0.22" />
            <stop offset="100%" stopColor="#0f766e" stopOpacity="0.01" />
          </linearGradient>
        </defs>

        {[0, 0.5, 1].map((frac) => {
          const y = padTop + innerH * (1 - frac)
          const labelVal = maxVal * frac
          return (
            <g key={frac}>
              <line
                x1={padLeft}
                x2={width - padRight}
                y1={y}
                y2={y}
                stroke="currentColor"
                strokeOpacity={frac === 0 ? '0.18' : '0.1'}
                strokeDasharray={frac === 0 ? undefined : '3 3'}
              />
              <text
                x={padLeft - 6}
                y={y + 3.5}
                textAnchor="end"
                className="fill-muted-foreground text-[10px] tabular-nums"
              >
                {formatNum(Math.round(labelVal * 100) / 100)}
              </text>
            </g>
          )
        })}

        {areaD && (
          <path d={areaD} fill={`url(#${gradientId})`} stroke="none" />
        )}

        {hoveredIdx !== null && (
          <line x1={activePoint.x} x2={activePoint.x} y1={padTop} y2={baselineY} stroke="#0f766e" strokeOpacity="0.35" strokeDasharray="4 4" />
        )}

        <path
          d={pathD}
          fill="none"
          stroke="#0f766e"
          strokeWidth="2.25"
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
              r={12}
              fill="transparent"
              className="cursor-pointer"
              onFocus={() => setHoveredIdx(idx)}
              onBlur={() => setHoveredIdx(null)}
              tabIndex={coords.length <= 31 || idx % Math.ceil(coords.length / 15) === 0 || idx === coords.length - 1 ? 0 : -1}
              aria-label={`${c.point.label}: ${formatNum(c.point.value)}`}
            />
            {(coords.length <= 31 || hoveredIdx === idx) && (
              <circle
                cx={c.x}
                cy={c.y}
                r={hoveredIdx === idx ? 5 : 2.75}
                fill={hoveredIdx === idx ? '#0f766e' : '#ffffff'}
                stroke="#0f766e"
                strokeWidth="2"
                className="pointer-events-none transition-all"
              />
            )}
          </g>
        ))}

        {firstLabel && (
          <text
            x={padLeft}
            y={height - 6}
            textAnchor="start"
            className="fill-muted-foreground text-[10px] tabular-nums"
          >
            {firstLabel}
          </text>
        )}
        {midLabel && (
          <text
            x={padLeft + innerW / 2}
            y={height - 6}
            textAnchor="middle"
            className="hidden fill-muted-foreground text-[10px] tabular-nums @md:block"
          >
            {midLabel}
          </text>
        )}
        {lastLabel && (
          <text
            x={width - padRight}
            y={height - 6}
            textAnchor="end"
            className="fill-muted-foreground text-[10px] tabular-nums"
          >
            {lastLabel}
          </text>
        )}
        </svg>
      </div>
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
  formatPercent,
  activeFilterKey,
  activeFilterValue,
  onActivate,
  hasDrillDown,
}: {
  points: ReportChartPoint[]
  formatNum: (v: number) => string
  formatPercent: (fraction: number) => string
  activeFilterKey?: string
  activeFilterValue?: string
  onActivate: (p: ReportChartPoint) => void
  hasDrillDown: boolean
}) {
  const [hoveredIndex, setHoveredIndex] = useState<number | null>(null)
  const total = points.reduce((acc, p) => acc + Math.max(0, p.value), 0)
  const radius = 44
  const circumference = 2 * Math.PI * radius
  let cumulative = 0
  const selectedPoint = hoveredIndex === null ? null : points[hoveredIndex]

  return (
    <div className="flex min-w-0 flex-1 flex-col items-center justify-center gap-4 @md:flex-row @md:gap-5">
      <div className="relative flex h-36 w-36 shrink-0 items-center justify-center">
        <svg viewBox="0 0 120 120" className="h-full w-full -rotate-90">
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
                  className="cursor-pointer transition-all duration-200 motion-reduce:transition-none"
                  strokeOpacity={hoveredIndex === null || hoveredIndex === idx ? 1 : 0.35}
                  style={{ strokeWidth: hoveredIndex === idx ? 20 : 16 }}
                  tabIndex={0}
                  role="button"
                  aria-label={`${p.label}: ${formatNum(p.value)} (${formatPercent(fraction)})`}
                  onPointerEnter={() => setHoveredIndex(idx)}
                  onPointerLeave={() => setHoveredIndex(null)}
                  onFocus={() => setHoveredIndex(idx)}
                  onBlur={() => setHoveredIndex(null)}
                  onClick={() => { if (p.filterKey && p.filterValue) onActivate(p) }}
                  onKeyDown={(event) => {
                    if ((event.key === 'Enter' || event.key === ' ') && p.filterKey && p.filterValue) {
                      event.preventDefault()
                      onActivate(p)
                    }
                  }}
                />
              )
            })
          )}
        </svg>
        <div className="pointer-events-none absolute max-w-[80px] text-center" aria-live="polite">
          {selectedPoint && <div className="truncate text-[10px] text-muted-foreground">{selectedPoint.label}</div>}
          <div dir="ltr" className="text-xl font-bold text-foreground tabular-nums">
            {formatNum(selectedPoint?.value ?? total)}
          </div>
          {selectedPoint && total > 0 && <div className="text-[10px] text-muted-foreground"><bdi>{formatPercent(selectedPoint.value / total)}</bdi></div>}
        </div>
      </div>

      <div className="w-full max-w-64 space-y-1.5">
        {points.map((p, idx) => {
          const pct = total > 0 ? p.value / total : 0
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
              onClick={() => clickable && onActivate(p)}
              onPointerEnter={() => setHoveredIndex(idx)}
              onPointerLeave={() => setHoveredIndex(null)}
              onFocus={() => setHoveredIndex(idx)}
              onBlur={() => setHoveredIndex(null)}
              className={cn(
                'flex w-full items-center justify-between gap-2 rounded-md px-2 py-1.5 text-xs transition-colors',
                clickable
                  ? 'hover:bg-muted/60 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring'
                  : 'cursor-default',
                (isActive || hoveredIndex === idx) && 'bg-primary/10 ring-1 ring-primary/40',
              )}
            >
              <span className="flex items-center gap-2 min-w-0">
                <span
                  className="h-2.5 w-2.5 rounded-full shrink-0"
                  style={{ backgroundColor: color }}
                />
                <span className="truncate font-medium text-foreground">
                  {p.label}
                </span>
              </span>
              <span
                dir="ltr"
                className="font-mono tabular-nums text-muted-foreground shrink-0"
              >
                {formatNum(p.value)} (<bdi>{formatPercent(pct)}</bdi>)
              </span>
            </button>
          )
        })}
      </div>
    </div>
  )
}
