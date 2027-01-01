import { useState } from 'react'
import {
  ChevronLeftIcon,
  ChevronRightIcon,
  SearchIcon,
  StarIcon,
  UsersIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Input } from '#/components/ui/input'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { cn } from '#/lib/utils'
import type { SupportReportDto } from '../../types/support-types'
import type { DrillDownFilter } from './SupportAnalyticsCharts'
import { formatDurationMinutes } from './SupportAnalyticsKpiRow'

interface SupportAnalyticsPerformanceProps {
  data?: SupportReportDto
  isLoading: boolean
  onDrillDown: (filter: DrillDownFilter) => void
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'A'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function SupportAnalyticsPerformance({
  data,
  isLoading,
  onDrillDown,
}: SupportAnalyticsPerformanceProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')
  const locale = isArabic ? 'ar-EG' : 'en-US'
  const fmt = (n: number) => new Intl.NumberFormat(locale).format(n)

  const [agentSearch, setAgentSearch] = useState('')
  const [agentPage, setAgentPage] = useState(1)
  const [hoveredCell, setHoveredCell] = useState<{
    day: number
    hour: number
    count: number
  } | null>(null)

  if (isLoading || !data) {
    return null
  }

  const agents = data.agents.filter((ag) => {
    const q = agentSearch.trim().toLowerCase()
    if (!q) return true
    return (
      ag.agentName.toLowerCase().includes(q) ||
      (ag.teamNameEn ?? '').toLowerCase().includes(q) ||
      (ag.teamNameAr ?? '').toLowerCase().includes(q)
    )
  })

  const pageSize = 8
  const totalAgentPages = Math.max(1, Math.ceil(agents.length / pageSize))
  const safePage = Math.min(agentPage, totalAgentPages)
  const pagedAgents = agents.slice(
    (safePage - 1) * pageSize,
    safePage * pageSize,
  )

  const heatmapMap = new Map<string, number>()
  let maxCell = 0
  for (const cell of data.peakHeatmap ?? []) {
    heatmapMap.set(`${cell.dayOfWeek}:${cell.hourCairo}`, cell.count)
    if (cell.count > maxCell) maxCell = cell.count
  }

  const weekdays = t('reports.weekdays', { returnObjects: true }) as string[]
  const hours = Array.from({ length: 24 }, (_, h) => h)

  return (
    <div className="space-y-4">
      {/* Row 3: Agent Performance Table (7 cols) | Peak Hours Heatmap (5 cols) */}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-12">
        {/* Agent Performance Table */}
        <Card className="border-border/80 bg-card shadow-2xs xl:col-span-7">
          <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2 pb-3">
            <div>
              <CardTitle className="text-[15px] font-semibold">
                {t('reports.agentWorkload')}
              </CardTitle>
              <p className="text-xs text-muted-foreground mt-0.5">
                {t('reports.smallSampleNote')}
              </p>
            </div>
            <div className="relative w-full sm:w-56">
              <SearchIcon className="pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground" />
              <Input
                value={agentSearch}
                onChange={(e) => {
                  setAgentSearch(e.target.value)
                  setAgentPage(1)
                }}
                placeholder={t('reports.agentSearchPlaceholder')}
                className="h-8 ps-8 text-xs"
              />
            </div>
          </CardHeader>
          <CardContent>
            {pagedAgents.length === 0 ? (
              <div className="flex h-44 items-center justify-center rounded-lg border border-dashed text-[13px] text-muted-foreground">
                {t('reports.noData')}
              </div>
            ) : (
              <div className="space-y-3">
                <div className="overflow-x-auto">
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t('reports.agentCol')}</TableHead>
                        <TableHead className="text-center">
                          {t('reports.assignedCol')}
                        </TableHead>
                        <TableHead className="hidden text-center sm:table-cell">
                          {t('reports.activeCol')}
                        </TableHead>
                        <TableHead className="text-center">
                          {t('reports.resolvedCol')}
                        </TableHead>
                        <TableHead className="hidden md:table-cell">
                          {t('reports.firstRespCol')}
                        </TableHead>
                        <TableHead className="hidden lg:table-cell">
                          {t('reports.slaCol')}
                        </TableHead>
                        <TableHead>{t('reports.csatCol')}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {pagedAgents.map((ag) => (
                        <TableRow key={ag.agentUserId}>
                          <TableCell>
                            <div className="flex items-center gap-2.5">
                              <div className="bg-primary/10 text-primary flex size-8 shrink-0 items-center justify-center rounded-full text-xs font-semibold">
                                {getInitials(ag.agentName)}
                              </div>
                              <div className="min-w-0">
                                <div className="truncate text-[13.5px] font-medium text-foreground">
                                  {ag.agentName}
                                </div>
                                {(ag.teamNameEn || ag.teamNameAr) && (
                                  <div className="truncate text-xs text-muted-foreground">
                                    {isArabic ? ag.teamNameAr : ag.teamNameEn}
                                  </div>
                                )}
                              </div>
                            </div>
                          </TableCell>
                          <TableCell className="text-center font-medium tabular-nums">
                            {fmt(ag.assignedTickets ?? ag.activeTickets + ag.resolvedTickets)}
                          </TableCell>
                          <TableCell className="hidden text-center tabular-nums sm:table-cell">
                            {fmt(ag.activeTickets)}
                          </TableCell>
                          <TableCell className="text-center font-medium tabular-nums">
                            {fmt(ag.resolvedTickets)}
                          </TableCell>
                          <TableCell className="hidden text-xs tabular-nums md:table-cell">
                            {formatDurationMinutes(ag.avgFirstResponseMinutes, t)}
                          </TableCell>
                          <TableCell className="hidden tabular-nums lg:table-cell">
                            {ag.slaCompliancePercent !== null &&
                            ag.slaCompliancePercent !== undefined ? (
                              <span
                                className={cn(
                                  'font-semibold text-xs',
                                  ag.slaCompliancePercent >= 90
                                    ? 'text-emerald-700 dark:text-emerald-400'
                                    : ag.slaCompliancePercent >= 75
                                      ? 'text-amber-700 dark:text-amber-400'
                                      : 'text-rose-600',
                                )}
                              >
                                {fmt(ag.slaCompliancePercent)}%
                              </span>
                            ) : (
                              '—'
                            )}
                          </TableCell>
                          <TableCell className="tabular-nums">
                            {ag.csatAverage !== null &&
                            ag.csatAverage !== undefined ? (
                              <span className="inline-flex items-center gap-1 text-xs font-semibold text-amber-700 dark:text-amber-400">
                                <StarIcon className="size-3.5 fill-amber-400 text-amber-500" />
                                {fmt(ag.csatAverage)}
                              </span>
                            ) : (
                              '—'
                            )}
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>

                {totalAgentPages > 1 && (
                  <div className="flex items-center justify-end gap-1.5">
                    <Button
                      type="button"
                      size="icon-sm"
                      variant="outline"
                      disabled={safePage <= 1}
                      onClick={() => setAgentPage(safePage - 1)}
                    >
                      <ChevronLeftIcon className="size-4 rtl:rotate-180" />
                    </Button>
                    <span className="min-w-[44px] text-center text-xs tabular-nums">
                      {safePage} / {totalAgentPages}
                    </span>
                    <Button
                      type="button"
                      size="icon-sm"
                      variant="outline"
                      disabled={safePage >= totalAgentPages}
                      onClick={() => setAgentPage(safePage + 1)}
                    >
                      <ChevronRightIcon className="size-4 rtl:rotate-180" />
                    </Button>
                  </div>
                )}
              </div>
            )}
          </CardContent>
        </Card>

        {/* Peak Support Hours Heatmap */}
        <Card className="border-border/80 bg-card shadow-2xs xl:col-span-5">
          <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2 pb-3">
            <div>
              <CardTitle className="text-[15px] font-semibold">
                {t('reports.peakHours')}
              </CardTitle>
              <p className="text-xs text-muted-foreground mt-0.5">
                {t('reports.peakHoursSubtitle')}
              </p>
            </div>
            {hoveredCell && (
              <Badge variant="secondary" className="text-xs tabular-nums">
                {weekdays[hoveredCell.day]} · {String(hoveredCell.hour).padStart(2, '0')}:00 —{' '}
                {fmt(hoveredCell.count)} {t('reports.ticketsUnit')}
              </Badge>
            )}
          </CardHeader>
          <CardContent>
            {maxCell === 0 ? (
              <div className="flex h-44 items-center justify-center rounded-lg border border-dashed text-[13px] text-muted-foreground">
                {t('reports.noData')}
              </div>
            ) : (
              <div className="space-y-2 overflow-x-auto">
                <div className="min-w-[440px] space-y-1.5">
                  {weekdays.map((dayLabel, dayIdx) => (
                    <div
                      key={dayLabel}
                      className="grid grid-cols-[52px_repeat(24,minmax(0,1fr))] items-center gap-1"
                    >
                      <span className="truncate text-[11px] font-medium text-muted-foreground">
                        {dayLabel}
                      </span>
                      {hours.map((hr) => {
                        const count = heatmapMap.get(`${dayIdx}:${hr}`) ?? 0
                        const intensity = maxCell > 0 ? count / maxCell : 0
                        const bgClass =
                          count === 0
                            ? 'bg-muted/60'
                            : intensity >= 0.75
                              ? 'bg-[#0f766e]'
                              : intensity >= 0.45
                                ? 'bg-[#0f766e]/70'
                                : intensity >= 0.2
                                  ? 'bg-[#0f766e]/40'
                                  : 'bg-[#0f766e]/20'
                        return (
                          <button
                            key={hr}
                            type="button"
                            onMouseEnter={() =>
                              setHoveredCell({ day: dayIdx, hour: hr, count })
                            }
                            onFocus={() =>
                              setHoveredCell({ day: dayIdx, hour: hr, count })
                            }
                            onMouseLeave={() => setHoveredCell(null)}
                            aria-label={`${dayLabel} ${String(hr).padStart(2, '0')}:00: ${count}`}
                            className={cn(
                              'h-5 w-full rounded-[3px] transition-transform hover:scale-110 focus:outline-none focus:ring-1 focus:ring-primary',
                              bgClass,
                            )}
                          />
                        )
                      })}
                    </div>
                  ))}
                  <div className="grid grid-cols-[52px_repeat(24,minmax(0,1fr))] items-center gap-1 pt-1 text-[10px] text-muted-foreground tabular-nums">
                    <span />
                    {hours.map((hr) => (
                      <span key={hr} className="text-center">
                        {hr % 4 === 0 ? hr : ''}
                      </span>
                    ))}
                  </div>
                </div>
              </div>
            )}
          </CardContent>
        </Card>
      </div>

      {/* Row 4: Support Team Performance (6 cols) & Secondary Quality Metrics (6 cols) */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <Card className="border-border/80 bg-card shadow-2xs lg:col-span-6">
          <CardHeader className="flex flex-row items-center justify-between gap-2 pb-3">
            <CardTitle className="flex items-center gap-2 text-[15px] font-semibold">
              <UsersIcon className="size-4 text-primary" />
              {t('reports.byTeam')}
            </CardTitle>
            <Badge variant="outline" className="text-xs tabular-nums">
              {t('reports.unassignedCount')}: {fmt(data.unassignedTickets ?? 0)}
            </Badge>
          </CardHeader>
          <CardContent>
            {data.teams.length === 0 ? (
              <div className="flex h-32 items-center justify-center rounded-lg border border-dashed text-[13px] text-muted-foreground">
                {t('reports.noData')}
              </div>
            ) : (
              <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                {data.teams.map((tm) => (
                  <button
                    key={tm.teamId}
                    type="button"
                    onClick={() => onDrillDown({ assignedTeamId: tm.teamId })}
                    className="hover:border-primary/50 hover:bg-muted/30 flex flex-col gap-2 rounded-xl border border-border p-3.5 text-start transition-colors"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="truncate text-sm font-semibold text-foreground">
                        {isArabic ? tm.teamNameAr : tm.teamNameEn}
                      </span>
                      <span className="text-xs font-semibold tabular-nums text-primary">
                        {tm.slaCompliancePercent !== null &&
                        tm.slaCompliancePercent !== undefined
                          ? `${fmt(tm.slaCompliancePercent)}% SLA`
                          : '—'}
                      </span>
                    </div>
                    <div className="flex flex-wrap items-center gap-3 text-xs text-muted-foreground tabular-nums">
                      <span>
                        {t('reports.assigned')}: <strong className="text-foreground">{fmt(tm.totalTickets)}</strong>
                      </span>
                      <span>
                        {t('reports.active')}: <strong className="text-foreground">{fmt(tm.activeTickets ?? 0)}</strong>
                      </span>
                      <span>
                        {t('reports.resolved')}: <strong className="text-foreground">{fmt(tm.resolvedTickets)}</strong>
                      </span>
                    </div>
                  </button>
                ))}
              </div>
            )}
          </CardContent>
        </Card>

        <Card className="border-border/80 bg-card shadow-2xs lg:col-span-6">
          <CardHeader className="pb-3">
            <CardTitle className="text-[15px] font-semibold">
              {t('reports.secondaryTitle')}
            </CardTitle>
          </CardHeader>
          <CardContent className="space-y-4">
            <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <div className="rounded-lg border border-border/70 bg-background/50 p-3">
                <div className="text-xs text-muted-foreground">
                  {t('reports.avgResolution')}
                </div>
                <div className="mt-1 text-lg font-bold tabular-nums text-foreground">
                  {formatDurationMinutes(data.avgResolutionMinutes, t)}
                </div>
              </div>
              <div className="rounded-lg border border-border/70 bg-background/50 p-3">
                <div className="text-xs text-muted-foreground">
                  {t('reports.firstRespBreaches')}
                </div>
                <div className="mt-1 text-lg font-bold tabular-nums text-foreground">
                  {fmt(data.firstResponseBreaches ?? 0)}
                </div>
              </div>
              <div className="rounded-lg border border-border/70 bg-background/50 p-3">
                <div className="text-xs text-muted-foreground">
                  {t('reports.resBreaches')}
                </div>
                <div className="mt-1 text-lg font-bold tabular-nums text-foreground">
                  {fmt(data.resolutionBreaches ?? 0)}
                </div>
              </div>
              <div className="rounded-lg border border-border/70 bg-background/50 p-3">
                <div className="text-xs text-muted-foreground">
                  {t('reports.reopenRate')}
                </div>
                <div className="mt-1 text-lg font-bold tabular-nums text-foreground">
                  {data.reopenRatePercent !== null &&
                  data.reopenRatePercent !== undefined
                    ? `${fmt(data.reopenRatePercent)}%`
                    : '—'}
                </div>
              </div>
            </div>

            {data.csatDistribution && data.csatDistribution.some((c) => c.count > 0) && (
              <div className="space-y-2 border-t border-border pt-3">
                <div className="flex items-center justify-between text-xs">
                  <span className="font-medium text-foreground">
                    {t('reports.csatBreakdown')}
                  </span>
                  {data.feedbackResponseRatePercent !== null &&
                    data.feedbackResponseRatePercent !== undefined && (
                      <span className="text-muted-foreground tabular-nums">
                        {t('reports.feedbackRate')}: {fmt(data.feedbackResponseRatePercent)}%
                      </span>
                    )}
                </div>
                <div className="grid grid-cols-5 gap-2">
                  {data.csatDistribution.map((c) => (
                    <div
                      key={c.rating}
                      className="flex flex-col items-center rounded-md border border-border/60 bg-background/40 py-1.5 text-xs tabular-nums"
                    >
                      <span className="inline-flex items-center gap-0.5 font-medium text-amber-600">
                        {c.rating}
                        <StarIcon className="size-3 fill-amber-400 text-amber-500" />
                      </span>
                      <span className="font-semibold text-foreground">
                        {fmt(c.count)}
                      </span>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
