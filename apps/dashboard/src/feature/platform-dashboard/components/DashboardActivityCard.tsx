import { HistoryIcon } from 'lucide-react'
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
import type { PlatformDashboardActivityDto } from '../platform-dashboard-types'

export interface DashboardActivityCardProps {
  activity: PlatformDashboardActivityDto | undefined
  isLoading: boolean
  isError: boolean
}

export function DashboardActivityCard({
  activity,
  isLoading,
  isError,
}: DashboardActivityCardProps) {
  const { t, i18n } = useTranslation('platformDashboard')
  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'

  if (isLoading) {
    return (
      <Card className="flex h-full flex-col">
        <CardHeader>
          <Skeleton className="h-5 w-44" />
          <Skeleton className="h-3.5 w-56 max-w-full" />
        </CardHeader>
        <CardContent className="min-w-0 flex-1 space-y-2.5 pb-6">
          {Array.from({ length: 3 }).map((_, idx) => (
            <Skeleton key={idx} className="h-12 w-full" />
          ))}
        </CardContent>
      </Card>
    )
  }

  if (isError) {
    return (
      <Card className="flex h-full flex-col border-destructive/30">
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-base">
            <HistoryIcon className="size-4 text-destructive" />
            {t('activity.title')}
          </CardTitle>
          <CardDescription>{t('reasons.SOURCE_ERROR')}</CardDescription>
        </CardHeader>
      </Card>
    )
  }

  if (!activity) return null

  const envelope = activity.items
  if (
    envelope.state === 'Unavailable' &&
    envelope.reasonCode === 'FORBIDDEN'
  ) {
    return null
  }

  const reasonText = envelope.reasonCode
    ? t(`reasons.${envelope.reasonCode}`, { defaultValue: envelope.reasonCode })
    : null

  const scopeLabel = (scope: string) => {
    if (scope === 'Live') return t('activity.scopeLive')
    if (scope === 'Test') return t('activity.scopeTest')
    return t('activity.scopeGlobal')
  }

  return (
    <Card
      data-testid="dashboard-activity-card"
      data-state={envelope.state}
      className="flex h-full flex-col"
    >
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <HistoryIcon className="size-4 text-primary" />
          {t('activity.title')}
        </CardTitle>
        <CardDescription>{t('activity.subtitle')}</CardDescription>
      </CardHeader>
      <CardContent className="min-w-0 flex-1 pb-6">
        {envelope.state === 'Error' || envelope.state === 'Unavailable' ? (
          <div className="space-y-1">
            <Badge
              variant={envelope.state === 'Error' ? 'destructive' : 'secondary'}
              className="text-xs"
            >
              {envelope.state === 'Error'
                ? t('states.error')
                : t('states.unavailable')}
            </Badge>
            {reasonText && (
              <p className="text-xs text-muted-foreground">{reasonText}</p>
            )}
          </div>
        ) : envelope.data && envelope.data.length > 0 ? (
          <ul className="divide-y divide-border/60 rounded-lg border border-border/60">
            {envelope.data.map((item) => (
              <li
                key={item.id}
                className="flex flex-wrap items-start justify-between gap-2 px-3 py-2.5 text-sm"
              >
                <div className="min-w-0 flex-1 space-y-0.5 text-start">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="break-words font-medium text-foreground [overflow-wrap:anywhere]">
                      {item.title}
                    </span>
                    <Badge
                      variant="outline"
                      className={
                        item.environmentScope === 'Test'
                          ? 'border-amber-500/40 bg-amber-500/10 text-[10px] text-amber-800 dark:text-amber-300'
                          : item.environmentScope === 'Live'
                            ? 'border-emerald-500/40 bg-emerald-500/10 text-[10px] text-emerald-700 dark:text-emerald-300'
                            : 'border-border bg-muted/60 text-[10px] text-muted-foreground'
                      }
                    >
                      {scopeLabel(item.environmentScope)}
                    </Badge>
                  </div>
                  <p className="truncate text-xs text-muted-foreground">
                    {item.actorName || t('activity.systemActor')}
                    {item.resourceName ? ` · ${item.resourceName}` : ''}
                  </p>
                </div>
                <time
                  dateTime={item.createdAtUtc}
                  dir="ltr"
                  className="shrink-0 text-xs text-muted-foreground tabular-nums"
                >
                  {new Date(item.createdAtUtc).toLocaleString(locale, {
                    month: 'short',
                    day: 'numeric',
                    hour: '2-digit',
                    minute: '2-digit',
                  })}
                </time>
              </li>
            ))}
          </ul>
        ) : (
          <div className="flex items-center justify-center rounded-lg border border-dashed border-border/70 px-3 py-6 text-xs text-muted-foreground">
            {t('activity.empty')}
          </div>
        )}
      </CardContent>
    </Card>
  )
}
