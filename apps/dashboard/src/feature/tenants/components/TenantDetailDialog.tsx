import * as React from 'react'
import { Building2Icon } from 'lucide-react'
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
import { FeatureAccessModeBadge } from '#/feature/features/components/FeatureStatusBadges'
import { useTenantEffectiveFeatures } from '#/feature/features/hooks/use-features'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { formatLocalDate, formatLocalDateTime } from '#/lib/date-format'
import { useTenant, useTenantActivity } from '../hooks/use-tenants'
import {
  QuotaStatusBadge,
  SubscriptionStatusBadge,
  TenantStatusBadge,
} from './TenantStatusBadges'

type DetailTab = 'overview' | 'members' | 'subscription' | 'usage' | 'features' | 'activity'

interface TenantDetailDialogProps {
  tenantId: string | null
  open: boolean
  onOpenChange: (open: boolean) => void
  canViewMembers: boolean
  canViewUsage: boolean
  canViewActivity: boolean
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'CO'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[1][0]}`.toUpperCase()
}

export function TenantDetailDialog({
  tenantId,
  open,
  onOpenChange,
  canViewMembers,
  canViewUsage,
  canViewActivity,
}: TenantDetailDialogProps) {
  const { t, i18n } = useTranslation('tenants')
  const canViewFeatures = useHasPlatformPermission('Platform.Features.View')
  const [tab, setTab] = React.useState<DetailTab>('overview')
  const [activityPage, setActivityPage] = React.useState(1)
  const [lastTenantId, setLastTenantId] = React.useState<string | null>(tenantId)

  if (open && tenantId && tenantId !== lastTenantId) {
    setLastTenantId(tenantId)
  }

  const activeId = open ? tenantId : lastTenantId
  const { data: detail, isLoading, isError, refetch } = useTenant(activeId, Boolean(activeId))
  const {
    data: activityData,
    isLoading: isActivityLoading,
  } = useTenantActivity(
    activeId,
    activityPage,
    open && tab === 'activity' && canViewActivity && Boolean(activeId),
  )

  React.useEffect(() => {
    if (open) {
      setTab('overview')
      setActivityPage(1)
    }
  }, [open, tenantId])

  const { data: featuresOverview, isLoading: isFeaturesLoading } =
    useTenantEffectiveFeatures(
      activeId,
      null,
      open && tab === 'features' && canViewFeatures && Boolean(activeId),
    )

  useIntentionalViewTracking(
    open && Boolean(detail),
    detail
      ? {
          moduleKey: 'tenants',
          entityType: 'Tenant',
          entityId: detail.id,
          resourceName: detail.name,
          tenantId: detail.id,
        }
      : null,
    open && detail ? `tenant-detail:${detail.id}` : null,
  )

  const tabOptions = [
    { value: 'overview', label: t('details.tabs.overview') },
    ...(canViewMembers
      ? [{ value: 'members', label: t('details.tabs.members') }]
      : []),
    { value: 'subscription', label: t('details.tabs.subscription') },
    ...(canViewUsage ? [{ value: 'usage', label: t('details.tabs.usage') }] : []),
    ...(canViewFeatures ? [{ value: 'features', label: 'Features' }] : []),
    ...(canViewActivity
      ? [{ value: 'activity', label: t('details.tabs.activity') }]
      : []),
  ]

  return (
    <Dialog
      open={open}
      onOpenChange={onOpenChange}
      onOpenChangeComplete={(next) => {
        if (!next) setLastTenantId(null)
      }}
    >
      <DialogContent className="flex h-[min(88dvh,700px)] max-h-[88dvh] w-[min(96vw,980px)] max-w-[min(96vw,980px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg sm:max-w-[min(96vw,980px)]">
        <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
          <div className="flex flex-wrap items-center gap-3">
            <Avatar className="size-11 shrink-0 rounded-xl border border-border">
              {detail?.logoUrl && (
                <AvatarImage
                  src={detail.logoUrl}
                  alt={detail.name}
                  className="object-cover"
                />
              )}
              <AvatarFallback className="rounded-xl bg-primary/10 text-sm font-bold text-primary">
                {detail ? getInitials(detail.name) : <Building2Icon className="size-5" />}
              </AvatarFallback>
            </Avatar>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <DialogTitle className="truncate text-base font-bold sm:text-lg">
                  {detail ? detail.name : t('details.title')}
                </DialogTitle>
                {detail && (
                  <>
                    <TenantStatusBadge
                      status={detail.status}
                      isDeleted={detail.isDeleted}
                    />
                    <Badge variant="outline">
                      {t(`categories.${detail.category}`)}
                    </Badge>
                  </>
                )}
              </div>
              <DialogDescription className="mt-0.5 text-xs text-muted-foreground">
                {detail ? `/${detail.slug}` : t('details.title')}
              </DialogDescription>
            </div>
          </div>

          <div className="mt-3 overflow-x-auto">
            <SegmentedControl
              asTabs
              ariaLabel={t('details.title')}
              value={tab}
              onValueChange={(v) => setTab(v as DetailTab)}
              options={tabOptions}
            />
          </div>
        </DialogHeader>

        <div className="min-h-0 flex-1 overflow-y-auto px-6 py-5">
          {isLoading && (
            <div className="space-y-4">
              <Skeleton className="h-24 w-full rounded-xl" />
              <Skeleton className="h-36 w-full rounded-xl" />
            </div>
          )}

          {isError && !detail && (
            <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-border py-12 text-center">
              <p className="text-sm font-semibold text-foreground">
                {t('states.errorTitle')}
              </p>
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="mt-3"
                onClick={() => void refetch()}
              >
                {t('actions.retry')}
              </Button>
            </div>
          )}

          {detail && tab === 'overview' && (
            <div className="space-y-4">
              {detail.suspensionReason && (
                <div className="rounded-xl border border-destructive/30 bg-destructive/10 p-3.5 text-xs">
                  <div className="font-semibold text-foreground">
                    {t('details.fields.suspensionReason')}
                  </div>
                  <div className="mt-1 text-muted-foreground">
                    {detail.suspensionReason}
                  </div>
                </div>
              )}

              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.contactEmail')}
                  </div>
                  <div className="mt-1 font-medium text-foreground">
                    {detail.contactEmail ?? t('details.fields.restricted')}
                  </div>
                </div>

                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.contactPhone')}
                  </div>
                  <div className="mt-1 font-medium text-foreground" dir="ltr">
                    {detail.contactPhone ?? t('details.fields.restricted')}
                  </div>
                </div>

                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.headquartersAddress')}
                  </div>
                  <div className="mt-1 font-medium text-foreground">
                    {detail.headquartersAddress || t('details.fields.unavailable')}
                  </div>
                </div>

                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.websiteUrl')}
                  </div>
                  <div className="mt-1 truncate font-medium text-foreground" dir="ltr">
                    {detail.websiteUrl || t('details.fields.unavailable')}
                  </div>
                </div>

                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.creationSource')}
                  </div>
                  <div className="mt-1 font-medium text-foreground">
                    {t(`sources.${detail.creationSource}`)}
                  </div>
                </div>

                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.region')}
                  </div>
                  <div className="mt-1 font-medium text-foreground" dir="ltr">
                    {detail.countryCode} · {detail.defaultLanguage} · {detail.timeZone} · {detail.currency}
                  </div>
                </div>

                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.createdAt')}
                  </div>
                  <div className="mt-1 font-medium text-foreground tabular-nums">
                    {formatLocalDateTime(detail.createdAt, i18n.language)}
                  </div>
                </div>

                {detail.deletedAt && (
                  <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                    <div className="text-xs text-muted-foreground">
                      {t('details.fields.deletedAt')}
                    </div>
                    <div className="mt-1 font-medium text-foreground tabular-nums">
                      {formatLocalDateTime(detail.deletedAt, i18n.language)}
                    </div>
                  </div>
                )}
              </div>

              {detail.description && (
                <div className="rounded-xl border border-border bg-surface-subtle/30 p-3.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('details.fields.description')}
                  </div>
                  <div className="mt-1 whitespace-pre-wrap text-foreground">
                    {detail.description}
                  </div>
                </div>
              )}
            </div>
          )}

          {detail && tab === 'members' && canViewMembers && (
            <div className="space-y-2.5">
              {detail.members.length === 0 ? (
                <div className="rounded-xl border border-dashed border-border py-10 text-center text-sm text-muted-foreground">
                  {t('details.fields.noMembers')}
                </div>
              ) : (
                detail.members.map((m) => (
                  <div
                    key={m.id}
                    className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-surface-subtle/20 p-3.5"
                  >
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-semibold text-foreground">
                          {m.fullName}
                        </span>
                        <Badge variant={m.role === 'Owner' ? 'info' : 'outline'}>
                          {t(`roles.${m.role}`)}
                        </Badge>
                        {m.hasPendingInvitation ? (
                          <Badge variant="warning">
                            {t('details.fields.pendingInvitation')}
                          </Badge>
                        ) : (
                          <Badge variant={m.isActive ? 'success' : 'muted'}>
                            {m.isActive
                              ? t('details.fields.active')
                              : t('details.fields.inactive')}
                          </Badge>
                        )}
                      </div>
                      <div className="mt-1 text-xs text-muted-foreground">
                        {m.email ?? t('details.fields.restricted')}
                        {m.jobTitle ? ` · ${m.jobTitle}` : ''}
                      </div>
                    </div>
                    <div className="text-xs text-muted-foreground tabular-nums">
                      {formatLocalDate(m.joinedAt, i18n.language)}
                    </div>
                  </div>
                ))
              )}
            </div>
          )}

          {detail && tab === 'subscription' && (
            <div className="space-y-4">
              {!detail.currentSubscription ? (
                <div className="rounded-xl border border-dashed border-border py-10 text-center text-sm text-muted-foreground">
                  {t('details.fields.noSubscription')}
                </div>
              ) : (
                <div className="rounded-xl border border-border bg-surface-subtle/30 p-4 space-y-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="text-base font-bold text-foreground">
                      {detail.currentSubscription.planName}
                    </div>
                    <div className="flex flex-wrap items-center gap-1.5">
                      <SubscriptionStatusBadge
                        status={detail.currentSubscription.status}
                      />
                      {detail.currentSubscription.cancelAtPeriodEnd && (
                        <Badge variant="warning">
                          {formatLocalDate(
                            detail.currentSubscription.scheduledCancellationEffectiveAt ??
                              detail.currentSubscription.endDate,
                            i18n.language,
                          )}
                        </Badge>
                      )}
                    </div>
                  </div>
                  <div className="grid grid-cols-1 gap-3 text-sm sm:grid-cols-3">
                    <div>
                      <div className="text-xs text-muted-foreground">
                        {t('details.fields.agreedPrice')}
                      </div>
                      <div className="font-semibold tabular-nums">
                        {detail.currentSubscription.price}{' '}
                        {detail.currentSubscription.currency ?? 'EGP'} (
                        {t(`cycles.${detail.currentSubscription.billingCycle}`)})
                      </div>
                    </div>
                    <div>
                      <div className="text-xs text-muted-foreground">
                        {t('details.fields.period')}
                      </div>
                      <div className="font-medium tabular-nums">
                        {formatLocalDate(
                          detail.currentSubscription.startDate,
                          i18n.language,
                        )}{' '}
                        →{' '}
                        {formatLocalDate(
                          detail.currentSubscription.endDate,
                          i18n.language,
                        )}
                      </div>
                    </div>
                    <div>
                      <div className="text-xs text-muted-foreground">
                        {t('details.fields.autoRenew')}
                      </div>
                      <div className="font-medium">
                        {detail.currentSubscription.autoRenew
                          ? t('details.fields.yes')
                          : t('details.fields.no')}
                      </div>
                    </div>
                  </div>

                  {detail.currentSubscription.cancellationReason && (
                    <div className="rounded-lg border border-destructive/30 bg-destructive/10 px-3 py-2 text-xs">
                      <span className="font-semibold">
                        {t('details.fields.cancellationReason')}:{' '}
                      </span>
                      {detail.currentSubscription.cancellationReason}
                    </div>
                  )}
                </div>
              )}

              {detail.subscriptions.length > 1 && (
                <div className="space-y-2">
                  <h4 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                    {t('details.fields.historyTitle')}
                  </h4>
                  {detail.subscriptions.slice(1).map((sub) => (
                    <div
                      key={sub.id}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border px-3.5 py-2.5 text-xs"
                    >
                      <div className="font-medium">
                        {sub.planName} · {sub.price} {sub.currency ?? 'EGP'}
                      </div>
                      <div className="flex items-center gap-2">
                        <span className="text-muted-foreground tabular-nums">
                          {formatLocalDate(sub.startDate, i18n.language)} →{' '}
                          {formatLocalDate(sub.endDate, i18n.language)}
                        </span>
                        <SubscriptionStatusBadge status={sub.status} />
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          )}

          {detail && tab === 'usage' && canViewUsage && (
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              {(detail.usage?.metrics ?? []).map((metric) => {
                const pct =
                  metric.isSupported &&
                  !metric.isUnlimited &&
                  typeof metric.used === 'number' &&
                  typeof metric.limit === 'number' &&
                  metric.limit > 0
                    ? Math.min(100, Math.round((metric.used / metric.limit) * 100))
                    : 0

                return (
                  <div
                    key={metric.key}
                    className="rounded-xl border border-border bg-surface-subtle/20 p-3.5 space-y-2"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-sm font-medium text-foreground">
                        {t(`details.quota.${metric.key}`)}
                      </span>
                      <QuotaStatusBadge status={metric.status} />
                    </div>

                    {!metric.isSupported ? (
                      <div className="text-xs text-muted-foreground">
                        {t('details.quota.notSupported')}
                        {typeof metric.limit === 'number' &&
                          ` (${t('details.quota.statuses.Normal')}: ${metric.limit})`}
                      </div>
                    ) : metric.isUnlimited ? (
                      <div className="text-xs text-muted-foreground tabular-nums">
                        {metric.used ?? 0} / {t('details.quota.unlimited')}
                      </div>
                    ) : (
                      <>
                        <div className="flex items-center justify-between text-xs text-muted-foreground tabular-nums">
                          <span>
                            {t('details.quota.usedOf', {
                              used: metric.used ?? 0,
                              limit: metric.limit ?? 0,
                            })}
                          </span>
                          <span>
                            {t('details.quota.remaining', {
                              count: metric.remaining ?? 0,
                            })}
                          </span>
                        </div>
                        <div className="h-2 w-full overflow-hidden rounded-full bg-muted">
                          <div
                            className="h-full rounded-full bg-primary transition-all"
                            style={{ width: `${pct}%` }}
                          />
                        </div>
                      </>
                    )}
                  </div>
                )
              })}
            </div>
          )}

          {detail && tab === 'features' && canViewFeatures && (
            <div className="space-y-3">
              {isFeaturesLoading ? (
                <Skeleton className="h-32 w-full" />
              ) : (
                <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                  {(featuresOverview?.features ?? []).map((f) => (
                    <div
                      key={f.featureKey}
                      className="rounded-xl border border-border bg-surface-subtle/20 p-3 text-sm"
                    >
                      <div className="flex items-center justify-between gap-2">
                        <span className="font-medium text-foreground">
                          {f.featureName}
                        </span>
                        <FeatureAccessModeBadge mode={f.effectiveAccessMode} />
                      </div>
                      <p className="mt-1 text-xs text-muted-foreground">
                        {f.reasonMessage}
                      </p>
                      <div className="mt-1.5 flex flex-wrap gap-1.5">
                        {f.hasContractualEntitlement && (
                          <Badge variant="outline">Contractual</Badge>
                        )}
                        {f.isEnabledByOverride && (
                          <Badge variant="info">Override</Badge>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          )}

          {detail && tab === 'activity' && canViewActivity && (
            <div className="space-y-3">
              {isActivityLoading ? (
                <div className="space-y-2">
                  <Skeleton className="h-16 w-full rounded-xl" />
                  <Skeleton className="h-16 w-full rounded-xl" />
                </div>
              ) : (activityData?.items.length ?? 0) === 0 ? (
                <div className="rounded-xl border border-dashed border-border py-10 text-center text-sm text-muted-foreground">
                  {t('details.fields.noActivity')}
                </div>
              ) : (
                <>
                  {activityData!.items.map((act) => (
                    <div
                      key={act.id}
                      className="rounded-xl border border-border bg-surface-subtle/20 p-3.5 text-sm space-y-1.5"
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div className="flex items-center gap-2">
                          <Badge variant="outline">{act.actionLabel}</Badge>
                          <span className="font-semibold text-foreground">
                            {act.eventTitle}
                          </span>
                        </div>
                        <span className="text-xs text-muted-foreground tabular-nums">
                          {formatLocalDateTime(act.createdAt, i18n.language)}
                        </span>
                      </div>
                      <div className="text-xs text-muted-foreground">
                        {act.actorName}
                        {act.actorEmail ? ` (${act.actorEmail})` : ''}
                        {act.reason ? ` — ${act.reason}` : ''}
                      </div>
                    </div>
                  ))}
                  {activityData!.totalPages > 1 && (
                    <div className="flex items-center justify-end gap-2 pt-2">
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={activityPage <= 1}
                        onClick={() => setActivityPage((p) => p - 1)}
                      >
                        {t('actions.previous')}
                      </Button>
                      <span className="text-xs text-muted-foreground tabular-nums">
                        {activityPage} / {activityData!.totalPages}
                      </span>
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={activityPage >= activityData!.totalPages}
                        onClick={() => setActivityPage((p) => p + 1)}
                      >
                        {t('actions.next')}
                      </Button>
                    </div>
                  )}
                </>
              )}
            </div>
          )}
        </div>
      </DialogContent>
    </Dialog>
  )
}
