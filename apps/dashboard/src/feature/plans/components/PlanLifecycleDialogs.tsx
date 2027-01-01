import * as React from 'react'
import { AlertCircleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import type { AxiosError } from 'axios'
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
import { Spinner } from '#/components/ui/spinner'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  useActivatePlan,
  useDeactivatePlan,
  useDeletePlan,
  usePlanDeleteEligibility,
} from '../hooks/use-plans'
import type { Plan } from '../plans-types'

export type PlanLifecycleAction = 'activate' | 'deactivate' | 'delete' | null

interface PlanLifecycleDialogsProps {
  plan: Plan | null
  action: PlanLifecycleAction
  onClose: () => void
}

export function PlanLifecycleDialogs({
  plan,
  action,
  onClose,
}: PlanLifecycleDialogsProps) {
  const { t } = useTranslation('plans')
  const canViewSubscribers = useHasPlatformPermission(
    'Platform.Plans.ViewSubscribers',
  )

  const activateMutation = useActivatePlan()
  const deactivateMutation = useDeactivatePlan()
  const deleteMutation = useDeletePlan()

  const [deleteError, setDeleteError] = React.useState<string | null>(null)

  const isDeleteOpen = Boolean(plan && action === 'delete')
  const {
    data: eligibility,
    isLoading: isCheckingEligibility,
    refetch: refetchEligibility,
  } = usePlanDeleteEligibility(plan?.id ?? null, isDeleteOpen)

  React.useEffect(() => {
    if (isDeleteOpen) {
      setDeleteError(null)
    }
  }, [isDeleteOpen, plan?.id])

  if (!plan || !action) return null

  const isPending =
    activateMutation.isPending ||
    deactivateMutation.isPending ||
    deleteMutation.isPending

  const handleConfirm = async () => {
    if (action === 'activate') {
      await activateMutation.mutateAsync(plan.id)
      onClose()
      return
    }

    if (action === 'deactivate') {
      await deactivateMutation.mutateAsync(plan.id)
      onClose()
      return
    } else {
      setDeleteError(null)
      try {
        await deleteMutation.mutateAsync(plan.id)
        onClose()
      } catch (err) {
        const axErr = err as AxiosError<{ message?: string }>
        setDeleteError(
          axErr.response?.data.message ?? t('toasts.deleteError'),
        )
        void refetchEligibility()
      }
    }
  }

  return (
    <AlertDialog
      open={Boolean(action)}
      onOpenChange={(open) => {
        if (!open && !isPending) onClose()
      }}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>
            {action === 'activate' &&
              t('lifecycle.activateTitle', { name: plan.name })}
            {action === 'deactivate' &&
              t('lifecycle.deactivateTitle', { name: plan.name })}
            {action === 'delete' &&
              t('lifecycle.deleteTitle', { name: plan.name })}
          </AlertDialogTitle>
          <AlertDialogDescription>
            {action === 'activate' &&
              t('lifecycle.activateDescription', { name: plan.name })}
            {action === 'deactivate' &&
              t('lifecycle.deactivateDescription', { name: plan.name })}
            {action === 'delete' &&
              t('lifecycle.deleteDescription', { name: plan.name })}
          </AlertDialogDescription>
        </AlertDialogHeader>

        {action === 'deactivate' && (
          <div className="space-y-2 rounded-lg border border-border bg-muted/40 p-3 text-xs text-muted-foreground">
            {canViewSubscribers && (
              <div className="flex flex-wrap gap-4 font-medium text-foreground">
                <span>
                  {t('lifecycle.activeSubscribersCount', {
                    count: plan.activeSubscribersCount ?? 0,
                  })}
                </span>
                <span>
                  {t('lifecycle.totalSubscriptionsCount', {
                    count: plan.totalSubscriptionsCount ?? 0,
                  })}
                </span>
              </div>
            )}
            <ul className="list-disc space-y-1 ps-4">
              <li>{t('lifecycle.deactivateEffectNew')}</li>
              <li>{t('lifecycle.deactivateEffectExisting')}</li>
              <li>{t('lifecycle.deactivateEffectRenewal')}</li>
            </ul>
          </div>
        )}

        {action === 'delete' && (
          <div className="space-y-2.5 text-xs">
            {isCheckingEligibility ? (
              <div className="flex items-center gap-2 rounded-lg border border-border p-3 text-muted-foreground">
                <Spinner className="size-4" />
                <span>{t('lifecycle.checkingEligibility')}</span>
              </div>
            ) : eligibility && !eligibility.canDelete ? (
              <div className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-destructive">
                <AlertCircleIcon className="mt-0.5 size-4 shrink-0" />
                <div className="space-y-1">
                  <p className="font-semibold">
                    {t('lifecycle.cannotDeleteTitle', { name: plan.name })}
                  </p>
                  <p>
                    {eligibility.blockingReasonCode === 'PlanIsActive'
                      ? t('tooltips.deleteActiveBlocked')
                      : eligibility.blockingReasonCode === 'PlanHasSubscriptions'
                        ? t('tooltips.deleteReferencedBlocked')
                        : eligibility.blockingReason}
                  </p>
                </div>
              </div>
            ) : (
              <div className="rounded-lg border border-destructive/25 bg-destructive/5 p-3 text-muted-foreground">
                {t('lifecycle.deletePermanentWarning')}
              </div>
            )}

            {deleteError && (
              <div
                role="alert"
                className="rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-destructive"
              >
                {deleteError}
              </div>
            )}
          </div>
        )}

        <AlertDialogFooter>
          <AlertDialogCancel disabled={isPending}>
            {t('form.cancel')}
          </AlertDialogCancel>
          <AlertDialogAction
            onClick={(e) => {
              e.preventDefault()
              void handleConfirm()
            }}
            disabled={
              isPending ||
              (action === 'delete' &&
                (isCheckingEligibility || !eligibility?.canDelete))
            }
            variant={action === 'activate' ? 'default' : 'destructive'}
          >
            {isPending && <Spinner className="me-1.5 size-4" />}
            {action === 'activate' && t('activate')}
            {action === 'deactivate' && t('deactivate')}
            {action === 'delete' && t('delete')}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
