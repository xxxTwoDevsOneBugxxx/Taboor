import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'
import { cn } from '#/lib/utils'
import type {
  SupportDistributionItem,
  SupportReportDto,
} from '../../types/support-types'

export interface DrillDownFilter {
  status?: string
  priority?: string
  categoryId?: string
  source?: string
  assignedTeamId?: string
}

interface SupportAnalyticsChartsProps {
  data?: SupportReportDto
  isLoading: boolean
  onDrillDown: (filter: DrillDownFilter) => void
}

const STATUS_COLORS: Record<string, string> = {
  Open: '#0284c7', // sky
  InProgress: '#0f766e', // Taboor teal
  WaitingForCustomer: '#d97706', // amber
  WaitingForInternalTeam: '#7c3aed', // violet
  Resolved: '#059669', // emerald
  Closed: '#64748b', // slate
  Reopened: '#e11d48', // rose
}

const PRIORITY_COLORS: Record<string, string> = {
  Urgent: '#e11d48',
  High: '#ea580c',
  Medium: '#d97706',
  Low: '#0f766e',
}

const SOURCE_COLORS: Record<string, string> = {
  MobileApp: '#0f766e',
  BusinessDashboard: '#0284c7',
  PlatformAdmin: '#7c3aed',
}

const CATEGORY_COLORS = [
  '#0f766e',
  '#0284c7',
  '#d97706',
  '#7c3aed',
  '#059669',
  '#be123c',
  '#475569',
]

function ChartEmpty({ message }: { message: string }) {
  return (
    <div className="flex h-48 items-center justify-center rounded-lg border border-dashed border-border/70 px-4 text-center text-[13px] text-muted-foreground">
      {message}
    </div>
  )
}

function VolumeAreaChart({
  points,
  isArabic,
  locale,
  createdLabel,
  resolvedLabel,
  emptyLabel,
}: {
  points: NonNullable<SupportReportDto['volumeTrend']>
  isArabic: boolean
  locale: string
  createdLabel: string
  resolvedLabel: string
  emptyLabel: string
}) {
  const [hoverIdx, setHoverIdx] = useState<number | null>(null)
  const totalActivity = points.reduce(
    (sum, p) => sum + p.createdCount + p.resolvedCount,
    0,
  )

  if (points.length === 0 || totalActivity === 0) {
    return <ChartEmpty message={emptyLabel} />
  }

  const width = 620
  const height = 220
  const padL = 36
  const padR = 16
  const padT = 18
  const padB = 28
  const innerW = width - padL - padR
  const innerH = height - padT - padB
  const maxVal = Math.max(
    1,
    ...points.map((p) => Math.max(p.createdCount, p.resolvedCount)),
  )

  const xFor = (i: number) =>
    points.length === 1
      ? padL + innerW / 2
      : padL + (i / (points.length - 1)) * innerW
  const yFor = (v: number) => padT + innerH - (v / maxVal) * innerH

  const createdCoords = points.map((p, i) => ({
    x: xFor(i),
    y: yFor(p.createdCount),
  }))
  const resolvedCoords = points.map((p, i) => ({
    x: xFor(i),
    y: yFor(p.resolvedCount),
  }))

  const createdPath = createdCoords
    .map((c, i) => `${i === 0 ? 'M' : 'L'} ${c.x} ${c.y}`)
    .join(' ')
  const areaPath =
    createdCoords.length > 0
      ? `${createdPath} L ${createdCoords[createdCoords.length - 1].x} ${padT + innerH} L ${createdCoords[0].x} ${padT + innerH} Z`
      : ''
  const resolvedPath = resolvedCoords
    .map((c, i) => `${i === 0 ? 'M' : 'L'} ${c.x} ${c.y}`)
    .join(' ')

  const activePoint = hoverIdx !== null ? points[hoverIdx] : null
  const labelStep = Math.max(1, Math.ceil(points.length / 7))

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
        <div className="flex items-center gap-4">
          <span className="inline-flex items-center gap-1.5 font-medium text-foreground">
            <span className="size-2.5 rounded-full bg-[#0f766e]" />
            {createdLabel}
          </span>
          <span className="inline-flex items-center gap-1.5 font-medium text-foreground">
            <span className="size-2.5 rounded-full bg-[#0284c7]" />
            {resolvedLabel}
          </span>
        </div>

        {activePoint && (
          <div className="bg-muted/80 inline-flex items-center gap-3 rounded-md px-2.5 py-1 text-xs font-medium tabular-nums">
            <span>{isArabic ? activePoint.labelAr : activePoint.labelEn}</span>
            <span className="text-[#0f766e]">
              {createdLabel}: {new Intl.NumberFormat(locale).format(activePoint.createdCount)}
            </span>
            <span className="text-[#0284c7]">
              {resolvedLabel}: {new Intl.NumberFormat(locale).format(activePoint.resolvedCount)}
            </span>
          </div>
        )}
      </div>

      <svg
        viewBox={`0 0 ${width} ${height}`}
        className="h-56 w-full overflow-visible"
        role="img"
        aria-label={createdLabel}
      >
        <defs>
          <linearGradient id="supportVolGrad" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor="#0f766e" stopOpacity="0.24" />
            <stop offset="100%" stopColor="#0f766e" stopOpacity="0.02" />
          </linearGradient>
        </defs>

        {[0, 0.5, 1].map((frac) => {
          const y = padT + innerH * (1 - frac)
          const val = Math.round(maxVal * frac)
          return (
            <g key={frac}>
              <line
                x1={padL}
                y1={y}
                x2={width - padR}
                y2={y}
                stroke="currentColor"
                strokeOpacity="0.08"
              />
              <text
                x={padL - 6}
                y={y + 4}
                textAnchor="end"
                className="fill-muted-foreground text-[10px] tabular-nums"
              >
                {new Intl.NumberFormat(locale).format(val)}
              </text>
            </g>
          )
        })}

        {areaPath && <path d={areaPath} fill="url(#supportVolGrad)" />}
        {createdPath && (
          <path
            d={createdPath}
            fill="none"
            stroke="#0f766e"
            strokeWidth="2.5"
            strokeLinejoin="round"
          />
        )}
        {resolvedPath && (
          <path
            d={resolvedPath}
            fill="none"
            stroke="#0284c7"
            strokeWidth="2"
            strokeDasharray="5 3"
            strokeLinejoin="round"
          />
        )}

        {points.map((p, i) => {
          const cx = xFor(i)
          const cy = yFor(p.createdCount)
          const isHov = hoverIdx === i
          const showLabel = i % labelStep === 0 || i === points.length - 1
          return (
            <g
              key={p.bucketKey}
              onMouseEnter={() => setHoverIdx(i)}
              onMouseLeave={() => setHoverIdx(null)}
              className="cursor-pointer"
            >
              <rect
                x={cx - 10}
                y={padT}
                width={20}
                height={innerH}
                fill="transparent"
              />
              <circle
                cx={cx}
                cy={cy}
                r={isHov ? 5 : points.length <= 15 ? 3 : 0}
                fill="#0f766e"
                stroke="#ffffff"
                strokeWidth="1.5"
              />
              {showLabel && (
                <text
                  x={cx}
                  y={height - 6}
                  textAnchor="middle"
                  className="fill-muted-foreground text-[10px]"
                >
                  {isArabic ? p.labelAr : p.labelEn}
                </text>
              )}
            </g>
          )
        })}
      </svg>
    </div>
  )
}

function SlaLineChart({
  points,
  isArabic,
  locale,
  frLabel,
  resLabel,
  emptyLabel,
}: {
  points: NonNullable<SupportReportDto['slaTrend']>
  isArabic: boolean
  locale: string
  frLabel: string
  resLabel: string
  emptyLabel: string
}) {
  const [hoverIdx, setHoverIdx] = useState<number | null>(null)
  const hasObligations = points.some((p) => p.obligationCount > 0)

  if (points.length === 0 || !hasObligations) {
    return <ChartEmpty message={emptyLabel} />
  }

  const width = 520
  const height = 210
  const padL = 38
  const padR = 16
  const padT = 18
  const padB = 28
  const innerW = width - padL - padR
  const innerH = height - padT - padB

  const xFor = (i: number) =>
    points.length === 1
      ? padL + innerW / 2
      : padL + (i / (points.length - 1)) * innerW
  const yFor = (pct: number) => padT + innerH - (pct / 100) * innerH

  const buildPath = (
    getter: (p: NonNullable<SupportReportDto['slaTrend']>[number]) => number | null,
  ) => {
    let d = ''
    let started = false
    points.forEach((p, i) => {
      const val = getter(p)
      if (val === null) {
        started = false
        return
      }
      d += `${started ? 'L' : 'M'} ${xFor(i)} ${yFor(val)} `
      started = true
    })
    return d.trim()
  }

  const frPath = buildPath((p) => p.firstResponseCompliancePercent)
  const resPath = buildPath((p) => p.resolutionCompliancePercent)
  const activePoint = hoverIdx !== null ? points[hoverIdx] : null
  const labelStep = Math.max(1, Math.ceil(points.length / 6))

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
        <div className="flex items-center gap-4">
          <span className="inline-flex items-center gap-1.5 font-medium text-foreground">
            <span className="size-2.5 rounded-full bg-[#059669]" />
            {frLabel}
          </span>
          <span className="inline-flex items-center gap-1.5 font-medium text-foreground">
            <span className="size-2.5 rounded-full bg-[#0f766e]" />
            {resLabel}
          </span>
        </div>

        {activePoint && activePoint.obligationCount > 0 && (
          <div className="bg-muted/80 inline-flex items-center gap-2.5 rounded-md px-2.5 py-1 text-xs font-medium tabular-nums">
            <span>{isArabic ? activePoint.labelAr : activePoint.labelEn}</span>
            {activePoint.firstResponseCompliancePercent !== null && (
              <span className="text-[#059669]">
                {frLabel}: {new Intl.NumberFormat(locale).format(activePoint.firstResponseCompliancePercent)}%
              </span>
            )}
            {activePoint.resolutionCompliancePercent !== null && (
              <span className="text-[#0f766e]">
                {resLabel}: {new Intl.NumberFormat(locale).format(activePoint.resolutionCompliancePercent)}%
              </span>
            )}
          </div>
        )}
      </div>

      <svg
        viewBox={`0 0 ${width} ${height}`}
        className="h-52 w-full overflow-visible"
        role="img"
        aria-label={frLabel}
      >
        {[0, 50, 100].map((pct) => {
          const y = yFor(pct)
          return (
            <g key={pct}>
              <line
                x1={padL}
                y1={y}
                x2={width - padR}
                y2={y}
                stroke="currentColor"
                strokeOpacity="0.08"
              />
              <text
                x={padL - 6}
                y={y + 4}
                textAnchor="end"
                className="fill-muted-foreground text-[10px] tabular-nums"
              >
                {pct}%
              </text>
            </g>
          )
        })}

        {frPath && (
          <path
            d={frPath}
            fill="none"
            stroke="#059669"
            strokeWidth="2.5"
            strokeLinejoin="round"
          />
        )}
        {resPath && (
          <path
            d={resPath}
            fill="none"
            stroke="#0f766e"
            strokeWidth="2"
            strokeDasharray="4 3"
            strokeLinejoin="round"
          />
        )}

        {points.map((p, i) => {
          const cx = xFor(i)
          const showLabel = i % labelStep === 0 || i === points.length - 1
          return (
            <g
              key={p.bucketKey}
              onMouseEnter={() => setHoverIdx(i)}
              onMouseLeave={() => setHoverIdx(null)}
              className="cursor-pointer"
            >
              <rect
                x={cx - 10}
                y={padT}
                width={20}
                height={innerH}
                fill="transparent"
              />
              {p.firstResponseCompliancePercent !== null && (
                <circle
                  cx={cx}
                  cy={yFor(p.firstResponseCompliancePercent)}
                  r={hoverIdx === i ? 5 : 3}
                  fill="#059669"
                  stroke="#ffffff"
                  strokeWidth="1.5"
                />
              )}
              {showLabel && (
                <text
                  x={cx}
                  y={height - 6}
                  textAnchor="middle"
                  className="fill-muted-foreground text-[10px]"
                >
                  {isArabic ? p.labelAr : p.labelEn}
                </text>
              )}
            </g>
          )
        })}
      </svg>
    </div>
  )
}

function DonutBreakdown({
  items,
  colorMap,
  totalLabel,
  isArabic,
  locale,
  emptyLabel,
  onSelect,
}: {
  items: SupportDistributionItem[]
  colorMap: Record<string, string>
  totalLabel: string
  isArabic: boolean
  locale: string
  emptyLabel: string
  onSelect: (item: SupportDistributionItem) => void
}) {
  const total = items.reduce((sum, i) => sum + i.count, 0)
  if (total === 0) {
    return <ChartEmpty message={emptyLabel} />
  }

  const r = 52
  const circumference = 2 * Math.PI * r
  let offset = 0

  return (
    <div className="flex flex-col items-center gap-5 sm:flex-row sm:items-center">
      <div className="relative size-36 shrink-0">
        <svg viewBox="0 0 140 140" className="size-36 -rotate-90">
          <circle
            cx="70"
            cy="70"
            r={r}
            fill="none"
            stroke="currentColor"
            strokeWidth="18"
            className="text-muted/40"
          />
          {items.map((item) => {
            if (item.count <= 0) return null
            const frac = item.count / total
            const len = frac * circumference
            const segOffset = offset
            offset += len
            const color = colorMap[item.key] ?? '#0f766e'
            return (
              <circle
                key={item.key}
                cx="70"
                cy="70"
                r={r}
                fill="none"
                stroke={color}
                strokeWidth="18"
                strokeDasharray={`${len} ${circumference}`}
                strokeDashoffset={-segOffset}
                className="cursor-pointer transition-opacity hover:opacity-80"
                onClick={() => onSelect(item)}
              />
            )
          })}
        </svg>
        <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
          <span className="text-2xl font-bold tabular-nums text-foreground">
            {new Intl.NumberFormat(locale).format(total)}
          </span>
          <span className="text-[11px] font-medium text-muted-foreground">
            {totalLabel}
          </span>
        </div>
      </div>

      <div className="min-w-0 flex-1 space-y-1.5 w-full">
        {items.map((item) => {
          const pct = Math.round((item.count * 1000) / total) / 10
          const color = colorMap[item.key] ?? '#0f766e'
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => onSelect(item)}
              className="hover:bg-muted/60 flex w-full items-center justify-between gap-2 rounded-md px-2 py-1 text-start text-[13px] transition-colors"
            >
              <span className="flex min-w-0 items-center gap-2">
                <span
                  className="size-2.5 shrink-0 rounded-full"
                  style={{ backgroundColor: color }}
                />
                <span className="truncate font-medium text-foreground">
                  {isArabic ? item.labelAr : item.labelEn}
                </span>
              </span>
              <span className="shrink-0 tabular-nums text-muted-foreground">
                <span className="font-semibold text-foreground">
                  {new Intl.NumberFormat(locale).format(item.count)}
                </span>{' '}
                ({new Intl.NumberFormat(locale).format(pct)}%)
              </span>
            </button>
          )
        })}
      </div>
    </div>
  )
}

function HorizontalBarDistribution({
  items,
  colorResolver,
  isArabic,
  locale,
  emptyLabel,
  onSelect,
}: {
  items: SupportDistributionItem[]
  colorResolver: (item: SupportDistributionItem, idx: number) => string
  isArabic: boolean
  locale: string
  emptyLabel: string
  onSelect: (item: SupportDistributionItem) => void
}) {
  const total = items.reduce((sum, i) => sum + i.count, 0)
  if (items.length === 0 || total === 0) {
    return <ChartEmpty message={emptyLabel} />
  }

  return (
    <div className="max-h-64 space-y-3 overflow-y-auto pe-1">
      {items.map((item, idx) => {
        const pct = Math.round((item.count * 1000) / total) / 10
        const barColor = colorResolver(item, idx)
        return (
          <button
            key={item.key}
            type="button"
            onClick={() => onSelect(item)}
            className="hover:bg-muted/50 block w-full space-y-1.5 rounded-lg p-1.5 text-start transition-colors"
          >
            <div className="flex items-center justify-between gap-2 text-[13px]">
              <span className="truncate font-medium text-foreground">
                {isArabic ? item.labelAr : item.labelEn}
              </span>
              <span className="shrink-0 tabular-nums text-muted-foreground">
                <span className="font-semibold text-foreground">
                  {new Intl.NumberFormat(locale).format(item.count)}
                </span>{' '}
                ({new Intl.NumberFormat(locale).format(pct)}%)
              </span>
            </div>
            <div className="bg-muted h-2.5 w-full overflow-hidden rounded-full">
              <div
                className="h-full rounded-full transition-all"
                style={{
                  width: `${Math.max(item.count > 0 ? 3 : 0, pct)}%`,
                  backgroundColor: barColor,
                }}
              />
            </div>
          </button>
        )
      })}
    </div>
  )
}

export function SupportAnalyticsCharts({
  data,
  isLoading,
  onDrillDown,
}: SupportAnalyticsChartsProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')
  const locale = isArabic ? 'ar-EG' : 'en-US'

  if (isLoading || !data) {
    return (
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        {Array.from({ length: 6 }).map((_, idx) => (
          <Card
            key={idx}
            className={cn(
              'border-border/70',
              idx === 0 || idx === 4 ? 'lg:col-span-6' : 'lg:col-span-3',
            )}
          >
            <CardHeader className="pb-2">
              <Skeleton className="h-4 w-40" />
            </CardHeader>
            <CardContent>
              <Skeleton className="h-48 w-full" />
            </CardContent>
          </Card>
        ))}
      </div>
    )
  }

  return (
    <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
      {/* Row 1: Volume Over Time (6 cols) | Status Donut (3 cols) | Priority Bar (3 cols) */}
      <Card className="border-border/80 bg-card shadow-2xs lg:col-span-6">
        <CardHeader className="pb-2">
          <CardTitle className="text-[15px] font-semibold">
            {t('reports.volumeOverTime')}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <VolumeAreaChart
            points={data.volumeTrend ?? []}
            isArabic={isArabic}
            locale={locale}
            createdLabel={t('reports.createdSeries')}
            resolvedLabel={t('reports.resolvedSeries')}
            emptyLabel={t('reports.noData')}
          />
        </CardContent>
      </Card>

      <Card className="border-border/80 bg-card shadow-2xs md:col-span-1 lg:col-span-3">
        <CardHeader className="pb-2">
          <CardTitle className="text-[15px] font-semibold">
            {t('reports.byStatus')}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <DonutBreakdown
            items={data.byStatus}
            colorMap={STATUS_COLORS}
            totalLabel={t('reports.ticketsUnit')}
            isArabic={isArabic}
            locale={locale}
            emptyLabel={t('reports.noData')}
            onSelect={(item) => onDrillDown({ status: item.key })}
          />
        </CardContent>
      </Card>

      <Card className="border-border/80 bg-card shadow-2xs lg:col-span-3">
        <CardHeader className="pb-2">
          <CardTitle className="text-[15px] font-semibold">
            {t('reports.byPriority')}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <HorizontalBarDistribution
            items={data.byPriority}
            colorResolver={(item) => PRIORITY_COLORS[item.key] ?? '#0f766e'}
            isArabic={isArabic}
            locale={locale}
            emptyLabel={t('reports.noData')}
            onSelect={(item) => onDrillDown({ priority: item.key })}
          />
        </CardContent>
      </Card>

      {/* Row 2: Category Bar (4 cols) | SLA Over Time Line (5 cols) | Source Donut (3 cols) */}
      <Card className="border-border/80 bg-card shadow-2xs lg:col-span-4">
        <CardHeader className="pb-2">
          <CardTitle className="text-[15px] font-semibold">
            {t('reports.byCategory')}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <HorizontalBarDistribution
            items={data.byCategory}
            colorResolver={(_, idx) =>
              CATEGORY_COLORS[idx % CATEGORY_COLORS.length]
            }
            isArabic={isArabic}
            locale={locale}
            emptyLabel={t('reports.noData')}
            onSelect={(item) =>
              onDrillDown({ categoryId: item.filterValue ?? item.key })
            }
          />
        </CardContent>
      </Card>

      <Card className="border-border/80 bg-card shadow-2xs lg:col-span-5">
        <CardHeader className="pb-2">
          <CardTitle className="text-[15px] font-semibold">
            {t('reports.slaOverTime')}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <SlaLineChart
            points={data.slaTrend ?? []}
            isArabic={isArabic}
            locale={locale}
            frLabel={t('reports.firstResponseSla')}
            resLabel={t('reports.resolutionSla')}
            emptyLabel={t('reports.noSlaData')}
          />
        </CardContent>
      </Card>

      <Card className="border-border/80 bg-card shadow-2xs lg:col-span-3">
        <CardHeader className="pb-2">
          <CardTitle className="text-[15px] font-semibold">
            {t('reports.bySource')}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <DonutBreakdown
            items={data.bySource}
            colorMap={SOURCE_COLORS}
            totalLabel={t('reports.ticketsUnit')}
            isArabic={isArabic}
            locale={locale}
            emptyLabel={t('reports.noData')}
            onSelect={(item) => onDrillDown({ source: item.key })}
          />
        </CardContent>
      </Card>
    </div>
  )
}
