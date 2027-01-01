import * as React from 'react'
import { Building2Icon, ClockIcon, ShieldAlertIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback, AvatarImage } from '#/components/ui/avatar'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Skeleton } from '#/components/ui/skeleton'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import { useFeaturesRegistry } from '#/feature/features/hooks/use-features'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  QuotaStatusBadge,
  SubscriptionStatusBadge,
} from '#/feature/tenants/components/TenantStatusBadges'
import { normalizeBillingCycle } from '#/feature/tenants/types/tenant-types'
import { formatLocalDate, formatLocalDateTime } from '#/lib/date-format'
import {
  useSubscriptionActivity,
  useSubscriptionDetail,
} from '../hooks/use-subscriptions'

type DetailTab = 'overview' | 'limits' | 'history' | 'activity'

interface SubscriptionDetailDialogProps {
  subscriptionId: string | null
  open: boolean
  onOpenChange: (open: boolean) => void
  canViewUsage: boolean
  canViewHistory: boolean
  canViewActivity: boolean
}

export function SubscriptionDetailDialog({
  subscriptionId,
  open,
  onOpenChange,
  canViewUsage,
  canViewHistory,
  canViewActivity,
}: SubscriptionDetailDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const canViewFeatures = useHasPlatformPermission('Platform.Features.View')
  const { data: registryFeatures = [] } = useFeaturesRegistry({}, open && canViewFeatures)
  const featureNameByKey = React.useMemo(
    () => new Map(registryFeatures.map((f) => [f.key, f.name])),
    [registryFeatures],
  )
  const [lastId, setLastId] = React.useState<string | null>(null)
  React.useEffect(() => {
    if (subscriptionId) setLastId(subscriptionId)
  }, [subscriptionId])
  const activeId = subscriptionId ?? lastId

  const [tab, setTab] = React.useState<DetailTab>('overview')
  const [activityPage, setActivityPage] = React.useState(1)

  React.useEffect(() => {
    if (open) {
      setTab('overview')
      setActivityPage(1)
    }
  }, [open, activeId])

  const detailQuery = useSubscriptionDetail(activeId, open)
  const detail = detailQuery.data

  const activityQuery = useSubscriptionActivity(
    activeId,
    activityPage,
    15,
    open && canViewActivity && tab === 'activity',
  )

  useIntentionalViewTracking(
    open && Boolean(detail),
    detail
      ? {
          moduleKey: 'subscriptions',
          entityType: 'TenantSubscription',
          entityId: detail.id,
          resourceName: `${detail.tenantName} — ${detail.planName}`,
          tenantId: detail.tenantId,
        }
      : null,
    detail?.id ?? null,
  )

  const tabItems = React.useMemo(() => {
    const items: Array<{ value: DetailTab; label: string }> = [
      { value: 'overview', label: t('details.tabs.overview') },
    ]
    if (canViewUsage) {
      items.push({ value: 'limits', label: t('details.tabs.limits') })
    }
    if (canViewHistory) {
      items.push({ value: 'history', label: t('details.tabs.history') })
    }
    if (canViewActivity) {
      items.push({ value: 'activity', label: t('details.tabs.activity') })
    }
    return items
  }, [canViewUsage, canViewHistory, canViewActivity, t])

  const periodProgress = React.useMemo(() => {
    if (!detail) return { percent: 0, daysLeft: 0 }
    const start = new Date(detail.startDate).getTime()
    const end = new Date(
      detail.status === 'Trialing' && detail.trialEndsAt
        ? detail.trialEndsAt
        : detail.endDate,
    ).getTime()
    const now = Date.now()
    if (end <= start) return { percent: 100, daysLeft: 0 }
    const pct = Math.min(100, Math.max(0, ((now - start) / (end - start)) * 100))
    const daysLeft = Math.max(0, Math.ceil((end - now) / 86_400_000))
    return { percent: Math.round(pct), daysLeft }
  }, [detail])

  return (
    <Dialog
      open={open}
      onOpenChange={onOpenChange}
      onOpenChangeComplete={(next) => {
        if (!next) setLastId(null)
      }}
    >
      <DialogContent className="flex h-[min(88dvh,700px)] max-h-[88dvh] flex-col gap-0 overflow-hidden p-0 sm:max-w-[980px]">
        <DialogHeader className="shrink-0 border-b border-border/70 px-6 py-4">
          <div className="flex items-center justify-between gap-3 pe-8">
            <div className="flex min-w-0 items-center gap-3">
              <Avatar className="size-10 rounded-lg border border-border/60">
                {detail?.tenantLogoUrl ? (
                  <AvatarImage src={detail.tenantLogoUrl} alt={detail.tenantName} />
                ) : null}
                <AvatarFallback className="rounded-lg bg-primary/10 text-primary">
                  {detail?.tenantName ? (
                    detail.tenantName.slice(0, 2).toUpperCase()
                  ) : (
                    <Building2Icon className="size-4" />
                  )}
                </AvatarFallback>
              </Avatar>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <DialogTitle className="truncate text-base">
                    {detail?.tenantName ?? '—'}
                  </DialogTitle>
                  {detail ? (
                    <SubscriptionStatusBadge status={detail.status} />
                  ) : null}
                  {detail?.cancelAtPeriodEnd ? (
                    <Badge variant="warning">
                      {t('badges.scheduledCancellation', {
                        date: formatLocalDate(
                          detail.scheduledCancellationEffectiveAt ?? detail.endDate,
                          i18n.language,
                        ),
                      })}
                    </Badge>
                  ) : null}
                </div>
                <DialogDescription className="truncate text-xs">
                  {detail ? `${detail.planName} · ${t(`cycles.${normalizeBillingCycle(detail.billingCycle) ?? 'Monthly'}`)}` : ''}
                </DialogDescription>
              </div>
            </div>
          </div>

          {tabItems.length > 1 ? (
            <div className="pt-3">
              <SegmentedControl
                asTabs
                value={tab}
                onValueChange={(v) => setTab(v)}
                ariaLabel={t('details.tabs.overview')}
                className="w-full"
                options={tabItems}
              />
            </div>
          ) : null}
        </DialogHeader>

        <div className="min-h-0 flex-1 overflow-y-auto px-6 py-5">
          {detailQuery.isLoading ? (
            <div className="space-y-3">
              <Skeleton className="h-24 w-full" />
              <Skeleton className="h-36 w-full" />
            </div>
          ) : detail ? (
            <>
              {tab === 'overview' ? (
                <div className="space-y-5">
                  {detail.cancelAtPeriodEnd ? (
                    <div className="flex items-start gap-3 rounded-lg border border-amber-500/35 bg-amber-500/10 p-3.5 text-sm">
                      <ShieldAlertIcon className="mt-0.5 size-4 shrink-0 text-amber-600" />
                      <div>
                        <div className="font-medium">
                          {t('details.overview.scheduledCancellationTitle')}
                        </div>
                        <p className="mt-0.5 text-xs text-muted-foreground">
                          {t('details.overview.scheduledCancellationDesc', {
                            date: formatLocalDateTime(
                              detail.scheduledCancellationEffectiveAt ?? detail.endDate,
                              i18n.language,
                            ),
                          })}
                        </p>
                        {detail.scheduledCancellationReason ? (
                          <p className="mt-1 text-xs">
                            <span className="text-muted-foreground">
                              {t('details.overview.cancellationReason')}:{' '}
                            </span>
                            {detail.scheduledCancellationReason}
                          </p>
                        ) : null}
                      </div>
                    </div>
                  ) : null}

                  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
                    <InfoField
                      label={t('details.overview.subscriptionId')}
                      value={<span dir="ltr" className="font-mono text-xs">{detail.id}</span>}
                    />
                    <InfoField
                      label={t('details.overview.company')}
                      value={detail.tenantName}
                    />
                    <InfoField
                      label={t('details.overview.plan')}
                      value={
                        <span className="flex items-center gap-1.5">
                          {detail.planName}
                          {!detail.planIsActive ? (
                            <Badge variant="muted">{t('badges.inactivePlan')}</Badge>
                          ) : null}
                        </span>
                      }
                    />
                    <InfoField
                      label={t('details.overview.agreedPrice')}
                      value={
                        <div>
                          <span className="font-semibold tabular-nums">
                            {new Intl.NumberFormat(i18n.language).format(detail.agreedPrice)}{' '}
                            {detail.currency}
                          </span>
                          <p className="mt-0.5 text-[11px] text-muted-foreground">
                            {t('details.overview.priceNote')}
                          </p>
                        </div>
                      }
                    />
                    <InfoField
                      label={t('details.overview.billingCycle')}
                      value={t(`cycles.${normalizeBillingCycle(detail.billingCycle) ?? 'Monthly'}`)}
                    />
                    <InfoField
                      label={t('details.overview.accessMode')}
                      value={
                        <Badge
                          variant={
                            detail.effectiveAccessMode === 'Normal'
                              ? 'success'
                              : detail.effectiveAccessMode === 'Restricted'
                                ? 'warning'
                                : 'destructive'
                          }
                        >
                          {t(`accessModes.${detail.effectiveAccessMode}`)}
                        </Badge>
                      }
                    />
                    <InfoField
                      label={t('details.overview.periodStart')}
                      value={formatLocalDateTime(detail.startDate, i18n.language)}
                    />
                    <InfoField
                      label={t('details.overview.periodEnd')}
                      value={formatLocalDateTime(detail.endDate, i18n.language)}
                    />
                    <InfoField
                      label={t('details.overview.trialEndsAt')}
                      value={
                        detail.trialEndsAt
                          ? formatLocalDateTime(detail.trialEndsAt, i18n.language)
                          : t('details.overview.notApplicable')
                      }
                    />
                    <InfoField
                      label={t('details.overview.autoRenew')}
                      value={
                        <div>
                          <Badge variant={detail.autoRenew ? 'info' : 'muted'}>
                            {detail.autoRenew
                              ? t('badges.autoRenewOn')
                              : t('badges.autoRenewOff')}
                          </Badge>
                          <p className="mt-0.5 text-[11px] text-muted-foreground">
                            {t('badges.autoRenewCollectionNote')}
                          </p>
                        </div>
                      }
                    />
                    <InfoField
                      label={t('details.overview.nextRenewalEligibleAt')}
                      value={
                        detail.nextRenewalEligibleAt
                          ? formatLocalDateTime(detail.nextRenewalEligibleAt, i18n.language)
                          : t('details.overview.notApplicable')
                      }
                    />
                    <InfoField
                      label={t('details.overview.wasTrial')}
                      value={
                        detail.wasTrial
                          ? t('details.overview.yes')
                          : t('details.overview.no')
                      }
                    />
                    <InfoField
                      label={t('details.overview.createdAt')}
                      value={formatLocalDateTime(detail.createdAt, i18n.language)}
                    />
                    <InfoField
                      label={t('details.overview.updatedAt')}
                      value={
                        detail.updatedAt
                          ? formatLocalDateTime(detail.updatedAt, i18n.language)
                          : '—'
                      }
                    />
                  </div>

                  {detail.entitledFeatureKeys && detail.entitledFeatureKeys.length > 0 && (
                    <div className="rounded-lg border border-border/70 p-4">
                      <div className="mb-2 text-xs font-medium text-muted-foreground">
                        Contracted Feature Entitlements
                      </div>
                      <div className="flex flex-wrap gap-1.5">
                        {detail.entitledFeatureKeys.map((fk) => (
                          <Badge key={fk} variant="outline" className="text-xs">
                            {featureNameByKey.get(fk) ?? fk}
                          </Badge>
                        ))}
                      </div>
                    </div>
                  )}

                  <div className="rounded-lg border border-border/70 p-4">
                    <div className="flex items-center justify-between text-xs font-medium">
                      <span>{t('details.overview.periodProgress')}</span>
                      <span className="tabular-nums text-muted-foreground">
                        {periodProgress.daysLeft > 0
                          ? t('details.overview.daysRemaining', {
                              count: periodProgress.daysLeft,
                            })
                          : t('details.overview.expiredLabel')}
                      </span>
                    </div>
                    <div className="mt-2 h-2 w-full overflow-hidden rounded-full bg-muted">
                      <div
                        className="h-full rounded-full bg-primary transition-all"
                        style={{ width: `${periodProgress.percent}%` }}
                      />
                    </div>
                  </div>
                </div>
              ) : null}

              {tab === 'limits' && canViewUsage ? (
                <div className="space-y-3">
                  <h4 className="text-sm font-medium">{t('details.limits.title')}</h4>
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
                    {(detail.usage?.metrics ?? []).map((metric) => {
                      const pct =
                        metric.isSupported &&
                        !metric.isUnlimited &&
                        metric.limit &&
                        metric.limit > 0 &&
                        metric.used != null
                          ? Math.min(100, Math.round((metric.used / metric.limit) * 100))
                          : 0

                      return (
                        <div
                          key={metric.key}
                          className="rounded-lg border border-border/70 p-3.5"
                        >
                          <div className="flex items-center justify-between gap-2">
                            <span className="text-xs font-medium text-muted-foreground">
                              {t(`details.limits.keys.${metric.key}`)}
                            </span>
                            <QuotaStatusBadge status={metric.status} />
                          </div>
                          <div className="mt-2 text-sm font-semibold tabular-nums">
                            {!metric.isSupported ? (
                              <span className="text-xs font-normal text-muted-foreground">
                                {metric.limit === null
                                  ? `${t('details.limits.unlimited')} · ${t('details.limits.unavailable')}`
                                  : `${metric.limit} · ${t('details.limits.unavailable')}`}
                              </span>
                            ) : metric.isUnlimited ? (
                              <span>
                                {metric.used ?? 0} / {t('details.limits.unlimited')}
                              </span>
                            ) : (
                              <span>
                                {t('details.limits.usedOfLimit', {
                                  used: metric.used ?? 0,
                                  limit: metric.limit ?? 0,
                                })}
                              </span>
                            )}
                          </div>
                          {metric.isSupported && !metric.isUnlimited && metric.limit ? (
                            <div className="mt-2 h-1.5 w-full overflow-hidden rounded-full bg-muted">
                              <div
                                className={`h-full rounded-full ${
                                  metric.status === 'OverLimit' || metric.status === 'AtLimit'
                                    ? 'bg-destructive'
                                    : metric.status === 'NearLimit'
                                      ? 'bg-amber-500'
                                      : 'bg-primary'
                                }`}
                                style={{ width: `${pct}%` }}
                              />
                            </div>
                          ) : null}
                          {metric.status === 'OverLimit' ? (
                            <p className="mt-2 text-[11px] text-destructive">
                              {t('details.limits.overLimitWarning')}
                            </p>
                          ) : null}
                        </div>
                      )
                    })}
                  </div>
                </div>
              ) : null}

              {tab === 'history' && canViewHistory ? (
                <div className="space-y-3">
                  {!detail.termHistory || detail.termHistory.length === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">
                      {t('details.history.empty')}
                    </p>
                  ) : (
                    detail.termHistory.map((item) => (
                      <div
                        key={item.id}
                        className="rounded-lg border border-border/70 p-4 text-sm"
                      >
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <div className="flex items-center gap-2">
                            <Badge variant="outline">
                              {t(`details.history.changeTypes.${item.changeType}`, {
                                defaultValue: item.changeType,
                              })}
                            </Badge>
                            <span className="font-medium">{item.planName}</span>
                          </div>
                          <span className="font-semibold tabular-nums">
                            {new Intl.NumberFormat(i18n.language).format(item.agreedPrice)}{' '}
                            {item.currency} /{' '}
                            {t(`cycles.${normalizeBillingCycle(item.billingCycle) ?? 'Monthly'}`)}
                          </span>
                        </div>
                        <div className="mt-2 grid grid-cols-1 gap-2 text-xs text-muted-foreground sm:grid-cols-3">
                          <div>
                            {t('details.history.period')}:{' '}
                            <span className="text-foreground">
                              {formatLocalDate(item.periodStartDate, i18n.language)} →{' '}
                              {formatLocalDate(item.periodEndDate, i18n.language)}
                            </span>
                          </div>
                          <div>
                            {t('details.history.captured')}:{' '}
                            <span className="text-foreground">
                              {formatLocalDateTime(item.termsCapturedAt, i18n.language)}
                            </span>
                          </div>
                          <div>
                            {t('details.history.superseded')}:{' '}
                            <span className="text-foreground">
                              {formatLocalDateTime(item.supersededAt, i18n.language)}
                            </span>
                          </div>
                        </div>
                        {item.reason ? (
                          <p className="mt-2 text-xs text-muted-foreground">
                            {t('details.history.reason')}: {item.reason}
                          </p>
                        ) : null}
                      </div>
                    ))
                  )}
                </div>
              ) : null}

              {tab === 'activity' && canViewActivity ? (
                <div className="space-y-3">
                  {activityQuery.isLoading ? (
                    <Skeleton className="h-32 w-full" />
                  ) : (activityQuery.data?.items.length ?? 0) === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">
                      {t('details.activity.empty')}
                    </p>
                  ) : (
                    <>
                      {activityQuery.data!.items.map((act) => (
                        <div
                          key={act.id}
                          className="rounded-lg border border-border/70 p-3.5 text-sm"
                        >
                          <div className="flex flex-wrap items-center justify-between gap-2">
                            <div className="flex items-center gap-2">
                              <Badge variant="outline">{act.actionLabel}</Badge>
                              <span className="font-medium">{act.eventTitle}</span>
                            </div>
                            <span className="flex items-center gap-1 text-xs text-muted-foreground">
                              <ClockIcon className="size-3.5" />
                              {formatLocalDateTime(act.createdAt, i18n.language)}
                            </span>
                          </div>
                          <div className="mt-1.5 text-xs text-muted-foreground">
                            {act.isSystemActor
                              ? t('details.activity.systemActor')
                              : act.actorName}
                            {act.actorEmail ? ` (${act.actorEmail})` : ''}
                          </div>
                          {act.reason ? (
                            <p className="mt-1 text-xs text-muted-foreground">
                              {t('details.activity.reason')}: {act.reason}
                            </p>
                          ) : null}
                        </div>
                      ))}

                      {activityQuery.data!.totalPages > 1 ? (
                        <div className="flex items-center justify-end gap-2 pt-2">
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={!activityQuery.data!.hasPreviousPage}
                            onClick={() => setActivityPage((p) => Math.max(1, p - 1))}
                          >
                            Prev
                          </Button>
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={!activityQuery.data!.hasNextPage}
                            onClick={() => setActivityPage((p) => p + 1)}
                          >
                            Next
                          </Button>
                        </div>
                      ) : null}
                    </>
                  )}
                </div>
              ) : null}
            </>
          ) : null}
        </div>
      </DialogContent>
    </Dialog>
  )
}

function InfoField({
  label,
  value,
}: {
  label: string
  value: React.ReactNode
}) {
  return (
    <div className="rounded-lg border border-border/60 bg-card/50 p-3">
      <div className="text-xs text-muted-foreground">{label}</div>
      <div className="mt-1 text-sm font-medium">{value}</div>
    </div>
  )
}
