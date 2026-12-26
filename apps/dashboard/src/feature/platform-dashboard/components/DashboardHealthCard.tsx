import { ActivityIcon, AlertTriangleIcon, ShieldCheckIcon } from 'lucide-react'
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
import type { PlatformDashboardHealthDto } from '../platform-dashboard-types'

export interface DashboardHealthCardProps {
  health: PlatformDashboardHealthDto | undefined
  isLoading: boolean
  isError: boolean
}

function StatusBadge({
  status,
  t,
}: {
  status: string
  t: (key: string, options?: { defaultValue?: string }) => string
}) {
  const label = t(`health.status.${status}`, { defaultValue: status })
  if (status === 'Healthy') {
    return (
      <Badge
        variant="outline"
        className="border-emerald-500/40 bg-emerald-500/10 text-[10px] text-emerald-700 dark:text-emerald-300"
      >
        {label}
      </Badge>
    )
  }
  if (status === 'Unhealthy' || status === 'Error') {
    return (
      <Badge variant="destructive" className="text-[10px]">
        {label}
      </Badge>
    )
  }
  if (status === 'Degraded' || status === 'Unknown' || status === 'Warnings') {
    return (
      <Badge
        variant="outline"
        className="border-amber-500/40 bg-amber-500/10 text-[10px] text-amber-800 dark:text-amber-300"
      >
        {label}
      </Badge>
    )
  }
  return (
    <Badge variant="secondary" className="text-[10px]">
      {label}
    </Badge>
  )
}

export function DashboardHealthCard({
  health,
  isLoading,
  isError,
}: DashboardHealthCardProps) {
  const { t } = useTranslation('platformDashboard')

  if (isLoading) {
    return (
      <Card>
        <CardHeader>
          <Skeleton className="h-5 w-40" />
          <Skeleton className="h-3.5 w-56 max-w-full" />
        </CardHeader>
        <CardContent className="space-y-2 pb-6">
          <Skeleton className="h-9 w-full" />
          <Skeleton className="h-9 w-full" />
        </CardContent>
      </Card>
    )
  }

  if (isError) {
    return (
      <Card className="border-destructive/30">
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-base">
            <ActivityIcon className="size-4 text-destructive" />
            {t('health.title')}
          </CardTitle>
          <CardDescription>{t('reasons.SOURCE_ERROR')}</CardDescription>
        </CardHeader>
      </Card>
    )
  }

  if (!health) return null

  if (
    health.components.state === 'Unavailable' &&
    health.components.reasonCode === 'FORBIDDEN'
  ) {
    return null
  }

  // O-01: Per docs/PHASE12_PLATFORM_DASHBOARD_DESIGN.md (§11), do not permanently
  // occupy dashboard space with a normal "All systems healthy" card.
  const hasNonHealthyComponent = Boolean(
    health.components.data?.some((c) => c.status !== 'Healthy'),
  )
  if (
    !health.hasWarnings &&
    health.overallState === 'Healthy' &&
    health.components.state === 'Available' &&
    !hasNonHealthyComponent
  ) {
    return null
  }

  const reasonText = health.components.reasonCode
    ? t(`reasons.${health.components.reasonCode}`, {
        defaultValue: health.components.reasonCode,
      })
    : null

  return (
    <Card
      data-testid="dashboard-health-card"
      data-state={health.components.state}
    >
      <CardHeader>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <CardTitle className="flex items-center gap-2 text-base">
            {health.hasWarnings ? (
              <AlertTriangleIcon className="size-4 text-amber-600" />
            ) : (
              <ShieldCheckIcon className="size-4 text-emerald-600" />
            )}
            {t('health.title')}
          </CardTitle>
          <StatusBadge
            status={
              health.hasWarnings && health.overallState === 'Healthy'
                ? 'Warnings'
                : health.overallState
            }
            t={t}
          />
        </div>
        <CardDescription>
          {health.hasWarnings
            ? t('health.warningsDetected')
            : t('health.allHealthy')}
        </CardDescription>
      </CardHeader>
      <CardContent className="min-w-0 pb-6">
        {health.components.state === 'Error' ||
        health.components.state === 'Unavailable' ? (
          <p className="text-xs text-muted-foreground">
            {reasonText ?? t('reasons.SOURCE_ERROR')}
          </p>
        ) : health.components.data && health.components.data.length > 0 ? (
          <ul className="divide-y divide-border/60 rounded-lg border border-border/60">
            {health.components.data.map((comp) => (
              <li
                key={comp.key}
                className="flex flex-wrap items-start justify-between gap-2 px-3 py-2 text-sm sm:gap-3"
              >
                <div className="min-w-0 flex-1 space-y-0.5 text-start">
                  <p className="break-words font-medium text-foreground">{comp.name}</p>
                  <p className="break-words text-xs text-muted-foreground [overflow-wrap:anywhere]">
                    {comp.summary}
                  </p>
                </div>
                <div className="flex shrink-0 items-center gap-2">
                  {comp.latencyMs != null && (
                    <span
                      dir="ltr"
                      className="text-[11px] text-muted-foreground tabular-nums"
                    >
                      {Math.round(comp.latencyMs)} ms
                    </span>
                  )}
                  <StatusBadge status={comp.status} t={t} />
                </div>
              </li>
            ))}
          </ul>
        ) : (
          <p className="text-xs text-muted-foreground">{t('health.empty')}</p>
        )}
      </CardContent>
    </Card>
  )
}
