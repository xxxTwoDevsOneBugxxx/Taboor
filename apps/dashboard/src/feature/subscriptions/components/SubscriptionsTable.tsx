import {
  ArrowLeftRightIcon,
  Building2Icon,
  CalendarPlusIcon,
  ChevronLeftIcon,
  ChevronRightIcon,
  EyeIcon,
  RefreshCwIcon,
  RotateCcwIcon,
  SparklesIcon,
  XCircleIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback, AvatarImage } from '#/components/ui/avatar'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import { SubscriptionStatusBadge } from '#/feature/tenants/components/TenantStatusBadges'
import { normalizeBillingCycle } from '#/feature/tenants/types/tenant-types'
import { formatLocalDate } from '#/lib/date-format'
import type { PlatformSubscriptionListItem } from '../types/subscription-types'

interface SubscriptionsTableProps {
  items: PlatformSubscriptionListItem[]
  isLoading: boolean
  isError: boolean
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
  onPageChange: (page: number) => void
  onPageSizeChange: (size: number) => void
  canRenew: boolean
  canChangePlan: boolean
  canExtendTrial: boolean
  canConvertTrial: boolean
  canCancel: boolean
  canUndoCancellation: boolean
  onViewDetails: (item: PlatformSubscriptionListItem) => void
  onRenew: (item: PlatformSubscriptionListItem) => void
  onChangePlan: (item: PlatformSubscriptionListItem) => void
  onExtendTrial: (item: PlatformSubscriptionListItem) => void
  onConvertTrial: (item: PlatformSubscriptionListItem) => void
  onScheduleCancel: (item: PlatformSubscriptionListItem) => void
  onUndoCancel: (item: PlatformSubscriptionListItem) => void
}

export function SubscriptionsTable({
  items,
  isLoading,
  isError,
  pageNumber,
  pageSize,
  totalCount,
  totalPages,
  onPageChange,
  onPageSizeChange,
  canRenew,
  canChangePlan,
  canExtendTrial,
  canConvertTrial,
  canCancel,
  canUndoCancellation,
  onViewDetails,
  onRenew,
  onChangePlan,
  onExtendTrial,
  onConvertTrial,
  onScheduleCancel,
  onUndoCancel,
}: SubscriptionsTableProps) {
  const { t, i18n } = useTranslation(['subscriptions', 'common'])

  const buildActions = (item: PlatformSubscriptionListItem): RowActionItem[] => {
    const isTrial = item.status === 'Trialing' && !item.isEffectivelyExpired
    const isActiveNormal = item.status === 'Active' && !item.isEffectivelyExpired
    const isEffective = isTrial || isActiveNormal

    return [
      {
        id: 'view',
        label: t('subscriptions:actions.viewDetails'),
        icon: EyeIcon,
        priority: 1,
        onSelect: () => onViewDetails(item),
      },
      {
        id: 'renew',
        label: t('subscriptions:actions.renew'),
        icon: RefreshCwIcon,
        visible: canRenew && !item.tenantIsDeleted && item.status !== 'Trialing',
        onSelect: () => onRenew(item),
      },
      {
        id: 'change-plan',
        label: t('subscriptions:actions.changePlan'),
        icon: ArrowLeftRightIcon,
        visible: canChangePlan && !item.tenantIsDeleted && isActiveNormal,
        onSelect: () => onChangePlan(item),
      },
      {
        id: 'extend-trial',
        label: t('subscriptions:actions.extendTrial'),
        icon: CalendarPlusIcon,
        visible: canExtendTrial && !item.tenantIsDeleted && isTrial,
        onSelect: () => onExtendTrial(item),
      },
      {
        id: 'convert-trial',
        label: t('subscriptions:actions.convertTrial'),
        icon: SparklesIcon,
        visible: canConvertTrial && !item.tenantIsDeleted && isTrial,
        onSelect: () => onConvertTrial(item),
      },
      {
        id: 'undo-cancel',
        label: t('subscriptions:actions.undoCancellation'),
        icon: RotateCcwIcon,
        visible:
          canUndoCancellation &&
          !item.tenantIsDeleted &&
          isEffective &&
          item.cancelAtPeriodEnd,
        separatorBefore: true,
        onSelect: () => onUndoCancel(item),
      },
      {
        id: 'cancel',
        label: t('subscriptions:actions.scheduleCancellation'),
        icon: XCircleIcon,
        variant: 'destructive',
        visible:
          canCancel &&
          !item.tenantIsDeleted &&
          isEffective &&
          !item.cancelAtPeriodEnd,
        separatorBefore: true,
        onSelect: () => onScheduleCancel(item),
      },
    ]
  }

  if (isLoading) {
    return (
      <div className="space-y-2 rounded-xl border border-border bg-card p-4">
        {Array.from({ length: 6 }).map((_, idx) => (
          <Skeleton key={idx} className="h-12 w-full" />
        ))}
      </div>
    )
  }

  if (isError) {
    return (
      <div className="rounded-xl border border-destructive/40 bg-card p-8 text-center text-sm text-destructive">
        {t('subscriptions:states.loadError')}
      </div>
    )
  }

  if (items.length === 0) {
    return (
      <div className="rounded-xl border border-border bg-card p-10 text-center">
        <p className="font-medium">{t('subscriptions:table.emptyTitle')}</p>
        <p className="mt-1 text-sm text-muted-foreground">
          {t('subscriptions:table.noResults')}
        </p>
      </div>
    )
  }

  const from = (pageNumber - 1) * pageSize + 1
  const to = Math.min(totalCount, pageNumber * pageSize)

  return (
    <div className="space-y-3">
      <div className="overflow-x-auto rounded-xl border border-border bg-card">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{t('subscriptions:table.company')}</TableHead>
              <TableHead>{t('subscriptions:table.plan')}</TableHead>
              <TableHead>{t('subscriptions:table.agreedPrice')}</TableHead>
              <TableHead className="hidden md:table-cell">
                {t('subscriptions:table.billingCycle')}
              </TableHead>
              <TableHead>{t('subscriptions:table.status')}</TableHead>
              <TableHead className="hidden lg:table-cell">
                {t('subscriptions:table.startDate')}
              </TableHead>
              <TableHead>{t('subscriptions:table.endDate')}</TableHead>
              <TableHead className="hidden xl:table-cell">
                {t('subscriptions:table.autoRenew')}
              </TableHead>
              <TableHead className="text-end">
                {t('subscriptions:table.actions')}
              </TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {items.map((item) => {
              const cycle = normalizeBillingCycle(item.billingCycle) ?? 'Monthly'
              const effectiveEnd =
                item.status === 'Trialing' && item.trialEndsAt
                  ? item.trialEndsAt
                  : item.endDate

              return (
                <TableRow key={item.id}>
                  <TableCell>
                    <div className="flex items-center gap-2.5">
                      <Avatar className="size-8 rounded-lg border border-border/60">
                        {item.tenantLogoUrl ? (
                          <AvatarImage
                            src={item.tenantLogoUrl}
                            alt={item.tenantName}
                          />
                        ) : null}
                        <AvatarFallback className="rounded-lg bg-primary/10 text-xs text-primary">
                          {item.tenantName ? (
                            item.tenantName.slice(0, 2).toUpperCase()
                          ) : (
                            <Building2Icon className="size-3.5" />
                          )}
                        </AvatarFallback>
                      </Avatar>
                      <div className="min-w-0">
                        <div className="truncate font-medium">
                          {item.tenantName}
                        </div>
                        <div className="truncate text-xs text-muted-foreground" dir="ltr">
                          {item.tenantSlug}
                        </div>
                      </div>
                    </div>
                  </TableCell>

                  <TableCell>
                    <div className="flex items-center gap-1.5">
                      <span className="font-medium">{item.planName}</span>
                      {!item.planIsActive ? (
                        <Badge variant="muted" className="text-[10px]">
                          {t('subscriptions:badges.inactivePlan')}
                        </Badge>
                      ) : null}
                    </div>
                  </TableCell>

                  <TableCell className="whitespace-nowrap font-medium tabular-nums">
                    {new Intl.NumberFormat(i18n.language).format(item.agreedPrice)}{' '}
                    {item.currency}
                  </TableCell>

                  <TableCell className="hidden whitespace-nowrap md:table-cell">
                    {t(`subscriptions:cycles.${cycle}`)}
                  </TableCell>

                  <TableCell>
                    <div className="flex flex-wrap items-center gap-1.5">
                      <SubscriptionStatusBadge status={item.status} />
                      {item.cancelAtPeriodEnd ? (
                        <Badge variant="warning" className="text-[11px]">
                          {t('subscriptions:badges.scheduledCancellation', {
                            date: formatLocalDate(
                              item.scheduledCancellationEffectiveAt ?? effectiveEnd,
                              i18n.language,
                            ),
                          })}
                        </Badge>
                      ) : null}
                    </div>
                  </TableCell>

                  <TableCell className="hidden whitespace-nowrap text-sm text-muted-foreground tabular-nums lg:table-cell">
                    {formatLocalDate(item.startDate, i18n.language)}
                  </TableCell>

                  <TableCell className="whitespace-nowrap text-sm text-muted-foreground tabular-nums">
                    {formatLocalDate(effectiveEnd, i18n.language)}
                  </TableCell>

                  <TableCell className="hidden xl:table-cell">
                    <Tooltip>
                      <TooltipTrigger
                        render={
                          <Badge
                            variant={item.autoRenew ? 'info' : 'muted'}
                            className="cursor-help"
                          />
                        }
                      >
                        {item.autoRenew
                          ? t('subscriptions:badges.autoRenewOn')
                          : t('subscriptions:badges.autoRenewOff')}
                      </TooltipTrigger>
                      <TooltipContent>
                        {t('subscriptions:badges.autoRenewCollectionNote')}
                      </TooltipContent>
                    </Tooltip>
                  </TableCell>

                  <TableCell className="text-end">
                    <ResponsiveRowActions
                      actions={buildActions(item)}
                      menuLabel={t('subscriptions:table.actions')}
                    />
                  </TableCell>
                </TableRow>
              )
            })}
          </TableBody>
        </Table>
      </div>

      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-card px-4 py-2.5 text-sm">
        <div className="text-muted-foreground tabular-nums">
          {t('common:pagination.showing', {
            from,
            to,
            total: totalCount,
            defaultValue: `${from}–${to} / ${totalCount}`,
          })}
        </div>

        <div className="flex flex-wrap items-center gap-3">
          <Select
            value={String(pageSize)}
            onValueChange={(v) => onPageSizeChange(Number(v ?? 20))}
          >
            <SelectTrigger className="h-8 w-[74px]">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {[10, 20, 50].map((size) => (
                <SelectItem key={size} value={String(size)}>
                  {size}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>

          <div className="flex items-center gap-1.5">
            <Button
              type="button"
              variant="outline"
              size="icon"
              className="size-8"
              disabled={pageNumber <= 1}
              onClick={() => onPageChange(pageNumber - 1)}
            >
              <ChevronLeftIcon className="size-4 rtl:rotate-180" />
            </Button>
            <span className="min-w-[48px] text-center text-xs tabular-nums">
              {pageNumber} / {Math.max(1, totalPages)}
            </span>
            <Button
              type="button"
              variant="outline"
              size="icon"
              className="size-8"
              disabled={pageNumber >= totalPages}
              onClick={() => onPageChange(pageNumber + 1)}
            >
              <ChevronRightIcon className="size-4 rtl:rotate-180" />
            </Button>
          </div>
        </div>
      </div>
    </div>
  )
}
