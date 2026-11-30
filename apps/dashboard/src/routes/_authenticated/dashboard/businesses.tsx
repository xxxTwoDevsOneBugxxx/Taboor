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
import { Input } from '#/components/ui/input'
import { Spinner } from '#/components/ui/spinner'
import { BranchCard } from '#/feature/branches/components/BranchCard'
import { BranchesEmptyState } from '#/feature/branches/components/BranchesEmptyState'
import { BranchesSkeleton } from '#/feature/branches/components/BranchesSkeleton'
import { BranchFormSheet } from '#/feature/branches/components/BranchFormSheet'
import type { Branch } from '#/feature/branches/branches-types'
import {
  useActivateBranch,
  useBranches,
  useDeactivateBranch,
  useDeleteBranch,
} from '#/feature/branches/hooks/use-branches'
import { useCurrentTenant } from '#/feature/my-tenant/use-current-tenant'
import { createFileRoute } from '@tanstack/react-router'
import { AlertCircle, Plus, Search, Store, X } from 'lucide-react'
import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'

export const Route = createFileRoute('/_authenticated/dashboard/businesses')({
  component: RouteComponent,
})

type StatusFilter = 'all' | 'active' | 'inactive'

function RouteComponent() {
  const { t } = useTranslation('branches')
  const {
    activeTenant,
    isOwner,
    canManageBranches,
    isOperational,
    isLoading: isTenantLoading,
  } = useCurrentTenant()

  const [searchInput, setSearchInput] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all')

  const [sheetOpen, setSheetOpen] = useState(false)
  const [editingBranch, setEditingBranch] = useState<Branch | null>(null)
  const [confirmOpen, setConfirmOpen] = useState(false)
  const [confirmTarget, setConfirmTarget] = useState<Branch | null>(null)
  const [deleteOpen, setDeleteOpen] = useState(false)
  const [deleteTarget, setDeleteTarget] = useState<Branch | null>(null)

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
    }, 250)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const isActiveParam =
    statusFilter === 'all' ? undefined : statusFilter === 'active'

  const { data: branches = [], isLoading: isBranchesLoading } = useBranches({
    search: debouncedSearch || undefined,
    isActive: isActiveParam,
  })

  const activateBranch = useActivateBranch()
  const deactivateBranch = useDeactivateBranch()
  const deleteBranch = useDeleteBranch()

  const maxBranches = activeTenant?.subscription?.maxBranches ?? 0
  const activeBranchesCount = activeTenant?.usage.branchesCount ?? 0
  const isQuotaReached = maxBranches > 0 && activeBranchesCount >= maxBranches
  const canCreate = canManageBranches && isOperational && !isQuotaReached

  const isLoading = isTenantLoading || isBranchesLoading
  const hasFilters = debouncedSearch.length > 0 || statusFilter !== 'all'

  const handleOpenCreate = () => {
    setEditingBranch(null)
    setSheetOpen(true)
  }

  const handleOpenEdit = (branch: Branch) => {
    setEditingBranch(branch)
    setSheetOpen(true)
  }

  const handleRequestToggle = (branch: Branch) => {
    setConfirmTarget(branch)
    setConfirmOpen(true)
  }

  const handleRequestDelete = (branch: Branch) => {
    setDeleteTarget(branch)
    setDeleteOpen(true)
  }

  const handleConfirmToggle = async () => {
    if (!confirmTarget) return
    try {
      if (confirmTarget.isActive) {
        await deactivateBranch.mutateAsync(confirmTarget.id)
      } else {
        await activateBranch.mutateAsync(confirmTarget.id)
      }
      setConfirmOpen(false)
    } catch {
      // Error toast already handled in mutation hook
    }
  }

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return
    try {
      await deleteBranch.mutateAsync(deleteTarget.id)
      setDeleteOpen(false)
    } catch {
      // Error toast already handled in mutation hook
    }
  }

  const isToggling = activateBranch.isPending || deactivateBranch.isPending

  const noticeText = !isOperational
    ? t('readOnlyNotOperational')
    : !canManageBranches
      ? t('readOnlyStaff')
      : isQuotaReached
        ? t('quotaReached', { limit: maxBranches })
        : null

  return (
    <div className="space-y-5">
      <PageHeader
        title={t('title')}
        description={t('subtitle')}
        actions={
          <div className="flex items-center gap-2.5">
            {activeTenant?.subscription && (
              <span
                className={`hidden sm:inline-flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-medium ${
                  isQuotaReached
                    ? 'border-amber-500/40 bg-amber-500/10 text-amber-700 dark:text-amber-400'
                    : 'bg-card text-muted-foreground'
                }`}
              >
                <Store className="size-3.5" />
                {t('quotaLabel', {
                  used: activeBranchesCount,
                  limit: maxBranches,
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
              {t('addBranch')}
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

      {/* Search + Status Filter Toolbar */}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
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

        <div className="inline-flex w-fit items-center gap-1 rounded-lg border border-border bg-muted/50 p-1 text-xs self-start sm:self-auto">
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
        <BranchesSkeleton />
      ) : branches.length === 0 ? (
        <BranchesEmptyState
          hasFilters={hasFilters}
          canCreate={canCreate}
          onCreate={handleOpenCreate}
          onClearFilters={() => {
            setSearchInput('')
            setDebouncedSearch('')
            setStatusFilter('all')
          }}
        />
      ) : (
        <div className="grid grid-cols-1 gap-5 md:grid-cols-2 xl:grid-cols-3">
          {branches.map((branch) => (
            <BranchCard
              key={branch.id}
              branch={branch}
              canManage={canManageBranches}
              canDelete={isOwner && isOperational}
              isOperational={isOperational}
              isQuotaReached={isQuotaReached}
              maxBranches={maxBranches}
              isToggling={isToggling}
              isDeleting={deleteBranch.isPending}
              onEdit={handleOpenEdit}
              onRequestToggle={handleRequestToggle}
              onRequestDelete={handleRequestDelete}
            />
          ))}
        </div>
      )}

      {/* Create / Edit Slide-over Sheet */}
      <BranchFormSheet
        open={sheetOpen}
        onOpenChange={setSheetOpen}
        branch={editingBranch}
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

      {/* Delete Branch Confirmation Dialog */}
      <Dialog
        open={deleteOpen}
        onOpenChange={(nextOpen) => {
          if (!nextOpen && !deleteBranch.isPending) setDeleteOpen(false)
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
              disabled={deleteBranch.isPending}
              onClick={() => setDeleteOpen(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deleteBranch.isPending}
              onClick={() => void handleConfirmDelete()}
            >
              {t('actions.delete')}
              {deleteBranch.isPending && <Spinner className="ms-1.5 size-4" />}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  )
}
