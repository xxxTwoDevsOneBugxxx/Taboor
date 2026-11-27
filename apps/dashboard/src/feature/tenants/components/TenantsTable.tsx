import * as React from 'react'
import { useTranslation } from 'react-i18next'
import type { SortingState } from '@tanstack/react-table'
import {
  CheckCircle2Icon,
  ClockIcon,
  AlertTriangleIcon,
  XCircleIcon,
  BanIcon,
  ArrowUpDownIcon,
  CheckIcon,
} from 'lucide-react'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import {
  DataTable,
  DataTableFacetedFilter,
  type FilterOption,
} from '@/components/common/data-table'
import { getTenantsColumns } from './tenants-columns'
import { TenantDetailSheet } from './TenantDetailSheet'
import { TenantFormSheet, type EditableTenant } from './TenantFormSheet'
import { TenantMobileCard } from './TenantMobileCard'
import { ManageSubscriptionDialog } from './detail/ManageSubscriptionDialog'
import {
  usePrefetchTenant,
  useTenants,
  useToggleTenantStatus,
} from '../hooks/use-tenants'
import type {
  SubscriptionStatus,
  TenantListItem,
  TenantStatus,
  TenantSubscription,
} from '../types/tenant-types'
import { useDebounce } from '#/hooks/use-debounce'

export function TenantsTable() {
  const { t, i18n } = useTranslation('common')

  // Query, Filter & Sort States
  const [pageNumber, setPageNumber] = React.useState(1)
  const [pageSize, setPageSize] = React.useState(10)
  const [searchTerm, setSearchTerm] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<TenantStatus | ''>('')
  const [subStatusFilter, setSubStatusFilter] = React.useState<
    SubscriptionStatus | ''
  >('')
  const [sorting, setSorting] = React.useState<SortingState>([])

  // Detail Sheet State
  const [selectedTenantId, setSelectedTenantId] = React.useState<string | null>(
    null,
  )
  const [isDetailOpen, setIsDetailOpen] = React.useState(false)

  // Manage Subscription Modal State
  const [manageSubTenant, setManageSubTenant] = React.useState<{
    id: string
    name: string
    currentSubscription?: TenantSubscription | null
  } | null>(null)
  const [isManageSubOpen, setIsManageSubOpen] = React.useState(false)

  // Edit Tenant Sheet State
  const [editingTenant, setEditingTenant] =
    React.useState<EditableTenant | null>(null)
  const [isEditOpen, setIsEditOpen] = React.useState(false)

  // Debounce search input to prevent server query spam (300ms sweet spot)
  const debouncedSearch = useDebounce(searchTerm, 300)

  // Reset page to 1 when filters, search, or sorting changes
  React.useEffect(() => {
    setPageNumber(1)
  }, [debouncedSearch, statusFilter, subStatusFilter, sorting])

  // Extract sorting parameters for API
  const currentSort = sorting[0]
  const sortBy = currentSort ? currentSort.id : undefined
  const sortDescending = currentSort ? currentSort.desc : undefined

  // Fetch data via TanStack Query (with keepPreviousData enabled)
  const { data, isLoading } = useTenants({
    pageNumber,
    pageSize,
    search: debouncedSearch ? debouncedSearch.trim() : undefined,
    status: statusFilter ? statusFilter : undefined,
    subStatus: subStatusFilter ? subStatusFilter : undefined,
    sortBy,
    sortDescending,
  })

  const hasActiveFilters = Boolean(
    searchTerm || statusFilter || subStatusFilter || sorting.length > 0,
  )

  const handleResetFilters = () => {
    setSearchTerm('')
    setStatusFilter('')
    setSubStatusFilter('')
    setSorting([])
    setPageNumber(1)
  }

  const prefetchTenant = usePrefetchTenant()
  const { toggleStatus } = useToggleTenantStatus()

  const handleOpenDetails = React.useCallback((tenant: TenantListItem) => {
    setSelectedTenantId(tenant.id)
    setIsDetailOpen(true)
  }, [])

  const handleEditTenant = React.useCallback((tenant: TenantListItem) => {
    setEditingTenant({
      id: tenant.id,
      name: tenant.name,
      slug: tenant.slug,
      contactEmail: tenant.contactEmail,
      contactPhone: tenant.contactPhone,
      logoUrl: tenant.logoUrl,
    })
    setIsEditOpen(true)
  }, [])

  const handleManageSubscription = React.useCallback((tenant: TenantListItem) => {
    setManageSubTenant({
      id: tenant.id,
      name: tenant.name,
      currentSubscription: tenant.planId
        ? {
            id: '',
            planId: tenant.planId,
            planName: tenant.planName ?? '',
            price: tenant.planPrice ?? 0,
            billingCycle: tenant.billingCycle ?? 'Monthly',
            status: tenant.subscriptionStatus ?? 'Active',
            startDate: tenant.subscriptionStartDate ?? '',
            endDate: tenant.subscriptionEndDate ?? '',
            autoRenew: tenant.autoRenew ?? true,
          }
        : null,
    })
    setIsManageSubOpen(true)
  }, [])

  const columns = React.useMemo(
    () =>
      getTenantsColumns(t, i18n, {
        onViewDetails: handleOpenDetails,
        onEditTenant: handleEditTenant,
        onHoverDetails: (tenant) => prefetchTenant(tenant.id),
        onToggleStatus: (tenant) => toggleStatus(tenant),
        onManageSubscription: handleManageSubscription,
      }),
    [
      t,
      i18n,
      handleOpenDetails,
      handleEditTenant,
      prefetchTenant,
      toggleStatus,
      handleManageSubscription,
    ],
  )

  const subscriptionOptions: FilterOption[] = React.useMemo(
    () => [
      {
        value: 'Active',
        label: t('tenantsTable.subStatus.active'),
        icon: CheckCircle2Icon,
        dotClassName: 'bg-emerald-500 animate-pulse',
        iconClassName: 'text-emerald-500 dark:text-emerald-400',
        itemClassName: 'text-emerald-700 dark:text-emerald-400 font-medium',
        badgeClassName:
          'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-400 border-emerald-200/50 dark:border-emerald-800/40',
      },
      {
        value: 'Trialing',
        label: t('tenantsTable.subStatus.trialing'),
        icon: ClockIcon,
        iconClassName: 'text-blue-500 dark:text-blue-400',
        itemClassName: 'text-blue-700 dark:text-blue-400 font-medium',
        badgeClassName:
          'bg-blue-50 text-blue-700 dark:bg-blue-950/40 dark:text-blue-400 border-blue-200/50 dark:border-blue-800/40',
      },
      {
        value: 'PastDue',
        label: t('tenantsTable.subStatus.pastDue'),
        icon: AlertTriangleIcon,
        iconClassName: 'text-amber-500 dark:text-amber-400',
        itemClassName: 'text-amber-700 dark:text-amber-400 font-medium',
        badgeClassName:
          'bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-400 border-amber-200/50 dark:border-amber-800/40',
      },
      {
        value: 'Canceled',
        label: t('tenantsTable.subStatus.canceled'),
        icon: XCircleIcon,
        iconClassName: 'text-rose-500 dark:text-rose-400',
        itemClassName: 'text-rose-700 dark:text-rose-400 font-medium',
        badgeClassName:
          'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-400 border-rose-200/50 dark:border-rose-800/40',
      },
      {
        value: 'Expired',
        label: t('tenantsTable.subStatus.expired'),
        icon: BanIcon,
        iconClassName: 'text-muted-foreground',
        itemClassName: 'text-muted-foreground font-medium',
        badgeClassName:
          'bg-muted text-muted-foreground border-border/60',
      },
    ],
    [t],
  )

  const tenantStatusOptions: FilterOption[] = React.useMemo(
    () => [
      {
        value: 'Active',
        label: t('tenantsTable.tenantStatus.active'),
        icon: CheckCircle2Icon,
        iconClassName: 'text-emerald-600 dark:text-emerald-400',
        itemClassName: 'text-emerald-700 dark:text-emerald-400 font-medium',
        badgeClassName:
          'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-400 border-emerald-200/50 dark:border-emerald-800/40',
      },
      {
        value: 'Suspended',
        label: t('tenantsTable.tenantStatus.suspended'),
        icon: BanIcon,
        iconClassName: 'text-rose-600 dark:text-rose-400',
        itemClassName: 'text-rose-700 dark:text-rose-400 font-medium',
        badgeClassName:
          'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-400 border-rose-200/50 dark:border-rose-800/40',
      },
    ],
    [t],
  )

  return (
    <>
      <DataTable<TenantListItem, unknown>
        columns={columns}
        data={data?.items ?? []}
        isLoading={isLoading}
        onRowClick={handleOpenDetails}
        onRowHover={(tenant) => prefetchTenant(tenant.id)}
        hoverIntentDelay={120}
        renderMobileItem={(tenant) => (
          <TenantMobileCard
            tenant={tenant}
            onViewDetails={handleOpenDetails}
            onEditTenant={handleEditTenant}
            onToggleStatus={(t) => toggleStatus(t)}
            onManageSubscription={handleManageSubscription}
          />
        )}
        serverPagination={{
          pageNumber,
          pageSize,
          totalCount: data?.pagination?.totalCount ?? 0,
          totalPages: data?.pagination?.totalPages ?? 1,
          onPageChange: (newPage) => setPageNumber(newPage),
          onPageSizeChange: (newSize) => {
            setPageSize(newSize)
            setPageNumber(1)
          },
        }}
        serverSorting={{
          sorting,
          onSortingChange: setSorting,
        }}
        searchConfig={{
          value: searchTerm,
          onChange: setSearchTerm,
          placeholder: t('tenantsTable.filters.searchPlaceholder'),
        }}
        filterSlot={
          <div className="flex items-center gap-2 flex-wrap">
            <DataTableFacetedFilter
              title={t('tenantsTable.filters.subscriptionStatus')}
              value={subStatusFilter}
              onChange={(val) =>
                setSubStatusFilter(val as SubscriptionStatus | '')
              }
              options={subscriptionOptions}
              clearLabel={t('tenantsTable.filters.clearFilter')}
            />

            <DataTableFacetedFilter
              title={t('tenantsTable.filters.tenantStatus')}
              value={statusFilter}
              onChange={(val) => setStatusFilter(val as TenantStatus | '')}
              options={tenantStatusOptions}
              clearLabel={t('tenantsTable.filters.clearFilter')}
            />

            {/* Mobile-only Sort Selector */}
            <div className="md:hidden">
              <DropdownMenu>
                <DropdownMenuTrigger
                  render={
                    <Button
                      variant="outline"
                      size="sm"
                      className="h-8 gap-1.5 border-dashed text-xs cursor-pointer"
                    >
                      <ArrowUpDownIcon className="size-3.5 text-muted-foreground" />
                      <span>
                        {i18n.language.startsWith('ar') ? 'ترتيب' : 'Sort'}
                      </span>
                    </Button>
                  }
                />
                <DropdownMenuContent align="start" className="w-48 text-xs">
                  {[
                    {
                      id: 'createdAt',
                      desc: true,
                      label: i18n.language.startsWith('ar')
                        ? 'الأحدث انضماماً'
                        : 'Newest first',
                    },
                    {
                      id: 'createdAt',
                      desc: false,
                      label: i18n.language.startsWith('ar')
                        ? 'الأقدم انضماماً'
                        : 'Oldest first',
                    },
                    {
                      id: 'name',
                      desc: false,
                      label: i18n.language.startsWith('ar')
                        ? 'الاسم (أ - ي)'
                        : 'Name (A–Z)',
                    },
                    {
                      id: 'name',
                      desc: true,
                      label: i18n.language.startsWith('ar')
                        ? 'الاسم (ي - أ)'
                        : 'Name (Z–A)',
                    },
                  ].map((opt) => {
                    const isCurrent =
                      sortBy === opt.id && Boolean(sortDescending) === opt.desc
                    return (
                      <DropdownMenuItem
                        key={`${opt.id}-${opt.desc}`}
                        onClick={() =>
                          setSorting([{ id: opt.id, desc: opt.desc }])
                        }
                        className="justify-between cursor-pointer"
                      >
                        <span>{opt.label}</span>
                        {isCurrent && <CheckIcon className="size-3.5 text-primary" />}
                      </DropdownMenuItem>
                    )
                  })}
                </DropdownMenuContent>
              </DropdownMenu>
            </div>
          </div>
        }
        onResetFilters={handleResetFilters}
        hasActiveFilters={hasActiveFilters}
      />

      {/* Tenant Details Slide-over Sheet */}
      <TenantDetailSheet
        tenantId={selectedTenantId}
        open={isDetailOpen}
        onOpenChange={setIsDetailOpen}
      />

      {/* Standalone Manage Subscription Dialog (Triggered from Row / Mobile Actions) */}
      <ManageSubscriptionDialog
        open={isManageSubOpen}
        onOpenChange={setIsManageSubOpen}
        tenant={manageSubTenant}
        currentSubscription={manageSubTenant?.currentSubscription}
      />

      {/* Edit Tenant Profile Sheet (Triggered from Row / Mobile Actions) */}
      <TenantFormSheet
        open={isEditOpen}
        onOpenChange={setIsEditOpen}
        tenant={editingTenant}
      />
    </>
  )
}
