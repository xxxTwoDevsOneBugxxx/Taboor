import {
  BanIcon,
  Building2Icon,
  CheckCircle2Icon,
  CreditCardIcon,
  CrownIcon,
  EyeIcon,
  PencilIcon,
  RotateCcwIcon,
  Trash2Icon,
  UsersIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback, AvatarImage } from '#/components/ui/avatar'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  ResponsiveRowActions
  
} from '#/components/ui/responsive-row-actions'
import type {RowActionItem} from '#/components/ui/responsive-row-actions';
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
import { formatLocalDate } from '#/lib/date-format'
import type { PagedTenantsResult, TenantListItem } from '../types/tenant-types'
import {
  SubscriptionStatusBadge,
  TenantStatusBadge,
} from './TenantStatusBadges'

export interface TenantRowPermissions {
  canEdit: boolean
  canActivate: boolean
  canSuspend: boolean
  canDelete: boolean
  canRestore: boolean
  canPermanentDelete: boolean
  canManageMembers: boolean
  canManageOwnership: boolean
  canManageSubscription: boolean
}

interface TenantsTableProps {
  data?: PagedTenantsResult
  isLoading: boolean
  isError: boolean
  pageSize: number
  permissions: TenantRowPermissions
  onPageChange: (page: number) => void
  onPageSizeChange: (size: number) => void
  onRetry: () => void
  onViewDetails: (tenant: TenantListItem) => void
  onEdit: (tenant: TenantListItem) => void
  onManageMembers: (tenant: TenantListItem) => void
  onManageOwnership: (tenant: TenantListItem) => void
  onManageSubscription: (tenant: TenantListItem) => void
  onActivate: (tenant: TenantListItem) => void
  onSuspend: (tenant: TenantListItem) => void
  onSoftDelete: (tenant: TenantListItem) => void
  onRestore: (tenant: TenantListItem) => void
  onPermanentDelete: (tenant: TenantListItem) => void
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'CO'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[1][0]}`.toUpperCase()
}

export function TenantsTable({
  data,
  isLoading,
  isError,
  pageSize,
  permissions,
  onPageChange,
  onPageSizeChange,
  onRetry,
  onViewDetails,
  onEdit,
  onManageMembers,
  onManageOwnership,
  onManageSubscription,
  onActivate,
  onSuspend,
  onSoftDelete,
  onRestore,
  onPermanentDelete,
}: TenantsTableProps) {
  const { t, i18n } = useTranslation(['tenants', 'common'])

  if (isLoading && !data) {
    return (
      <div className="rounded-xl border border-border bg-card p-4">
        <div className="space-y-3">
          {Array.from({ length: 6 }).map((_, idx) => (
            <Skeleton key={idx} className="h-12 w-full" />
          ))}
        </div>
      </div>
    )
  }

  if (isError && !data) {
    return (
      <div className="flex flex-col items-center justify-center rounded-xl border border-border bg-card px-6 py-12 text-center">
        <Building2Icon className="mb-3 size-9 text-muted-foreground" />
        <h3 className="text-base font-semibold text-foreground">
          {t('tenants:states.errorTitle')}
        </h3>
        <p className="mt-1 max-w-md text-sm text-muted-foreground">
          {t('tenants:states.errorDescription')}
        </p>
        <Button variant="outline" className="mt-4" onClick={onRetry}>
          {t('tenants:actions.retry')}
        </Button>
      </div>
    )
  }

  const items = data?.items ?? []
  if (items.length === 0) {
    return (
      <div className="flex flex-col items-center justify-center rounded-xl border border-border bg-card px-6 py-12 text-center">
        <Building2Icon className="mb-3 size-9 text-muted-foreground" />
        <h3 className="text-base font-semibold text-foreground">
          {t('tenants:states.emptyTitle')}
        </h3>
        <p className="mt-1 max-w-md text-sm text-muted-foreground">
          {t('tenants:states.emptyDescription')}
        </p>
      </div>
    )
  }

  const totalCount = data?.totalCount ?? 0
  const pageNumber = data?.pageNumber ?? 1
  const totalPages = Math.max(1, data?.totalPages ?? 1)
  const from = totalCount === 0 ? 0 : (pageNumber - 1) * pageSize + 1
  const to = Math.min(pageNumber * pageSize, totalCount)

  const buildActions = (item: TenantListItem): RowActionItem[] => {
    if (item.isDeleted) {
      return [
        {
          id: 'view',
          label: t('tenants:actions.viewDetails'),
          icon: EyeIcon,
          onSelect: () => onViewDetails(item),
          priority: 1,
        },
        {
          id: 'restore',
          label: t('tenants:actions.restore'),
          icon: RotateCcwIcon,
          onSelect: () => onRestore(item),
          visible: permissions.canRestore,
          priority: 2,
        },
        {
          id: 'permanent-delete',
          label: t('tenants:actions.permanentDelete'),
          icon: Trash2Icon,
          onSelect: () => onPermanentDelete(item),
          visible: permissions.canPermanentDelete,
          variant: 'destructive',
          separatorBefore: true,
          priority: 3,
        },
      ]
    }

    return [
      {
        id: 'view',
        label: t('tenants:actions.viewDetails'),
        icon: EyeIcon,
        onSelect: () => onViewDetails(item),
        priority: 1,
      },
      {
        id: 'edit',
        label: t('tenants:actions.editCompany'),
        icon: PencilIcon,
        onSelect: () => onEdit(item),
        visible: permissions.canEdit,
        priority: 2,
      },
      {
        id: 'members',
        label: t('tenants:actions.manageMembers'),
        icon: UsersIcon,
        onSelect: () => onManageMembers(item),
        visible: permissions.canManageMembers,
        priority: 3,
      },
      {
        id: 'ownership',
        label: t('tenants:actions.manageOwnership'),
        icon: CrownIcon,
        onSelect: () => onManageOwnership(item),
        visible: permissions.canManageOwnership,
        priority: 4,
      },
      {
        id: 'subscription',
        label: t('tenants:actions.manageSubscription'),
        icon: CreditCardIcon,
        onSelect: () => onManageSubscription(item),
        visible: permissions.canManageSubscription,
        priority: 5,
      },
      {
        id: 'activate',
        label: t('tenants:actions.activate'),
        icon: CheckCircle2Icon,
        onSelect: () => onActivate(item),
        visible: permissions.canActivate && item.status !== 'Active',
        separatorBefore: true,
        priority: 6,
      },
      {
        id: 'suspend',
        label: t('tenants:actions.suspend'),
        icon: BanIcon,
        onSelect: () => onSuspend(item),
        visible: permissions.canSuspend && item.status !== 'Suspended',
        variant: 'destructive',
        separatorBefore: true,
        priority: 6,
      },
      {
        id: 'delete',
        label: t('tenants:actions.softDelete'),
        icon: Trash2Icon,
        onSelect: () => onSoftDelete(item),
        visible: permissions.canDelete,
        variant: 'destructive',
        priority: 7,
      },
    ]
  }

  return (
    <div className="space-y-4">
      <div className="overflow-x-auto rounded-xl border border-border bg-card shadow-2xs">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{t('tenants:columns.company')}</TableHead>
              <TableHead>{t('tenants:columns.owner')}</TableHead>
              <TableHead>{t('tenants:columns.plan')}</TableHead>
              <TableHead>{t('tenants:columns.subscriptionStatus')}</TableHead>
              <TableHead className="text-center">
                {t('tenants:columns.branchesCount')}
              </TableHead>
              <TableHead className="text-center">
                {t('tenants:columns.membersCount')}
              </TableHead>
              <TableHead>{t('tenants:columns.status')}</TableHead>
              <TableHead>{t('tenants:columns.createdAt')}</TableHead>
              <TableHead className="text-end">
                {t('tenants:columns.actions')}
              </TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {items.map((item) => (
              <TableRow key={item.id}>
                <TableCell className="max-w-[260px]">
                  <div className="flex items-center gap-3">
                    <Avatar className="size-9 shrink-0 rounded-lg border border-border">
                      {item.logoUrl && (
                        <AvatarImage
                          src={item.logoUrl}
                          alt={item.name}
                          className="object-cover"
                        />
                      )}
                      <AvatarFallback className="rounded-lg bg-primary/10 text-xs font-semibold text-primary">
                        {getInitials(item.name)}
                      </AvatarFallback>
                    </Avatar>
                    <div className="min-w-0">
                      <div
                        className="truncate font-semibold text-foreground"
                        title={item.name}
                      >
                        {item.name}
                      </div>
                      <div className="mt-0.5 flex flex-wrap items-center gap-1.5">
                        <Badge variant="outline" className="text-[11px] font-normal">
                          {t(`tenants:categories.${item.category}`)}
                        </Badge>
                      </div>
                    </div>
                  </div>
                </TableCell>

                <TableCell className="max-w-[200px]">
                  {item.ownerName ? (
                    <div className="flex items-center gap-1.5">
                      <span className="truncate text-sm font-medium text-foreground">
                        {item.ownerName}
                      </span>
                      {item.additionalOwnersCount > 0 && (
                        <Badge variant="secondary" className="shrink-0 text-[11px]">
                          +{item.additionalOwnersCount}
                        </Badge>
                      )}
                    </div>
                  ) : (
                    <span className="text-sm text-muted-foreground">—</span>
                  )}
                </TableCell>

                <TableCell className="whitespace-nowrap">
                  {item.planName ? (
                    <div>
                      <div className="text-sm font-medium text-foreground">
                        {item.planName}
                      </div>
                      {typeof item.planPrice === 'number' && item.billingCycle && (
                        <div className="text-xs text-muted-foreground tabular-nums">
                          {item.planPrice} {item.currency ?? 'EGP'}
                          {item.billingCycle === 'Yearly'
                            ? t('tenants:cycles.YearlyUnit')
                            : t('tenants:cycles.MonthlyUnit')}
                        </div>
                      )}
                    </div>
                  ) : (
                    <span className="text-sm text-muted-foreground">—</span>
                  )}
                </TableCell>

                <TableCell className="whitespace-nowrap">
                  <SubscriptionStatusBadge status={item.subscriptionStatus} />
                </TableCell>

                <TableCell className="text-center tabular-nums">
                  {typeof item.branchesCount === 'number' ? (
                    <span className="text-sm font-medium text-foreground">
                      {item.branchesCount}
                    </span>
                  ) : (
                    <span className="text-sm text-muted-foreground">—</span>
                  )}
                </TableCell>

                <TableCell className="text-center tabular-nums">
                  {typeof item.membersCount === 'number' ? (
                    <span className="text-sm font-medium text-foreground">
                      {item.membersCount}
                    </span>
                  ) : (
                    <span className="text-sm text-muted-foreground">—</span>
                  )}
                </TableCell>

                <TableCell className="whitespace-nowrap">
                  <TenantStatusBadge
                    status={item.status}
                    isDeleted={item.isDeleted}
                  />
                </TableCell>

                <TableCell className="whitespace-nowrap text-sm text-muted-foreground tabular-nums">
                  {formatLocalDate(item.createdAt, i18n.language)}
                </TableCell>

                <TableCell className="text-end">
                  <ResponsiveRowActions
                    actions={buildActions(item)}
                    menuLabel={t('tenants:columns.actions')}
                  />
                </TableCell>
              </TableRow>
            ))}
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
          <div className="flex items-center gap-2">
            <Select
              value={String(pageSize)}
              onValueChange={(v) => onPageSizeChange(Number(v ?? 10))}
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
          </div>

          <div className="flex items-center gap-1.5">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={pageNumber <= 1}
              onClick={() => onPageChange(pageNumber - 1)}
            >
              {t('tenants:actions.previous')}
            </Button>
            <span className="px-2 text-xs text-muted-foreground tabular-nums">
              {pageNumber} / {totalPages}
            </span>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={pageNumber >= totalPages}
              onClick={() => onPageChange(pageNumber + 1)}
            >
              {t('tenants:actions.next')}
            </Button>
          </div>
        </div>
      </div>
    </div>
  )
}
