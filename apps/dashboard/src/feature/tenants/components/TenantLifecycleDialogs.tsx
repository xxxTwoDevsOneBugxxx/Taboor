import * as React from 'react'
import { useTranslation } from 'react-i18next'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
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
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import {
  useActivateTenant,
  usePermanentDeleteTenant,
  useRestoreTenant,
  useSoftDeleteTenant,
  useSuspendTenant,
  useTenantPermanentDeleteEligibility,
} from '../hooks/use-tenants'
import type { TenantListItem } from '../types/tenant-types'

export type TenantLifecycleAction =
  | 'activate'
  | 'suspend'
  | 'softDelete'
  | 'restore'
  | 'permanentDelete'

interface TenantLifecycleDialogsProps {
  tenant: TenantListItem | null
  action: TenantLifecycleAction | null
  onClose: () => void
}

export function TenantLifecycleDialogs({
  tenant,
  action,
  onClose,
}: TenantLifecycleDialogsProps) {
  const { t } = useTranslation('tenants')
  const [reason, setReason] = React.useState('')
  const [confirmationText, setConfirmationText] = React.useState('')
  const [lastState, setLastState] = React.useState<{
    tenant: TenantListItem
    action: TenantLifecycleAction
  } | null>(tenant && action ? { tenant, action } : null)

  const isOpen = Boolean(tenant && action)
  if (
    isOpen &&
    tenant &&
    action &&
    (lastState?.tenant.id !== tenant.id || lastState.action !== action)
  ) {
    setLastState({ tenant, action })
  }
  const active = isOpen && tenant && action ? { tenant, action } : lastState

  const activateMutation = useActivateTenant()
  const suspendMutation = useSuspendTenant()
  const softDeleteMutation = useSoftDeleteTenant()
  const restoreMutation = useRestoreTenant()
  const permanentDeleteMutation = usePermanentDeleteTenant()

  const {
    data: eligibility,
    isLoading: isEligibilityLoading,
    isError: isEligibilityError,
  } = useTenantPermanentDeleteEligibility(
    tenant?.id ?? null,
    action === 'permanentDelete' && Boolean(tenant),
  )

  React.useEffect(() => {
    setReason('')
    setConfirmationText('')
  }, [action, tenant?.id])

  const localizedBlockingReasons = React.useMemo(() => {
    if (!eligibility) return []
    const reasons: string[] = []
    if (!eligibility.isDeleted) {
      reasons.push(t('lifecycle.permanentDeleteBlocking.mustSoftDelete'))
    }
    if (
      eligibility.subscriptionsCount > 0 ||
      eligibility.termHistoryCount > 0
    ) {
      reasons.push(t('lifecycle.permanentDeleteBlocking.commercialHistory'))
    }
    if (eligibility.branchesCount > 0 || eligibility.servicesCount > 0) {
      reasons.push(t('lifecycle.permanentDeleteBlocking.operationalRecords'))
    }
    if (reasons.length === 0 && !eligibility.canPermanentlyDelete) {
      return eligibility.blockingReasons
    }
    return reasons
  }, [eligibility, t])

  const localizedProtectedRecords = React.useMemo(() => {
    if (!eligibility) return []
    const records: string[] = []
    if (
      eligibility.subscriptionsCount > 0 ||
      eligibility.termHistoryCount > 0
    ) {
      records.push(
        t('lifecycle.permanentDeleteRecords.commercialHistory', {
          subscriptions: eligibility.subscriptionsCount,
          termHistory: eligibility.termHistoryCount,
        }),
      )
    }
    if (eligibility.branchesCount > 0 || eligibility.servicesCount > 0) {
      records.push(
        t('lifecycle.permanentDeleteRecords.operationalRecords', {
          branches: eligibility.branchesCount,
          services: eligibility.servicesCount,
        }),
      )
    }
    return records
  }, [eligibility, t])

  const localizedDisposableRecords = React.useMemo(() => {
    if (!eligibility) return []
    const records: string[] = []
    if (eligibility.membersCount > 0) {
      records.push(
        t('lifecycle.permanentDeleteRecords.memberships', {
          count: eligibility.membersCount,
        }),
      )
    }
    if (eligibility.invitationsCount > 0) {
      records.push(
        t('lifecycle.permanentDeleteRecords.invitations', {
          count: eligibility.invitationsCount,
        }),
      )
    }
    return records
  }, [eligibility, t])

  if (!active) {
    return null
  }

  const activeTenant = active.tenant
  const activeAction = active.action

  if (activeAction === 'activate') {
    return (
      <AlertDialog
        open={isOpen}
        onOpenChange={(next) => {
          if (!next && !activateMutation.isPending) onClose()
        }}
        onOpenChangeComplete={(nextOpen) => {
          if (!nextOpen) setLastState(null)
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t('lifecycle.activateTitle')}</AlertDialogTitle>
            <AlertDialogDescription>
              {t('lifecycle.activateDescription', { name: activeTenant.name })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={activateMutation.isPending}>
              {t('actions.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              disabled={activateMutation.isPending}
              onClick={() =>
                void activateMutation.mutateAsync(activeTenant.id).then(onClose)
              }
            >
              {activateMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('actions.activate')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    )
  }

  if (activeAction === 'restore') {
    return (
      <AlertDialog
        open={isOpen}
        onOpenChange={(next) => {
          if (!next && !restoreMutation.isPending) onClose()
        }}
        onOpenChangeComplete={(nextOpen) => {
          if (!nextOpen) setLastState(null)
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t('lifecycle.restoreTitle')}</AlertDialogTitle>
            <AlertDialogDescription>
              {t('lifecycle.restoreDescription', { name: activeTenant.name })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={restoreMutation.isPending}>
              {t('actions.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              disabled={restoreMutation.isPending}
              onClick={() =>
                void restoreMutation.mutateAsync(activeTenant.id).then(onClose)
              }
            >
              {restoreMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('actions.restore')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    )
  }

  if (activeAction === 'suspend') {
    return (
      <Dialog
        open={isOpen}
        onOpenChange={(next) => {
          if (!next && !suspendMutation.isPending) onClose()
        }}
        onOpenChangeComplete={(nextOpen) => {
          if (!nextOpen) setLastState(null)
        }}
      >
        <DialogContent className="w-[min(95vw,480px)]">
          <DialogHeader className="text-start">
            <DialogTitle>{t('lifecycle.suspendTitle')}</DialogTitle>
            <DialogDescription>
              {t('lifecycle.suspendDescription', { name: activeTenant.name })}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="suspend-reason">{t('lifecycle.suspendReason')}</Label>
            <Textarea
              id="suspend-reason"
              rows={3}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t('lifecycle.suspendReasonPlaceholder')}
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={suspendMutation.isPending}
              onClick={onClose}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={
                reason.trim().length < 3 || suspendMutation.isPending
              }
              onClick={() =>
                void suspendMutation
                  .mutateAsync({ id: activeTenant.id, reason: reason.trim() })
                  .then(onClose)
              }
            >
              {suspendMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('actions.suspend')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    )
  }

  if (activeAction === 'softDelete') {
    return (
      <Dialog
        open={isOpen}
        onOpenChange={(next) => {
          if (!next && !softDeleteMutation.isPending) onClose()
        }}
        onOpenChangeComplete={(nextOpen) => {
          if (!nextOpen) setLastState(null)
        }}
      >
        <DialogContent className="w-[min(95vw,480px)]">
          <DialogHeader className="text-start">
            <DialogTitle>{t('lifecycle.softDeleteTitle')}</DialogTitle>
            <DialogDescription>
              {t('lifecycle.softDeleteDescription', { name: activeTenant.name })}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="soft-delete-reason">
              {t('lifecycle.softDeleteReason')}
            </Label>
            <Textarea
              id="soft-delete-reason"
              rows={2}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={softDeleteMutation.isPending}
              onClick={onClose}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={softDeleteMutation.isPending}
              onClick={() =>
                void softDeleteMutation
                  .mutateAsync({ id: activeTenant.id, reason: reason.trim() || undefined })
                  .then(onClose)
              }
            >
              {softDeleteMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('actions.softDelete')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    )
  }

  const confirmedMatch =
    confirmationText.trim().toLowerCase() === activeTenant.name.trim().toLowerCase() ||
    confirmationText.trim().toLowerCase() === activeTenant.slug.trim().toLowerCase()

  return (
    <Dialog
      open={isOpen}
      onOpenChange={(next) => {
        if (!next && !permanentDeleteMutation.isPending) onClose()
      }}
      onOpenChangeComplete={(nextOpen) => {
        if (!nextOpen) setLastState(null)
      }}
    >
      <DialogContent className="w-[min(95vw,520px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('lifecycle.permanentDeleteTitle')}</DialogTitle>
          <DialogDescription>
            {t('lifecycle.permanentDeleteDescription')}
          </DialogDescription>
        </DialogHeader>

        {isEligibilityLoading ? (
          <Skeleton className="h-28 w-full rounded-xl" />
        ) : isEligibilityError ? (
          <div className="rounded-lg border border-destructive/40 bg-destructive/10 p-3 text-xs text-destructive">
            {t('lifecycle.eligibilityError')}
          </div>
        ) : (
          eligibility && (
            <div className="space-y-3 text-xs">
              {localizedBlockingReasons.length > 0 && (
                <div className="rounded-lg border border-destructive/40 bg-destructive/10 p-3 space-y-1">
                  <div className="font-semibold text-destructive">
                    {t('lifecycle.blockingTitle')}
                  </div>
                  <ul className="list-disc ps-4 text-foreground">
                    {localizedBlockingReasons.map((r) => (
                      <li key={r}>{r}</li>
                    ))}
                  </ul>
                </div>
              )}

              {localizedProtectedRecords.length > 0 && (
                <div className="rounded-lg border border-border bg-surface-subtle/40 p-3 space-y-1">
                  <div className="font-semibold text-foreground">
                    {t('lifecycle.protectedTitle')}
                  </div>
                  <div>{localizedProtectedRecords.join(' · ')}</div>
                </div>
              )}

              {localizedDisposableRecords.length > 0 && (
                <div className="rounded-lg border border-border bg-surface-subtle/40 p-3 space-y-1">
                  <div className="font-semibold text-foreground">
                    {t('lifecycle.disposableTitle')}
                  </div>
                  <div>{localizedDisposableRecords.join(' · ')}</div>
                </div>
              )}

              {eligibility.canPermanentlyDelete && (
                <div className="space-y-1.5 pt-1">
                  <Label htmlFor="perm-delete-confirm">
                    {t('lifecycle.confirmationLabel', {
                      name: activeTenant.name,
                      slug: activeTenant.slug,
                    })}
                  </Label>
                  <Input
                    id="perm-delete-confirm"
                    value={confirmationText}
                    onChange={(e) => setConfirmationText(e.target.value)}
                    placeholder={t('lifecycle.confirmationPlaceholder')}
                  />
                </div>
              )}
            </div>
          )
        )}

        <DialogFooter>
          <Button
            type="button"
            variant="outline"
            disabled={permanentDeleteMutation.isPending}
            onClick={onClose}
          >
            {t('actions.cancel')}
          </Button>
          <Button
            type="button"
            variant="destructive"
            disabled={
              !eligibility?.canPermanentlyDelete ||
              !confirmedMatch ||
              permanentDeleteMutation.isPending
            }
            onClick={() =>
              void permanentDeleteMutation
                .mutateAsync({
                  id: activeTenant.id,
                  confirmationText: confirmationText.trim(),
                })
                .then(onClose)
            }
          >
            {permanentDeleteMutation.isPending && (
              <Spinner className="me-1.5 size-4" />
            )}
            {t('actions.permanentDelete')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
