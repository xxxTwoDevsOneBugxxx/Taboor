import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '#/components/ui/dropdown-menu'
import { Input } from '#/components/ui/input'
import { Spinner } from '#/components/ui/spinner'
import { useBranches } from '#/feature/branches/hooks/use-branches'
import { useCurrentTenant } from '#/feature/my-tenant/use-current-tenant'
import { ServiceCard } from '#/feature/services/components/ServiceCard'
import { ServiceFormSheet } from '#/feature/services/components/ServiceFormSheet'
import { ServicesEmptyState } from '#/feature/services/components/ServicesEmptyState'
import { ServicesSkeleton } from '#/feature/services/components/ServicesSkeleton'
import {
  useActivateService,
  useDeactivateService,
  useDeleteService,
  useServices,
  useSetServiceBranchAssignment,
} from '#/feature/services/hooks/use-services'
import type { Service } from '#/feature/services/services-types'
import { createFileRoute } from '@tanstack/react-router'
import {
  AlertCircle,
  Check,
  ChevronDown,
  Layers,
  MapPin,
  Plus,
  Search,
  X,
} from 'lucide-react'
import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'

export const Route = createFileRoute('/_authenticated/dashboard/services')({
  component: RouteComponent,
})

type StatusFilter = 'all' | 'active' | 'inactive'

function RouteComponent() {
  const { t } = useTranslation('services')
  const {
    activeTenant,
    isOwner,
    canManageServices,
    isOperational,
    isLoading: isTenantLoading,
  } = useCurrentTenant()

  const [searchInput, setSearchInput] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all')
  const [branchFilter, setBranchFilter] = useState<string>('')

  const [sheetOpen, setSheetOpen] = useState(false)
  const [editingService, setEditingService] = useState<Service | null>(null)
  const [confirmOpen, setConfirmOpen] = useState(false)
  const [confirmTarget, setConfirmTarget] = useState<Service | null>(null)
  const [deleteOpen, setDeleteOpen] = useState(false)
  const [deleteTarget, setDeleteTarget] = useState<Service | null>(null)
  const [togglingBranchKey, setTogglingBranchKey] = useState<string | null>(
    null,
  )

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
    }, 250)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const isActiveParam =
    statusFilter === 'all' ? undefined : statusFilter === 'active'

  const { data: services = [], isLoading: isServicesLoading } = useServices({
    search: debouncedSearch || undefined,
    isActive: isActiveParam,
    branchId: branchFilter || undefined,
  })

  const { data: branches = [], isLoading: isBranchesLoading } = useBranches()

  const activateService = useActivateService()
  const deactivateService = useDeactivateService()
  const deleteService = useDeleteService()
  const setBranchAssignment = useSetServiceBranchAssignment()

  const maxServices = activeTenant?.subscription?.maxServices ?? 0
  const maxServicesPerBranch =
    activeTenant?.subscription?.maxServicesPerBranch ?? 0
  const activeServicesCount = activeTenant?.usage.servicesCount ?? 0
  const isQuotaReached = maxServices > 0 && activeServicesCount >= maxServices
  const canCreate = canManageServices && isOperational && !isQuotaReached

  const isLoading = isTenantLoading || isServicesLoading || isBranchesLoading
  const hasFilters =
    debouncedSearch.length > 0 || statusFilter !== 'all' || branchFilter !== ''

  const handleOpenCreate = () => {
    setEditingService(null)
    setSheetOpen(true)
  }

  const handleOpenEdit = (service: Service) => {
    setEditingService(service)
    setSheetOpen(true)
  }

  const handleRequestToggle = (service: Service) => {
    setConfirmTarget(service)
    setConfirmOpen(true)
  }

  const handleRequestDelete = (service: Service) => {
    setDeleteTarget(service)
    setDeleteOpen(true)
  }

  const handleToggleBranch = async (
    serviceId: string,
    branchId: string,
    nextActive: boolean,
  ) => {
    const key = `${serviceId}:${branchId}`
    setTogglingBranchKey(key)
    try {
      await setBranchAssignment.mutateAsync({
        serviceId,
        branchId,
        isActive: nextActive,
      })
    } catch {
      // Error toast already handled in mutation hook
    } finally {
      setTogglingBranchKey(null)
    }
  }

  const handleConfirmToggle = async () => {
    if (!confirmTarget) return
    try {
      if (confirmTarget.isActive) {
        await deactivateService.mutateAsync(confirmTarget.id)
      } else {
        await activateService.mutateAsync(confirmTarget.id)
      }
      setConfirmOpen(false)
    } catch {
      // Error toast already handled in mutation hook
    }
  }

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return
    try {
      await deleteService.mutateAsync(deleteTarget.id)
      setDeleteOpen(false)
    } catch {
      // Error toast already handled in mutation hook
    }
  }

  const isToggling = activateService.isPending || deactivateService.isPending

  const noticeText = !isOperational
    ? t('readOnlyNotOperational')
    : !canManageServices
      ? t('readOnlyStaff')
      : isQuotaReached
        ? t('quotaReached', { limit: maxServices })
        : null

  return (
    <div className="space-y-5">
      <PageHeader
        title={t('title')}
        description={t('subtitle')}
        actions={
          <div className="flex flex-wrap items-center gap-2.5">
            {activeTenant?.subscription && (
              <span
                className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-medium ${
                  isQuotaReached
                    ? 'border-amber-500/40 bg-amber-500/10 text-amber-700 dark:text-amber-400'
                    : 'bg-card text-muted-foreground'
                }`}
              >
                <Layers className="size-3.5" />
                {t('quotaLabel', {
                  used: activeServicesCount,
                  limit: maxServices,
                })}
              </span>
            )}

            <Button
              type="button"
              size="sm"
              disabled={!canCreate}
              onClick={handleOpenCreate}
              title={noticeText ?? undefined}
              className="gap-1.5"
            >
              <Plus className="size-4" />
              {t('addService')}
            </Button>
          </div>
        }
      />

      {/* Read-Only / Quota Notice Banner */}
      {!isTenantLoading && activeTenant && noticeText && (
        <div className="flex items-start gap-2.5 rounded-xl border border-amber-500/30 bg-amber-500/10 px-4 py-3 text-xs text-amber-800 dark:text-amber-300">
          <AlertCircle className="mt-0.5 size-4 shrink-0" />
          <span>{noticeText}</span>
        </div>
      )}

      {/* Search + Branch Filter + Status Filter Toolbar */}
      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center flex-1">
          <div className="relative flex-1 sm:max-w-sm">
            <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              value={searchInput}
              onChange={(e) => setSearchInput(e.target.value)}
              placeholder={t('searchPlaceholder')}
              className="bg-card border-border shadow-2xs ps-9 pe-9"
            />
            {searchInput.length > 0 && (
              <button
                type="button"
                onClick={() => {
                  setSearchInput('')
                  setDebouncedSearch('')
                }}
                aria-label={t('empty.clearFilters')}
                className="absolute end-2.5 top-1/2 -translate-y-1/2 rounded-sm p-0.5 text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
              >
                <X className="size-3.5" />
              </button>
            )}
          </div>

          {branches.length > 0 && (
            <DropdownMenu>
              <DropdownMenuTrigger
                render={
                  <Button
                    type="button"
                    variant="outline"
                    aria-label={t('filters.allBranches')}
                    className="h-9 w-full justify-between gap-2 bg-card border-border px-3 text-xs font-medium shadow-2xs sm:w-56"
                  />
                }
              >
                <span className="flex min-w-0 items-center gap-2">
                  <MapPin className="size-3.5 shrink-0 text-muted-foreground" />
                  <span dir="auto" className="truncate">
                    {branches.find((b) => b.id === branchFilter)?.name ??
                      t('filters.allBranches')}
                  </span>
                </span>
                <ChevronDown className="size-3.5 shrink-0 text-muted-foreground" />
              </DropdownMenuTrigger>
              <DropdownMenuContent align="start" className="min-w-56">
                <DropdownMenuItem
                  onClick={() => setBranchFilter('')}
                  className="justify-between gap-2 text-xs"
                >
                  <span>{t('filters.allBranches')}</span>
                  {branchFilter === '' && (
                    <Check className="size-3.5 text-primary" />
                  )}
                </DropdownMenuItem>
                <DropdownMenuSeparator />
                {branches.map((branch) => (
                  <DropdownMenuItem
                    key={branch.id}
                    onClick={() => setBranchFilter(branch.id)}
                    className="justify-between gap-2 text-xs"
                  >
                    <span className="flex min-w-0 items-center gap-1.5">
                      <span dir="auto" className="truncate">
                        {branch.name}
                      </span>
                      {!branch.isActive && (
                        <span className="rounded bg-muted px-1 py-0.5 text-[10px] text-muted-foreground">
                          {t('branches.branchInactiveTag')}
                        </span>
                      )}
                    </span>
                    {branchFilter === branch.id && (
                      <Check className="size-3.5 shrink-0 text-primary" />
                    )}
                  </DropdownMenuItem>
                ))}
              </DropdownMenuContent>
            </DropdownMenu>
          )}
        </div>

        <div className="inline-flex w-fit items-center gap-1 rounded-lg border border-border bg-muted/50 p-1 text-xs self-start lg:self-auto">
          {(['all', 'active', 'inactive'] as const).map((filter) => (
            <button
              key={filter}
              type="button"
              onClick={() => setStatusFilter(filter)}
              className={`rounded-md px-3.5 py-1.5 font-medium transition-all ${
                statusFilter === filter
                  ? 'bg-card text-foreground shadow-xs font-semibold'
                  : 'text-muted-foreground hover:bg-card/60 hover:text-foreground'
              }`}
            >
              {t(`filters.${filter}`)}
            </button>
          ))}
        </div>
      </div>

      {/* Content */}
      {isLoading ? (
        <ServicesSkeleton />
      ) : services.length === 0 ? (
        <ServicesEmptyState
          hasFilters={hasFilters}
          canCreate={canCreate}
          onCreate={handleOpenCreate}
          onClearFilters={() => {
            setSearchInput('')
            setDebouncedSearch('')
            setStatusFilter('all')
            setBranchFilter('')
          }}
        />
      ) : (
        <div className="grid grid-cols-1 gap-5 md:grid-cols-2 xl:grid-cols-3">
          {services.map((service) => (
            <ServiceCard
              key={service.id}
              service={service}
              branches={branches}
              maxServicesPerBranch={maxServicesPerBranch}
              canManage={canManageServices}
              canDelete={isOwner && isOperational}
              isOperational={isOperational}
              isQuotaReached={isQuotaReached}
              maxServices={maxServices}
              isToggling={isToggling}
              isDeleting={deleteService.isPending}
              togglingBranchKey={togglingBranchKey}
              onEdit={handleOpenEdit}
              onRequestToggle={handleRequestToggle}
              onRequestDelete={handleRequestDelete}
              onToggleBranch={handleToggleBranch}
            />
          ))}
        </div>
      )}

      {/* Create / Edit Slide-over Sheet */}
      <ServiceFormSheet
        open={sheetOpen}
        onOpenChange={setSheetOpen}
        service={editingService}
        branches={branches}
        maxServicesPerBranch={maxServicesPerBranch}
      />

      {/* Activate / Deactivate Confirmation Dialog */}
      <Dialog
        open={confirmOpen}
        onOpenChange={(nextOpen) => {
          if (!nextOpen && !isToggling) setConfirmOpen(false)
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {confirmTarget?.isActive
                ? t('confirm.deactivateTitle')
                : t('confirm.activateTitle')}
            </DialogTitle>
            <DialogDescription>
              {confirmTarget &&
                (confirmTarget.isActive
                  ? t('confirm.deactivateDescription', {
                      name: confirmTarget.name,
                    })
                  : t('confirm.activateDescription', {
                      name: confirmTarget.name,
                    }))}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={isToggling}
              onClick={() => setConfirmOpen(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="button"
              variant={confirmTarget?.isActive ? 'destructive' : 'default'}
              disabled={isToggling}
              onClick={() => void handleConfirmToggle()}
            >
              {confirmTarget?.isActive
                ? t('actions.deactivate')
                : t('actions.activate')}
              {isToggling && <Spinner className="ms-1.5 size-4" />}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Delete Service Confirmation Dialog */}
      <Dialog
        open={deleteOpen}
        onOpenChange={(nextOpen) => {
          if (!nextOpen && !deleteService.isPending) setDeleteOpen(false)
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('confirm.deleteTitle')}</DialogTitle>
            <DialogDescription>
              {deleteTarget &&
                t('confirm.deleteDescription', { name: deleteTarget.name })}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={deleteService.isPending}
              onClick={() => setDeleteOpen(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deleteService.isPending}
              onClick={() => void handleConfirmDelete()}
            >
              {t('actions.delete')}
              {deleteService.isPending && <Spinner className="ms-1.5 size-4" />}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  )
}
