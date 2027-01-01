import * as React from 'react'
import {
  ActivityIcon,
  LayersIcon,
  SearchIcon,
  UsersIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Spinner } from '#/components/ui/spinner'
import { HistoryChangeList } from '#/feature/history/components/HistoryChangeList'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import { formatLocalDate, formatLocalDateTime } from '#/lib/date-format'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { PlanEntitlementsTab } from '#/feature/features/components/PlanEntitlementsTab'
import {
  usePlan,
  usePlanActivity,
  usePlanSubscribers,
} from '../hooks/use-plans'
import type {Plan, PlanLimits} from '../plans-types';

interface PlanDetailDialogProps {
  plan: Plan | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

type DetailTab = 'overview' | 'limits' | 'features' | 'subscribers' | 'activity'

const ALL_LIMIT_LABELS: Array<{ key: keyof PlanLimits; labelKey: string }> = [
  { key: 'maxBranches', labelKey: 'form.maxBranches' },
  { key: 'maxStaff', labelKey: 'form.maxStaff' },
  { key: 'maxStaffPerBranch', labelKey: 'form.maxStaffPerBranch' },
  { key: 'maxServices', labelKey: 'form.maxServices' },
  { key: 'maxServicesPerBranch', labelKey: 'form.maxServicesPerBranch' },
  { key: 'maxCounters', labelKey: 'form.maxCounters' },
  { key: 'maxCountersPerBranch', labelKey: 'form.maxCountersPerBranch' },
  { key: 'maxMonthlyTickets', labelKey: 'form.maxMonthlyTickets' },
  { key: 'maxMonthlyAppointments', labelKey: 'form.maxMonthlyAppointments' },
]

export function PlanDetailDialog({
  plan,
  open,
  onOpenChange,
}: PlanDetailDialogProps) {
  const { t, i18n } = useTranslation('plans')

  const canViewSubscribers = useHasPlatformPermission(
    'Platform.Plans.ViewSubscribers',
  )
  const canViewActivity = useHasPlatformPermission('Platform.Plans.ViewActivity')
  const canViewFeatures = useHasPlatformPermission('Platform.Features.View')

  const [activeTab, setActiveTab] = React.useState<DetailTab>('overview')
  const [subSearch, setSubSearch] = React.useState('')
  const [subPage, setSubPage] = React.useState(1)
  const [actPage, setActPage] = React.useState(1)

  React.useEffect(() => {
    if (open) {
      setActiveTab('overview')
      setSubSearch('')
      setSubPage(1)
      setActPage(1)
    }
  }, [open, plan?.id])

  const { data: detail } = usePlan(plan?.id ?? null, open)
  const current = detail ?? plan

  const planViewPayload = React.useMemo(
    () =>
      current
        ? {
            moduleKey: 'plans' as const,
            entityType: 'Plan',
            entityId: String(current.id),
            resourceName: current.name,
          }
        : null,
    [current],
  )
  useIntentionalViewTracking(
    open && Boolean(current),
    planViewPayload,
    open && current ? `plan-detail:${current.id}` : null,
  )

  const subscribersQuery = usePlanSubscribers(
    current?.id ?? null,
    { pageNumber: subPage, pageSize: 10, search: subSearch || undefined },
    open && activeTab === 'subscribers' && canViewSubscribers,
  )

  const activityQuery = usePlanActivity(
    current?.id ?? null,
    { pageNumber: actPage, pageSize: 15 },
    open && activeTab === 'activity' && canViewActivity,
  )

  if (!current) return null

  const formatDate = (iso?: string | null) =>
    iso ? formatLocalDate(iso, i18n.language) : '—'

  const formatDateTime = (iso: string) =>
    formatLocalDateTime(iso, i18n.language)

  const tabOptions: Array<{ value: DetailTab; label: string }> = [
    { value: 'overview', label: t('tabs.overview') },
    { value: 'limits', label: t('tabs.limits') },
  ]
  if (canViewFeatures) {
    tabOptions.push({ value: 'features', label: 'Features' })
  }
  if (canViewSubscribers) {
    tabOptions.push({ value: 'subscribers', label: t('tabs.subscribers') })
  }
  if (canViewActivity) {
    tabOptions.push({ value: 'activity', label: t('tabs.activity') })
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex h-[min(620px,90vh)] max-w-[calc(100%-2rem)] flex-col gap-0 overflow-hidden p-0 sm:max-w-[860px]">
        <DialogHeader className="shrink-0 border-b border-border px-6 py-4">
          <div className="flex items-start gap-3 pe-8">
            <div className="flex size-10 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary">
              <LayersIcon className="size-5" />
            </div>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <DialogTitle dir="auto" className="truncate">
                  {current.name}
                </DialogTitle>
                <Badge variant={current.isActive ? 'success' : 'muted'}>
                  {current.isActive ? t('active') : t('inactive')}
                </Badge>
              </div>
              <DialogDescription dir="auto" className="mt-1 line-clamp-2">
                {current.description || t('details.noDescription')}
              </DialogDescription>
            </div>
          </div>
        </DialogHeader>

        <div className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-2.5">
          <SegmentedControl<DetailTab>
            value={activeTab}
            onValueChange={setActiveTab}
            ariaLabel={t('planDetails')}
            asTabs
            fullWidth
            options={tabOptions}
          />
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto px-6 py-5">
          {activeTab === 'overview' && (
            <div className="space-y-5">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <div className="rounded-xl border border-border bg-card p-4 space-y-1">
                  <span className="text-xs text-muted-foreground">
                    {t('details.planId')}
                  </span>
                  <p className="font-semibold tabular-nums">#{current.id}</p>
                </div>
                <div className="rounded-xl border border-border bg-card p-4 space-y-1">
                  <span className="text-xs text-muted-foreground">
                    {t('details.currency')}
                  </span>
                  <p className="font-semibold">{current.currency}</p>
                </div>
                <div className="rounded-xl border border-border bg-card p-4 space-y-1">
                  <span className="text-xs text-muted-foreground">
                    {t('columns.createdAt')}
                  </span>
                  <p className="font-medium tabular-nums">
                    {formatDateTime(current.createdAt)}
                  </p>
                </div>
                <div className="rounded-xl border border-border bg-card p-4 space-y-1">
                  <span className="text-xs text-muted-foreground">
                    {t('details.updatedAt')}
                  </span>
                  <p className="font-medium tabular-nums">
                    {current.updatedAt ? formatDateTime(current.updatedAt) : '—'}
                  </p>
                </div>
              </div>

              <div className="space-y-2.5">
                <h4 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
                  {t('tabs.pricing')}
                </h4>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <div className="rounded-xl border border-border bg-card p-4">
                    <div className="flex items-center justify-between">
                      <span className="text-sm font-semibold">{t('monthly')}</span>
                      <Badge
                        variant={
                          current.monthlyPrice !== null ? 'success' : 'muted'
                        }
                      >
                        {current.monthlyPrice !== null
                          ? t('pricing.enabled')
                          : t('pricing.unavailable')}
                      </Badge>
                    </div>
                    <p className="mt-2 text-2xl font-bold tabular-nums">
                      {current.monthlyPrice === null
                        ? '—'
                        : current.monthlyPrice === 0
                          ? t('free')
                          : `${current.monthlyPrice.toLocaleString()} ${current.currency}`}
                    </p>
                  </div>

                  <div className="rounded-xl border border-border bg-card p-4">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-sm font-semibold">{t('yearly')}</span>
                      <div className="flex items-center gap-1.5">
                        {current.annualSavingsPercent !== null &&
                          current.annualSavingsPercent > 0 && (
                            <Badge variant="success" className="tabular-nums">
                              {t('pricing.savePercent', {
                                percent: Math.round(current.annualSavingsPercent),
                              })}
                            </Badge>
                          )}
                        <Badge
                          variant={
                            current.yearlyPrice !== null ? 'success' : 'muted'
                          }
                        >
                          {current.yearlyPrice !== null
                            ? t('pricing.enabled')
                            : t('pricing.unavailable')}
                        </Badge>
                      </div>
                    </div>
                    <p className="mt-2 text-2xl font-bold tabular-nums">
                      {current.yearlyPrice === null
                        ? '—'
                        : current.yearlyPrice === 0
                          ? t('free')
                          : `${current.yearlyPrice.toLocaleString()} ${current.currency}`}
                    </p>
                    {current.yearlyMonthlyEquivalent !== null &&
                      current.yearlyMonthlyEquivalent > 0 && (
                        <p className="mt-1 text-xs text-muted-foreground tabular-nums">
                          {t('monthlyEquivalent', {
                            amount: current.yearlyMonthlyEquivalent.toLocaleString(
                              undefined,
                              {
                                minimumFractionDigits: 2,
                                maximumFractionDigits: 2,
                              },
                            ),
                            currency: current.currency,
                          })}
                        </p>
                      )}
                  </div>
                </div>
              </div>
            </div>
          )}

          {activeTab === 'limits' && (
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              {ALL_LIMIT_LABELS.map(({ key, labelKey }) => {
                const value = current.limits[key]
                return (
                  <div
                    key={key}
                    className="flex flex-col justify-between rounded-xl border border-border bg-card p-4"
                  >
                    <span className="text-xs text-muted-foreground">
                      {t(labelKey)}
                    </span>
                    <div className="mt-2 flex items-center justify-between gap-2">
                      {value === null ? (
                        <Badge variant="success">{t('unlimited')}</Badge>
                      ) : value === 0 ? (
                        <Badge variant="muted" className="tabular-nums">
                          0 ({t('details.disabledLimit')})
                        </Badge>
                      ) : (
                        <span className="text-xl font-bold tabular-nums text-foreground">
                          {value.toLocaleString()}
                        </span>
                      )}
                    </div>
                  </div>
                )
              })}
            </div>
          )}

          {activeTab === 'subscribers' && canViewSubscribers && (
            <div className="space-y-4">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                <div className="rounded-xl border border-border bg-card p-3.5">
                  <span className="text-xs text-muted-foreground">
                    {t('details.totalHistoricalSubs')}
                  </span>
                  <p className="mt-1 text-xl font-bold tabular-nums">
                    {(current.totalSubscriptionsCount ?? 0).toLocaleString()}
                  </p>
                </div>
                <div className="rounded-xl border border-border bg-card p-3.5">
                  <span className="text-xs text-muted-foreground">
                    {t('details.activeSubs')}
                  </span>
                  <p className="mt-1 text-xl font-bold tabular-nums">
                    {(current.activeSubscribersCount ?? 0).toLocaleString()}
                  </p>
                </div>
                <div className="rounded-xl border border-border bg-card p-3.5">
                  <span className="text-xs text-muted-foreground">
                    {t('details.trialingSubs')}
                  </span>
                  <p className="mt-1 text-xl font-bold tabular-nums">
                    {(current.trialingSubscribersCount ?? 0).toLocaleString()}
                  </p>
                </div>
              </div>

              <div className="relative">
                <SearchIcon className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  value={subSearch}
                  onChange={(e) => {
                    setSubSearch(e.target.value)
                    setSubPage(1)
                  }}
                  placeholder={t('details.searchSubscribers')}
                  className="ps-9"
                />
              </div>

              {subscribersQuery.isLoading ? (
                <div className="flex justify-center py-8">
                  <Spinner className="size-6" />
                </div>
              ) : subscribersQuery.isError ? (
                <div className="rounded-lg border border-destructive/30 bg-destructive/5 p-6 text-center text-xs text-destructive">
                  {t('error.description')}
                </div>
              ) : !subscribersQuery.data ||
                subscribersQuery.data.items.length === 0 ? (
                <div className="rounded-lg border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
                  <UsersIcon className="mx-auto mb-2 size-8 opacity-50" />
                  {t('details.noSubscribers')}
                </div>
              ) : (
                <div className="space-y-2">
                  {subscribersQuery.data.items.map((sub) => (
                    <div
                      key={sub.subscriptionId}
                      className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-card p-3 text-xs"
                    >
                      <div className="min-w-0">
                        <p dir="auto" className="font-semibold text-foreground">
                          {sub.tenantName}
                        </p>
                        <p className="text-muted-foreground">
                          /{sub.tenantSlug} ·{' '}
                          {String(sub.billingCycle) === '2' ||
                          String(sub.billingCycle).toLowerCase() === 'yearly'
                            ? t('yearly')
                            : t('monthly')}{' '}
                          ·{' '}
                          <span className="tabular-nums">
                            {sub.agreedPrice.toLocaleString()} {sub.currency}
                          </span>
                        </p>
                      </div>
                      <div className="text-end">
                        <Badge variant="secondary">{String(sub.status)}</Badge>
                        <p className="mt-1 text-[11px] text-muted-foreground tabular-nums">
                          {formatDate(sub.startDate)} → {formatDate(sub.endDate)}
                        </p>
                      </div>
                    </div>
                  ))}

                  {subscribersQuery.data.totalPages > 1 && (
                    <div className="flex items-center justify-end gap-2 pt-2">
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={subPage <= 1}
                        onClick={() => setSubPage((p) => p - 1)}
                      >
                        {t('pagination.previous')}
                      </Button>
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={subPage >= subscribersQuery.data.totalPages}
                        onClick={() => setSubPage((p) => p + 1)}
                      >
                        {t('pagination.next')}
                      </Button>
                    </div>
                  )}
                </div>
              )}
            </div>
          )}

          {activeTab === 'features' && canViewFeatures && (
            <PlanEntitlementsTab fixedPlanId={current.id} />
          )}

          {activeTab === 'activity' && canViewActivity && (
            <div className="space-y-3">
              {activityQuery.isLoading ? (
                <div className="flex justify-center py-8">
                  <Spinner className="size-6" />
                </div>
              ) : activityQuery.isError ? (
                <div className="rounded-lg border border-destructive/30 bg-destructive/5 p-6 text-center text-xs text-destructive">
                  {t('error.description')}
                </div>
              ) : !activityQuery.data || activityQuery.data.items.length === 0 ? (
                <div className="rounded-lg border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
                  <ActivityIcon className="mx-auto mb-2 size-8 opacity-50" />
                  {t('details.noActivity')}
                </div>
              ) : (
                <div className="space-y-2">
                  {activityQuery.data.items.map((item) => (
                    <div
                      key={item.id}
                      className="rounded-lg border border-border bg-card p-3 text-xs"
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div className="flex flex-wrap items-center gap-2">
                          <Badge variant="outline">
                            {item.actionLabel || item.action}
                          </Badge>
                          {item.eventTitle && (
                            <span className="font-semibold text-foreground">
                              {item.eventTitle}
                            </span>
                          )}
                        </div>
                        <span className="text-muted-foreground tabular-nums">
                          {formatDateTime(item.createdAt)}
                        </span>
                      </div>
                      <p className="mt-1.5 text-muted-foreground">
                        {item.actorName || item.actorEmail || t('details.systemActor')}
                      </p>
                      {item.changes && item.changes.length > 0 ? (
                        <div className="mt-2">
                          <HistoryChangeList changes={item.changes} compact />
                        </div>
                      ) : (item.previousValuesJson || item.newValuesJson) && (
                        <div className="mt-2 grid grid-cols-1 gap-2 sm:grid-cols-2">
                          {item.previousValuesJson && (
                            <pre className="overflow-x-auto rounded bg-muted/50 p-2 text-[11px] text-muted-foreground">
                              {item.previousValuesJson}
                            </pre>
                          )}
                          {item.newValuesJson && (
                            <pre className="overflow-x-auto rounded bg-muted/50 p-2 text-[11px] text-foreground">
                              {item.newValuesJson}
                            </pre>
                          )}
                        </div>
                      )}
                    </div>
                  ))}

                  {activityQuery.data.totalPages > 1 && (
                    <div className="flex items-center justify-end gap-2 pt-2">
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={actPage <= 1}
                        onClick={() => setActPage((p) => p - 1)}
                      >
                        {t('pagination.previous')}
                      </Button>
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={actPage >= activityQuery.data.totalPages}
                        onClick={() => setActPage((p) => p + 1)}
                      >
                        {t('pagination.next')}
                      </Button>
                    </div>
                  )}
                </div>
              )}
            </div>
          )}
        </div>
      </DialogContent>
    </Dialog>
  )
}
