import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import {
  ChevronLeftIcon,
  ChevronRightIcon,
  DownloadIcon,
  LayersIcon,
  PlusIcon,
  SearchIcon,
  ShieldAlertIcon,
  SlidersHorizontalIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Skeleton } from '#/components/ui/skeleton'
import { PlanCard } from '#/feature/plans/components/PlanCard'
import { PlanDetailDialog } from '#/feature/plans/components/PlanDetailDialog'
import { PlanFormDialog } from '#/feature/plans/components/PlanFormDialog'
import {
  PlanLifecycleDialogs
  
} from '#/feature/plans/components/PlanLifecycleDialogs'
import type {PlanLifecycleAction} from '#/feature/plans/components/PlanLifecycleDialogs';
import {
  PlansSummaryCards
  
} from '#/feature/plans/components/PlansSummaryCards'
import type {PlansStatusFilter} from '#/feature/plans/components/PlansSummaryCards';
import { PlansTable } from '#/feature/plans/components/PlansTable'
import type { PlanActionHandlers } from '#/feature/plans/components/plan-actions'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import type {
  Plan,
  PlansQueryParams,
} from '#/feature/plans/plans-types'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'

export const Route = createFileRoute('/_authenticated/_platformAdmin/plans')({
  component: PlansPage,
})

type ViewMode = 'grid' | 'table'
type BillingFilter = NonNullable<PlansQueryParams['billing']>
type SortColumn = NonNullable<PlansQueryParams['sortBy']>

const VIEW_MODE_STORAGE_KEY = 'taboor.plans.viewMode'

function getInitialViewMode(): ViewMode {
  if (typeof window === 'undefined') return 'grid'
  try {
    const stored = window.localStorage.getItem(VIEW_MODE_STORAGE_KEY)
    return stored === 'table' ? 'table' : 'grid'
  } catch {
    return 'grid'
  }
}

export function PlansPage() {
  const { t } = useTranslation(['plans', 'reports'])

  const { isLoading: isPermissionsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission('Platform.Plans.View')
  const canCreate = useHasPlatformPermission('Platform.Plans.Create')
  const canExport = useHasPlatformPermission('Platform.Plans.Export')
  const [isExportOpen, setIsExportOpen] = React.useState(false)
  const canEdit = useHasPlatformPermission('Platform.Plans.Edit')
  const canActivate = useHasPlatformPermission('Platform.Plans.Activate')
  const canDeactivate = useHasPlatformPermission('Platform.Plans.Deactivate')
  const canDelete = useHasPlatformPermission('Platform.Plans.Delete')
  const canViewSubscribers = useHasPlatformPermission(
    'Platform.Plans.ViewSubscribers',
  )

  const [viewMode, setViewMode] = React.useState<ViewMode>(getInitialViewMode)
  const [searchInput, setSearchInput] = React.useState('')
  const [debouncedSearch, setDebouncedSearch] = React.useState('')
  const [statusFilter, setStatusFilter] =
    React.useState<PlansStatusFilter>('all')
  const [billingFilter, setBillingFilter] =
    React.useState<BillingFilter>('all')
  const [sortBy, setSortBy] = React.useState<SortColumn>('createdAt')
  const [sortDirection, setSortDirection] = React.useState<'asc' | 'desc'>(
    'desc',
  )
  const [page, setPage] = React.useState(1)
  const pageSize = 12

  const [isFormOpen, setIsFormOpen] = React.useState(false)
  const [editingPlan, setEditingPlan] = React.useState<Plan | null>(null)
  const [viewingPlan, setViewingPlan] = React.useState<Plan | null>(null)
  const [lifecycleState, setLifecycleState] = React.useState<{
    plan: Plan | null
    action: PlanLifecycleAction
  }>({ plan: null, action: null })

  React.useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
      setPage(1)
    }, 250)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const handleViewModeChange = (next: ViewMode) => {
    setViewMode(next)
    try {
      window.localStorage.setItem(VIEW_MODE_STORAGE_KEY, next)
    } catch {
      // Ignore storage errors in private browsing
    }
  }

  const handleStatusChange = (next: PlansStatusFilter) => {
    setStatusFilter(next)
    setPage(1)
  }

  const handleBillingChange = (next: BillingFilter) => {
    setBillingFilter(next)
    setPage(1)
  }

  const handleSortToggle = (column: SortColumn) => {
    if (sortBy === column) {
      setSortDirection((prev) => (prev === 'asc' ? 'desc' : 'asc'))
    } else {
      setSortBy(column)
      setSortDirection(column === 'name' ? 'asc' : 'desc')
    }
    setPage(1)
  }

  const handleResetFilters = () => {
    setSearchInput('')
    setDebouncedSearch('')
    setStatusFilter('all')
    setBillingFilter('all')
    setSortBy('createdAt')
    setSortDirection('desc')
    setPage(1)
  }

  const hasActiveFilters =
    Boolean(debouncedSearch) ||
    statusFilter !== 'all' ||
    billingFilter !== 'all'

  const billingLabels: Record<BillingFilter, string> = {
    all: t('filters.billingAll'),
    monthly: t('monthly'),
    yearly: t('yearly'),
    both: t('filters.billingBoth'),
  }

  const sortLabels: Record<SortColumn, string> = {
    createdAt: t('createdAt'),
    name: t('name'),
    monthlyPrice: t('monthlyPrice'),
    yearlyPrice: t('yearlyPrice'),
    subscribers: t('subscribers'),
  }

  const queryParams: PlansQueryParams = {
    search: debouncedSearch || undefined,
    status: statusFilter,
    billing: billingFilter,
    sortBy,
    sortDescending: sortDirection === 'desc',
    pageNumber: page,
    pageSize,
  }

  const { data, isLoading, isError, refetch } = usePlans(queryParams)
  const plans = data?.items ?? []
  const totalCount = data?.totalCount ?? 0
  const totalPages = Math.max(1, data?.totalPages ?? 1)
  const fromItem = totalCount === 0 ? 0 : (page - 1) * pageSize + 1
  const toItem = Math.min(page * pageSize, totalCount)

  const permissions = React.useMemo(
    () => ({
      canView,
      canEdit,
      canActivate,
      canDeactivate,
      canDelete,
      canViewSubscribers,
    }),
    [
      canView,
      canEdit,
      canActivate,
      canDeactivate,
      canDelete,
      canViewSubscribers,
    ],
  )

  const handlers: PlanActionHandlers = React.useMemo(
    () => ({
      onViewDetails: (plan) => setViewingPlan(plan),
      onEdit: (plan) => {
        setEditingPlan(plan)
        setIsFormOpen(true)
      },
      onActivate: (plan) => setLifecycleState({ plan, action: 'activate' }),
      onDeactivate: (plan) =>
        setLifecycleState({ plan, action: 'deactivate' }),
      onDelete: (plan) => setLifecycleState({ plan, action: 'delete' }),
    }),
    [],
  )

  const handleOpenCreate = () => {
    setEditingPlan(null)
    setIsFormOpen(true)
  }

  return (
    <>
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          canView ? (
            <div className="flex items-center gap-2">
              {canExport && (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setIsExportOpen(true)}
                  className="gap-1.5"
                >
                  <DownloadIcon className="size-4" />
                  <span className="hidden sm:inline">{t('reports:actions.export')}</span>
                </Button>
              )}
              {canCreate && (
                <Button
                  type="button"
                  size="sm"
                  onClick={handleOpenCreate}
                  className="gap-1.5"
                >
                  <PlusIcon className="size-4" />
                  <span>{t('createPlan')}</span>
                </Button>
              )}
            </div>
          ) : undefined
        }
      />

      <div className="mt-4 space-y-5">
        {isPermissionsLoading ? (
          <div className="space-y-4">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
              {[0, 1, 2, 3].map((i) => (
                <Skeleton key={i} className="h-24 rounded-xl" />
              ))}
            </div>
            <Skeleton className="h-11 rounded-lg" />
            <div className="grid grid-cols-1 gap-5 md:grid-cols-2 lg:grid-cols-3">
              {[0, 1, 2].map((i) => (
                <Skeleton key={i} className="h-64 rounded-xl" />
              ))}
            </div>
          </div>
        ) : !canView ? (
          <div className="rounded-lg border border-border bg-card p-10 text-center">
            <ShieldAlertIcon className="mx-auto size-10 text-muted-foreground" />
            <p className="mt-3 font-semibold text-foreground">
              {t('unauthorized.title')}
            </p>
            <p className="mt-1 text-sm text-muted-foreground">
              {t('unauthorized.description')}
            </p>
          </div>
        ) : (
          <>
            <PlansSummaryCards
              selectedStatus={statusFilter}
              onSelectStatus={handleStatusChange}
            />

            <div data-slot="plans-toolbar" className="@container/toolbar">
              <div className="flex flex-wrap items-center justify-between gap-2.5 rounded-xl border border-border bg-card p-2.5">
                {/* Search */}
                <div className="relative min-w-[200px] flex-1">
                  <SearchIcon className="pointer-events-none absolute start-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    type="text"
                    value={searchInput}
                    onChange={(e) => setSearchInput(e.target.value)}
                    placeholder={t('filters.searchPlaceholder')}
                    aria-label={t('filters.searchPlaceholder')}
                    className="h-9 ps-8 pe-8"
                  />
                  {searchInput && (
                    <button
                      type="button"
                      onClick={() => {
                        setSearchInput('')
                        setDebouncedSearch('')
                        setPage(1)
                      }}
                      aria-label={t('filters.clearSearch')}
                      className="absolute end-2 top-1/2 -translate-y-1/2 rounded p-0.5 text-muted-foreground hover:text-foreground"
                    >
                      <XIcon className="size-3.5" />
                    </button>
                  )}
                </div>

                {/* Inline filters on wide containers */}
                <div className="hidden items-center gap-2 @4xl/toolbar:flex">
                  <SegmentedControl
                    value={statusFilter}
                    onValueChange={(v) =>
                      handleStatusChange(v)
                    }
                    ariaLabel={t('filters.status')}
                    options={[
                      { value: 'all', label: t('filters.all') },
                      { value: 'active', label: t('active') },
                      { value: 'inactive', label: t('inactive') },
                    ]}
                  />

                  <Select
                    value={billingFilter}
                    onValueChange={(v) =>
                      handleBillingChange(v as BillingFilter)
                    }
                  >
                    <SelectTrigger
                      aria-label={t('filters.billing')}
                      className="h-9 w-[150px]"
                    >
                      <SelectValue>{billingLabels[billingFilter]}</SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="all">
                        {t('filters.billingAll')}
                      </SelectItem>
                      <SelectItem value="monthly">{t('monthly')}</SelectItem>
                      <SelectItem value="yearly">{t('yearly')}</SelectItem>
                      <SelectItem value="both">
                        {t('filters.billingBoth')}
                      </SelectItem>
                    </SelectContent>
                  </Select>

                  <Select
                    value={sortBy}
                    onValueChange={(v) => {
                      const next = v as SortColumn
                      setSortBy(next)
                      setSortDirection(next === 'name' ? 'asc' : 'desc')
                      setPage(1)
                    }}
                  >
                    <SelectTrigger
                      aria-label={t('filters.sortBy')}
                      className="h-9 w-[150px]"
                    >
                      <SelectValue>{sortLabels[sortBy]}</SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="createdAt">
                        {t('createdAt')}
                      </SelectItem>
                      <SelectItem value="name">{t('name')}</SelectItem>
                      <SelectItem value="monthlyPrice">
                        {t('monthlyPrice')}
                      </SelectItem>
                      <SelectItem value="yearlyPrice">
                        {t('yearlyPrice')}
                      </SelectItem>
                      {canViewSubscribers && (
                        <SelectItem value="subscribers">
                          {t('subscribers')}
                        </SelectItem>
                      )}
                    </SelectContent>
                  </Select>
                </div>

                {/* Compact popover filters on narrower containers */}
                <div className="flex items-center gap-2 @4xl/toolbar:hidden">
                  <Popover>
                    <PopoverTrigger
                      render={
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          className="h-9 gap-1.5"
                        />
                      }
                    >
                      <SlidersHorizontalIcon className="size-3.5" />
                      <span>{t('filters.moreFilters')}</span>
                    </PopoverTrigger>
                    <PopoverContent align="end" className="w-72 space-y-3 p-3">
                      <div className="space-y-1.5">
                        <span className="text-xs font-medium text-muted-foreground">
                          {t('filters.status')}
                        </span>
                        <SegmentedControl
                          value={statusFilter}
                          onValueChange={(v) =>
                            handleStatusChange(v)
                          }
                          ariaLabel={t('filters.status')}
                          fullWidth
                          options={[
                            { value: 'all', label: t('filters.all') },
                            { value: 'active', label: t('active') },
                            { value: 'inactive', label: t('inactive') },
                          ]}
                        />
                      </div>

                      <div className="space-y-1.5">
                        <span className="text-xs font-medium text-muted-foreground">
                          {t('filters.billing')}
                        </span>
                        <Select
                          value={billingFilter}
                          onValueChange={(v) =>
                            handleBillingChange(v as BillingFilter)
                          }
                        >
                          <SelectTrigger className="h-9 w-full">
                            <SelectValue>{billingLabels[billingFilter]}</SelectValue>
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value="all">
                              {t('filters.billingAll')}
                            </SelectItem>
                            <SelectItem value="monthly">
                              {t('monthly')}
                            </SelectItem>
                            <SelectItem value="yearly">
                              {t('yearly')}
                            </SelectItem>
                            <SelectItem value="both">
                              {t('filters.billingBoth')}
                            </SelectItem>
                          </SelectContent>
                        </Select>
                      </div>

                      <div className="space-y-1.5">
                        <span className="text-xs font-medium text-muted-foreground">
                          {t('filters.sortBy')}
                        </span>
                        <Select
                          value={sortBy}
                          onValueChange={(v) => {
                            const next = v as SortColumn
                            setSortBy(next)
                            setSortDirection(next === 'name' ? 'asc' : 'desc')
                            setPage(1)
                          }}
                        >
                          <SelectTrigger className="h-9 w-full">
                            <SelectValue>{sortLabels[sortBy]}</SelectValue>
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value="createdAt">
                              {t('createdAt')}
                            </SelectItem>
                            <SelectItem value="name">{t('name')}</SelectItem>
                            <SelectItem value="monthlyPrice">
                              {t('monthlyPrice')}
                            </SelectItem>
                            <SelectItem value="yearlyPrice">
                              {t('yearlyPrice')}
                            </SelectItem>
                            {canViewSubscribers && (
                              <SelectItem value="subscribers">
                                {t('subscribers')}
                              </SelectItem>
                            )}
                          </SelectContent>
                        </Select>
                      </div>
                    </PopoverContent>
                  </Popover>
                </div>

                {/* Right controls: View Mode */}
                <div className="flex items-center gap-2">
                  <SegmentedControl
                    value={viewMode}
                    onValueChange={(v) => handleViewModeChange(v)}
                    ariaLabel={t('viewMode.label')}
                    options={[
                      {
                        value: 'grid',
                        label: t('viewMode.grid'),
                      },
                      {
                        value: 'table',
                        label: t('viewMode.table'),
                      },
                    ]}
                  />
                </div>
              </div>
            </div>

            {isLoading ? (
              <div className="grid grid-cols-1 gap-5 md:grid-cols-2 lg:grid-cols-3">
                {[0, 1, 2].map((i) => (
                  <Skeleton key={i} className="h-64 rounded-xl" />
                ))}
              </div>
            ) : isError ? (
              <div className="rounded-xl border border-destructive/30 bg-destructive/5 p-8 text-center">
                <p className="font-semibold text-destructive">
                  {t('error.title')}
                </p>
                <p className="mt-1 text-sm text-muted-foreground">
                  {t('error.description')}
                </p>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => void refetch()}
                  className="mt-4"
                >
                  {t('filters.reset')}
                </Button>
              </div>
            ) : plans.length === 0 ? (
              <div className="rounded-xl border border-dashed border-border bg-card/50 p-10 text-center">
                <LayersIcon className="mx-auto size-10 text-muted-foreground/60" />
                <p className="mt-3 font-semibold text-foreground">
                  {t('empty.title')}
                </p>
                <p className="mt-1 text-sm text-muted-foreground">
                  {t('empty.description')}
                </p>
                {hasActiveFilters ? (
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={handleResetFilters}
                    className="mt-4"
                  >
                    {t('empty.cta')}
                  </Button>
                ) : (
                  canCreate && (
                    <Button
                      type="button"
                      size="sm"
                      onClick={handleOpenCreate}
                      className="mt-4 gap-1.5"
                    >
                      <PlusIcon className="size-4" />
                      <span>{t('createPlan')}</span>
                    </Button>
                  )
                )}
              </div>
            ) : (
              <>
                {viewMode === 'grid' ? (
                  <div className="@container/plans-grid">
                    <div className="grid grid-cols-1 gap-5 @xl/plans-grid:grid-cols-2 @4xl/plans-grid:grid-cols-3 @6xl/plans-grid:grid-cols-4">
                      {plans.map((plan) => (
                        <PlanCard
                          key={plan.id}
                          plan={plan}
                          permissions={permissions}
                          canViewSubscribers={canViewSubscribers}
                          handlers={handlers}
                        />
                      ))}
                    </div>
                  </div>
                ) : (
                  <PlansTable
                    plans={plans}
                    permissions={permissions}
                    canViewSubscribers={canViewSubscribers}
                    handlers={handlers}
                    sortBy={sortBy}
                    onToggleSort={handleSortToggle}
                  />
                )}

                {totalCount > 0 && (
                  <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-xs text-muted-foreground">
                    <span className="tabular-nums">
                      {t('filters.showingRange', {
                        from: fromItem,
                        to: toItem,
                        total: totalCount,
                      })}
                    </span>
                    {totalPages > 1 && (
                      <div className="flex items-center gap-1.5">
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          disabled={page <= 1}
                          onClick={() => setPage((p) => Math.max(1, p - 1))}
                          className="h-8 gap-1 px-2.5"
                        >
                          <ChevronLeftIcon className="size-3.5 rtl:rotate-180" />
                          <span>{t('pagination.previous')}</span>
                        </Button>
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          disabled={page >= totalPages}
                          onClick={() =>
                            setPage((p) => Math.min(totalPages, p + 1))
                          }
                          className="h-8 gap-1 px-2.5"
                        >
                          <span>{t('pagination.next')}</span>
                          <ChevronRightIcon className="size-3.5 rtl:rotate-180" />
                        </Button>
                      </div>
                    )}
                  </div>
                )}
              </>
            )}
          </>
        )}
      </div>

      <PlanFormDialog
        open={isFormOpen}
        onOpenChange={(next) => {
          setIsFormOpen(next)
          if (!next) setEditingPlan(null)
        }}
        plan={editingPlan}
      />

      <PlanDetailDialog
        plan={viewingPlan}
        open={Boolean(viewingPlan)}
        onOpenChange={(next) => {
          if (!next) setViewingPlan(null)
        }}
      />

      <PlanLifecycleDialogs
        plan={lifecycleState.plan}
        action={lifecycleState.action}
        onClose={() => setLifecycleState({ plan: null, action: null })}
      />

      <ExportDialog
        moduleKey="Plans"
        open={isExportOpen}
        onOpenChange={setIsExportOpen}
        parameters={{
          search: debouncedSearch || undefined,
          filters: {
            status: statusFilter !== 'all' ? statusFilter : undefined,
          },
        }}
      />
    </>
  )
}
