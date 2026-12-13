import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { DownloadIcon, PlusIcon, ShieldAlertIcon } from 'lucide-react'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { Skeleton } from '#/components/ui/skeleton'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { CreateTenantWizardDialog } from '#/feature/tenants/components/CreateTenantWizardDialog'
import { EditTenantDialog } from '#/feature/tenants/components/EditTenantDialog'
import { TenantDetailDialog } from '#/feature/tenants/components/TenantDetailDialog'
import {
  TenantLifecycleDialogs
  
} from '#/feature/tenants/components/TenantLifecycleDialogs'
import type {TenantLifecycleAction} from '#/feature/tenants/components/TenantLifecycleDialogs';
import { TenantMembersDialog } from '#/feature/tenants/components/TenantMembersDialog'
import { TenantSubscriptionDialog } from '#/feature/tenants/components/TenantSubscriptionDialog'
import {
  TenantsSummaryCards
  
} from '#/feature/tenants/components/TenantsSummaryCards'
import type {TenantSummaryCardKey} from '#/feature/tenants/components/TenantsSummaryCards';
import { TenantsTable } from '#/feature/tenants/components/TenantsTable'
import {
  TenantsToolbar
  
  
} from '#/feature/tenants/components/TenantsToolbar'
import type {TenantSortOption, TenantViewMode} from '#/feature/tenants/components/TenantsToolbar';
import { TransferOwnershipDialog } from '#/feature/tenants/components/TransferOwnershipDialog'
import { useTenantSummary, useTenants } from '#/feature/tenants/hooks/use-tenants'
import type {
  BusinessCategory,
  SubscriptionStatus,
  TenantCreationSource,
  TenantListItem,
  TenantStatus,
  TenantsQueryParams,
} from '#/feature/tenants/types/tenant-types'

export const Route = createFileRoute('/_authenticated/_platformAdmin/tenants')({
  component: TenantsPage,
})

export function TenantsPage() {
  const { t } = useTranslation(['tenants', 'reports'])
  const [exportOpen, setExportOpen] = React.useState(false)
  const canExport = useHasPlatformPermission('Platform.Tenants.Export')
  const { isLoading: isPermissionsLoading } = useMyPlatformPermissions()

  const canView = useHasPlatformPermission('Platform.Tenants.View')
  const canCreate = useHasPlatformPermission('Platform.Tenants.Create')
  const canEdit = useHasPlatformPermission('Platform.Tenants.Edit')
  const canActivate = useHasPlatformPermission('Platform.Tenants.Activate')
  const canSuspend = useHasPlatformPermission('Platform.Tenants.Suspend')
  const canDelete = useHasPlatformPermission('Platform.Tenants.Delete')
  const canRestore = useHasPlatformPermission('Platform.Tenants.Restore')
  const canPermanentDelete = useHasPlatformPermission('Platform.Tenants.PermanentDelete')
  const canViewMembers = useHasPlatformPermission('Platform.Tenants.ViewMembers')
  const canManageMembers = useHasPlatformPermission('Platform.Tenants.ManageMembers')
  const canManageOwnership = useHasPlatformPermission('Platform.Tenants.ManageOwnership')
  const canViewUsage = useHasPlatformPermission('Platform.Tenants.ViewUsage')
  const canViewActivity = useHasPlatformPermission('Platform.Tenants.ViewActivity')
  const canSubCreate = useHasPlatformPermission('Platform.Subscriptions.Create')
  const canSubChange = useHasPlatformPermission('Platform.Subscriptions.ChangePlan')
  const canSubRenew = useHasPlatformPermission('Platform.Subscriptions.Renew')
  const canSubCancel = useHasPlatformPermission('Platform.Subscriptions.Cancel')

  const [viewMode, setViewMode] = React.useState<TenantViewMode>('active')
  const [searchInput, setSearchInput] = React.useState('')
  const [debouncedSearch, setDebouncedSearch] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<TenantStatus | 'all'>('all')
  const [subStatusFilter, setSubStatusFilter] = React.useState<
    SubscriptionStatus | 'none' | 'all'
  >('all')
  const [planFilter, setPlanFilter] = React.useState('all')
  const [categoryFilter, setCategoryFilter] = React.useState<BusinessCategory | 'all'>('all')
  const [sourceFilter, setSourceFilter] = React.useState<TenantCreationSource | 'all'>('all')
  const [sortOption, setSortOption] = React.useState<TenantSortOption>('createdAt_desc')
  const [pageNumber, setPageNumber] = React.useState(1)
  const [pageSize, setPageSize] = React.useState(10)

  const [createOpen, setCreateOpen] = React.useState(false)
  const [viewingTenantId, setViewingTenantId] = React.useState<string | null>(null)
  const [editingTenant, setEditingTenant] = React.useState<TenantListItem | null>(null)
  const [membersTenant, setMembersTenant] = React.useState<TenantListItem | null>(null)
  const [ownershipTenant, setOwnershipTenant] = React.useState<TenantListItem | null>(null)
  const [subTenant, setSubTenant] = React.useState<TenantListItem | null>(null)
  const [lifecycleState, setLifecycleState] = React.useState<{
    tenant: TenantListItem
    action: TenantLifecycleAction
  } | null>(null)

  React.useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
      setPageNumber(1)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const queryParams = React.useMemo<TenantsQueryParams>(() => {
    const [sortBy, sortDir] = sortOption.split('_') as [
      'createdAt' | 'name' | 'planName',
      'asc' | 'desc',
    ]
    const params: TenantsQueryParams = {
      pageNumber,
      pageSize,
      sortBy,
      sortDescending: sortDir === 'desc',
      deletedOnly: viewMode === 'deleted',
    }
    if (debouncedSearch) params.search = debouncedSearch
    if (viewMode === 'active' && statusFilter !== 'all') params.status = statusFilter
    if (subStatusFilter === 'none') params.noSubscription = true
    else if (subStatusFilter !== 'all') params.subStatus = subStatusFilter
    if (planFilter !== 'all') params.planId = Number(planFilter)
    if (categoryFilter !== 'all') params.category = categoryFilter
    if (sourceFilter !== 'all') params.creationSource = sourceFilter
    return params
  }, [
    categoryFilter,
    debouncedSearch,
    pageNumber,
    pageSize,
    planFilter,
    sortOption,
    sourceFilter,
    statusFilter,
    subStatusFilter,
    viewMode,
  ])

  const summaryQuery = useTenantSummary(canView)
  const tenantsQuery = useTenants(queryParams, canView)
  const plansQuery = usePlans({ pageSize: 50 })

  const tenantsVisitPayload = React.useMemo(
    () => ({
      moduleKey: 'tenants' as const,
      entityType: 'Tenant',
      entityId: 'platform',
      resourceName: null,
    }),
    [],
  )
  useIntentionalViewTracking(
    canView && !isPermissionsLoading,
    tenantsVisitPayload,
    'tenants-page-visit',
    { skipOnReload: true },
  )

  const selectedCard: TenantSummaryCardKey | null = React.useMemo(() => {
    if (viewMode === 'deleted') return null
    if (statusFilter === 'Active') return 'active'
    if (statusFilter === 'Pending') return 'pending'
    if (statusFilter === 'Suspended') return 'suspended'
    return 'total'
  }, [statusFilter, viewMode])

  const handleSelectCard = (card: TenantSummaryCardKey) => {
    setViewMode('active')
    setPageNumber(1)
    if (card === 'total') setStatusFilter('all')
    else if (card === 'active') setStatusFilter('Active')
    else if (card === 'pending') setStatusFilter('Pending')
    else setStatusFilter('Suspended')
  }

  const handleReset = () => {
    setSearchInput('')
    setDebouncedSearch('')
    setStatusFilter('all')
    setSubStatusFilter('all')
    setPlanFilter('all')
    setCategoryFilter('all')
    setSourceFilter('all')
    setSortOption('createdAt_desc')
    setPageNumber(1)
  }

  if (isPermissionsLoading) {
    return (
      <div className="space-y-6">
        <Skeleton className="h-24 w-full rounded-xl" />
        <Skeleton className="h-64 w-full rounded-xl" />
      </div>
    )
  }

  if (!canView) {
    return (
      <div className="flex flex-col items-center justify-center rounded-xl border border-border bg-card px-6 py-16 text-center">
        <ShieldAlertIcon className="mb-3 size-10 text-destructive" />
        <h2 className="text-lg font-semibold text-foreground">
          {t('states.unauthorizedTitle')}
        </h2>
        <p className="mt-1 max-w-md text-sm text-muted-foreground">
          {t('states.unauthorizedDescription')}
        </p>
      </div>
    )
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          <div className="flex items-center gap-2">
            {canExport && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => setExportOpen(true)}
                className="gap-1.5"
              >
                <DownloadIcon className="size-4" />
                <span className="hidden sm:inline">{t('reports:actions.export')}</span>
              </Button>
            )}
            {canCreate && (
              <Button type="button" onClick={() => setCreateOpen(true)}>
                <PlusIcon className="me-2 size-4" />
                {t('actions.addTenant')}
              </Button>
            )}
          </div>
        }
      />

      <TenantsSummaryCards
        data={summaryQuery.data}
        isLoading={summaryQuery.isLoading}
        isError={summaryQuery.isError}
        selectedCard={selectedCard}
        onSelectCard={handleSelectCard}
      />

      <TenantsToolbar
        search={searchInput}
        onSearchChange={setSearchInput}
        viewMode={viewMode}
        onViewModeChange={(mode) => {
          setViewMode(mode)
          setPageNumber(1)
        }}
        statusFilter={statusFilter}
        onStatusFilterChange={(val) => {
          setStatusFilter(val)
          setPageNumber(1)
        }}
        subStatusFilter={subStatusFilter}
        onSubStatusFilterChange={(val) => {
          setSubStatusFilter(val)
          setPageNumber(1)
        }}
        planFilter={planFilter}
        onPlanFilterChange={(val) => {
          setPlanFilter(val)
          setPageNumber(1)
        }}
        categoryFilter={categoryFilter}
        onCategoryFilterChange={(val) => {
          setCategoryFilter(val)
          setPageNumber(1)
        }}
        sourceFilter={sourceFilter}
        onSourceFilterChange={(val) => {
          setSourceFilter(val)
          setPageNumber(1)
        }}
        sortOption={sortOption}
        onSortOptionChange={(val) => {
          setSortOption(val)
          setPageNumber(1)
        }}
        plans={(plansQuery.data?.items ?? []).map((p) => ({
          id: p.id,
          name: p.name,
        }))}
        deletedCount={summaryQuery.data?.deletedCompanies}
        onReset={handleReset}
      />

      <TenantsTable
        data={tenantsQuery.data}
        isLoading={tenantsQuery.isLoading}
        isError={tenantsQuery.isError}
        pageSize={pageSize}
        permissions={{
          canEdit,
          canActivate,
          canSuspend,
          canDelete,
          canRestore,
          canPermanentDelete,
          canManageMembers,
          canManageOwnership,
          canManageSubscription:
            canSubCreate || canSubChange || canSubRenew || canSubCancel,
        }}
        onPageChange={setPageNumber}
        onPageSizeChange={(size) => {
          setPageSize(size)
          setPageNumber(1)
        }}
        onRetry={() => void tenantsQuery.refetch()}
        onViewDetails={(tenant) => setViewingTenantId(tenant.id)}
        onEdit={(tenant) => setEditingTenant(tenant)}
        onManageMembers={(tenant) => setMembersTenant(tenant)}
        onManageOwnership={(tenant) => setOwnershipTenant(tenant)}
        onManageSubscription={(tenant) => setSubTenant(tenant)}
        onActivate={(tenant) =>
          setLifecycleState({ tenant, action: 'activate' })
        }
        onSuspend={(tenant) =>
          setLifecycleState({ tenant, action: 'suspend' })
        }
        onSoftDelete={(tenant) =>
          setLifecycleState({ tenant, action: 'softDelete' })
        }
        onRestore={(tenant) =>
          setLifecycleState({ tenant, action: 'restore' })
        }
        onPermanentDelete={(tenant) =>
          setLifecycleState({ tenant, action: 'permanentDelete' })
        }
      />

      <CreateTenantWizardDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
        canAssignSubscription={canSubCreate}
      />

      <EditTenantDialog
        tenant={editingTenant}
        open={Boolean(editingTenant)}
        onOpenChange={(next) => !next && setEditingTenant(null)}
      />

      <TenantDetailDialog
        tenantId={viewingTenantId}
        open={Boolean(viewingTenantId)}
        onOpenChange={(next) => !next && setViewingTenantId(null)}
        canViewMembers={canViewMembers}
        canViewUsage={canViewUsage}
        canViewActivity={canViewActivity}
      />

      <TenantMembersDialog
        tenant={membersTenant}
        open={Boolean(membersTenant)}
        onOpenChange={(next) => !next && setMembersTenant(null)}
        canManageOwnership={canManageOwnership}
      />

      <TransferOwnershipDialog
        tenant={ownershipTenant}
        open={Boolean(ownershipTenant)}
        onOpenChange={(next) => !next && setOwnershipTenant(null)}
      />

      <TenantSubscriptionDialog
        tenant={subTenant}
        open={Boolean(subTenant)}
        onOpenChange={(next) => !next && setSubTenant(null)}
        canCreate={canSubCreate}
        canChangePlan={canSubChange}
        canRenew={canSubRenew}
        canCancel={canSubCancel}
      />

      <TenantLifecycleDialogs
        tenant={lifecycleState?.tenant ?? null}
        action={lifecycleState?.action ?? null}
        onClose={() => setLifecycleState(null)}
      />

      <ExportDialog
        moduleKey="Tenants"
        open={exportOpen}
        onOpenChange={setExportOpen}
        parameters={{
          search: debouncedSearch || undefined,
          filters: {
            status: statusFilter !== 'all' ? statusFilter : undefined,
            category: categoryFilter !== 'all' ? categoryFilter : undefined,
            planId: planFilter !== 'all' ? planFilter : undefined,
          },
        }}
      />
    </div>
  )
}
