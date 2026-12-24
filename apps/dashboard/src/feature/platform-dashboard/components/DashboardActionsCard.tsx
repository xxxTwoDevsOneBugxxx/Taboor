import { Link } from '@tanstack/react-router'
import {
  AlertCircleIcon,
  ArrowUpRightIcon,
  CheckCircle2Icon,
  InboxIcon,
} from 'lucide-react'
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
import type {
  DashboardActionItemDto,
  DashboardWidgetEnvelope,
  PlatformDashboardActionsDto,
} from '../platform-dashboard-types'

export interface DashboardActionsCardProps {
  actions: PlatformDashboardActionsDto | undefined
  isLoading: boolean
  isError: boolean
}

function getActionLabel(
  item: DashboardActionItemDto,
  t: (key: string, options?: { defaultValue?: string }) => string,
): string {
  const shortKey = item.labelKey.startsWith('dashboard.actions.')
    ? item.labelKey.slice('dashboard.actions.'.length)
    : item.labelKey
  return t(`actions.labels.${shortKey}`, { defaultValue: item.labelKey })
}

function PriorityBadge({
  priority,
  t,
}: {
  priority: string
  t: (key: string) => string
}) {
  if (priority === 'High') {
    return (
      <Badge variant="destructive" className="text-[10px]">
        {t('actions.priorityHigh')}
      </Badge>
    )
  }
  if (priority === 'Medium') {
    return (
      <Badge
        variant="outline"
        className="border-amber-500/40 bg-amber-500/10 text-[10px] text-amber-800 dark:text-amber-300"
      >
        {t('actions.priorityMedium')}
      </Badge>
    )
  }
  return (
    <Badge variant="secondary" className="text-[10px]">
      {t('actions.priorityLow')}
    </Badge>
  )
}

const ALLOWED_ACTION_FILTER_PARAMS: Partial<
  Record<string, Readonly<Record<string, readonly string[] | undefined>>>
> = {
  '/support-tickets': {
    assignee: ['me'],
    priority: ['Urgent'],
    assigned: ['unassigned'],
  },
  '/billing/payments': {
    status: ['Failed'],
    environment: ['Live', 'Test'],
  },
  '/billing/invoices': {
    status: ['Overdue'],
    environment: ['Live', 'Test'],
  },
  '/billing/refunds': {
    environment: ['Live', 'Test'],
  },
  '/billing/disputes': {
    environment: ['Live', 'Test'],
  },
  '/billing/reconciliation': {
    environment: ['Live', 'Test'],
  },
  '/billing/jobs': {
    status: ['Failed'],
    environment: ['Live', 'Test'],
  },
}

/**
 * Allowlist-validates backend action filterParams before forwarding as router search params.
 * Unsupported routes, unknown keys, and unexpected values are strictly dropped.
 */
export function sanitizeActionFilterParams(
  targetRoute: string,
  filterParams?: Readonly<Record<string, string>> | null,
): Record<string, string> | undefined {
  if (!filterParams) return undefined
  const routeAllowlist = ALLOWED_ACTION_FILTER_PARAMS[targetRoute]
  if (!routeAllowlist) return undefined

  const sanitized: Record<string, string> = {}
  for (const [key, rawValue] of Object.entries(filterParams)) {
    const trimmed = rawValue.trim()
    if (
      key === 'currency' &&
      (targetRoute === '/billing/payments' ||
        targetRoute === '/billing/invoices' ||
        targetRoute === '/billing/refunds' ||
        targetRoute === '/billing/disputes')
    ) {
      const upper = trimmed.toUpperCase()
      if (/^[A-Z]{3}$/.test(upper)) {
        sanitized[key] = upper
      }
      continue
    }
    const allowedValues = routeAllowlist[key]
    if (!allowedValues) continue
    if (allowedValues.includes(trimmed)) {
      sanitized[key] = trimmed
    }
  }

  return Object.keys(sanitized).length > 0 ? sanitized : undefined
}

function ActionScopeList({
  title,
  envelope,
  testId,
}: {
  title: string
  envelope: DashboardWidgetEnvelope<DashboardActionItemDto[]>
  testId: string
}) {
  const { t, i18n } = useTranslation('platformDashboard')
  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'
  const reasonText = envelope.reasonCode
    ? t(`reasons.${envelope.reasonCode}`, { defaultValue: envelope.reasonCode })
    : null

  return (
    <div data-testid={testId} data-state={envelope.state} className="space-y-2">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="text-xs font-semibold text-muted-foreground">{title}</h3>
        {envelope.state === 'Stale' && (
          <Badge
            variant="outline"
            className="border-amber-500/40 bg-amber-500/10 text-[10px] text-amber-700 dark:text-amber-400"
          >
            {t('states.stale')}
          </Badge>
        )}
        {envelope.state === 'Unavailable' && (
          <Badge variant="secondary" className="text-[10px]">
            {t('states.unavailable')}
          </Badge>
        )}
        {envelope.state === 'Error' && (
          <Badge variant="destructive" className="text-[10px]">
            {t('states.error')}
          </Badge>
        )}
      </div>

      {envelope.state === 'Stale' && (
        <div
          role="alert"
          data-testid={`${testId}-partial-warning`}
          className="flex items-start gap-2 rounded-lg border border-amber-500/40 bg-amber-500/10 px-3 py-2 text-xs text-amber-900 dark:text-amber-200"
        >
          <AlertCircleIcon className="mt-0.5 size-3.5 shrink-0" />
          <div className="space-y-0.5">
            <p className="font-medium">{t('actions.partialWarning')}</p>
            {reasonText && <p className="opacity-90">{reasonText}</p>}
          </div>
        </div>
      )}

      {reasonText &&
        (envelope.state === 'Unavailable' || envelope.state === 'Error') && (
          <p className="text-xs text-muted-foreground">{reasonText}</p>
        )}

      {envelope.data && envelope.data.length > 0 ? (
        <ul className="divide-y divide-border/60 rounded-lg border border-border/60">
          {envelope.data.map((item) => {
            const safeSearch = sanitizeActionFilterParams(
              item.targetRoute,
              item.filterParams,
            )
            return (
              <li key={item.id}>
                <Link
                  to={item.targetRoute}
                  search={safeSearch as never}
                  className="flex items-center justify-between gap-3 px-3 py-2.5 text-sm transition-colors hover:bg-muted/50 focus-visible:bg-muted/50 focus-visible:outline-none"
                >
                  <div className="min-w-0 flex-1 space-y-0.5 text-start">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="truncate font-medium text-foreground">
                        {getActionLabel(item, t)}
                      </span>
                      <PriorityBadge priority={item.priority} t={t} />
                    </div>
                  </div>
                  <div className="flex shrink-0 items-center gap-2">
                    <Badge variant="secondary" className="tabular-nums" dir="ltr">
                      {item.count.toLocaleString(locale)}
                    </Badge>
                    <ArrowUpRightIcon
                      className="size-4 text-muted-foreground rtl:-scale-x-100"
                      aria-hidden="true"
                    />
                  </div>
                </Link>
              </li>
            )
          })}
        </ul>
      ) : envelope.state === 'Empty' ? (
        <div className="flex items-center gap-2 rounded-lg border border-dashed border-border/70 px-3 py-3 text-xs text-muted-foreground">
          <CheckCircle2Icon className="size-4 text-emerald-600" />
          <span>{t('actions.empty')}</span>
        </div>
      ) : null}
    </div>
  )
}

export function DashboardActionsCard({
  actions,
  isLoading,
  isError,
}: DashboardActionsCardProps) {
  const { t } = useTranslation('platformDashboard')

  if (isLoading) {
    return (
      <Card className="flex h-full min-w-0 flex-col" aria-busy="true">
        <CardHeader>
          <Skeleton className="h-5 w-36" />
          <Skeleton className="h-3.5 w-60 max-w-full" />
        </CardHeader>
        <CardContent className="min-w-0 flex-1 space-y-2 pb-6">
          <Skeleton className="h-10 w-full" />
          <Skeleton className="h-10 w-full" />
        </CardContent>
      </Card>
    )
  }

  if (isError) {
    return (
      <Card className="flex h-full flex-col border-destructive/30">
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-base">
            <AlertCircleIcon className="size-4 text-destructive" />
            {t('actions.title')}
          </CardTitle>
          <CardDescription>{t('reasons.SOURCE_ERROR')}</CardDescription>
        </CardHeader>
      </Card>
    )
  }

  if (!actions || (!actions.assignedToMe && !actions.platformWide)) {
    return null
  }

  return (
    <Card data-testid="dashboard-actions-card" className="flex h-full min-w-0 flex-col">
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <InboxIcon className="size-4 text-primary" />
          {t('actions.title')}
        </CardTitle>
        <CardDescription>{t('actions.subtitle')}</CardDescription>
      </CardHeader>
      <CardContent className="min-w-0 flex-1 space-y-4 pb-6">
        {actions.assignedToMe && (
          <ActionScopeList
            title={t('actions.assignedToMe')}
            envelope={actions.assignedToMe}
            testId="actions-assigned-to-me"
          />
        )}
        {actions.platformWide && (
          <ActionScopeList
            title={t('actions.platformWide')}
            envelope={actions.platformWide}
            testId="actions-platform-wide"
          />
        )}
      </CardContent>
    </Card>
  )
}
