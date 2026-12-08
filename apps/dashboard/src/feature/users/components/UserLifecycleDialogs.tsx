import * as React from 'react'
import { AlertTriangleIcon, ShieldAlertIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import {
  useCancelInvitation,
  usePermanentDeleteEligibility,
  usePermanentDeleteUser,
  useResendInvitation,
  useResetUserPassword,
  useRestoreUser,
  useRevokeAllUserSessions,
  useSoftDeleteUser,
  useUnblockUser,
} from '../hooks/use-users'
import type { UserListItem } from '../users-types'

export type UserLifecycleAction =
  | 'resendInvitation'
  | 'cancelInvitation'
  | 'unblock'
  | 'resetPassword'
  | 'revokeAllSessions'
  | 'softDelete'
  | 'restore'
  | 'permanentDelete'
  | null

interface UserLifecycleDialogsProps {
  user: UserListItem | null
  action: UserLifecycleAction
  onClose: () => void
}

export function UserLifecycleDialogs({
  user,
  action,
  onClose,
}: UserLifecycleDialogsProps) {
  const { t, i18n } = useTranslation('users')
  const isArabic = i18n.language.startsWith('ar')
  const [confirmEmail, setConfirmEmail] = React.useState('')

  const resendInvitation = useResendInvitation()
  const cancelInvitation = useCancelInvitation()
  const unblockUser = useUnblockUser()
  const resetPassword = useResetUserPassword()
  const revokeAllSessions = useRevokeAllUserSessions()
  const softDeleteUser = useSoftDeleteUser()
  const restoreUser = useRestoreUser()
  const permanentDeleteUser = usePermanentDeleteUser()

  const isPermanentDelete = action === 'permanentDelete'
  const eligibilityQuery = usePermanentDeleteEligibility(
    isPermanentDelete ? (user?.id ?? null) : null,
    Boolean(user) && isPermanentDelete,
  )

  React.useEffect(() => {
    setConfirmEmail('')
  }, [user?.id, action])

  if (!user || !action) return null

  const isPending =
    resendInvitation.isPending ||
    cancelInvitation.isPending ||
    unblockUser.isPending ||
    resetPassword.isPending ||
    revokeAllSessions.isPending ||
    softDeleteUser.isPending ||
    restoreUser.isPending ||
    permanentDeleteUser.isPending

  const isDestructive =
    action === 'cancelInvitation' ||
    action === 'revokeAllSessions' ||
    action === 'softDelete' ||
    action === 'permanentDelete'

  const eligibility = eligibilityQuery.data
  const permanentDeleteBlocked =
    isPermanentDelete &&
    (eligibilityQuery.isLoading ||
      eligibilityQuery.isError ||
      !eligibility?.canPermanentlyDelete)

  const emailMatches =
    !isPermanentDelete ||
    confirmEmail.trim().toLowerCase() === user.email.trim().toLowerCase()

  const canConfirm = emailMatches && !permanentDeleteBlocked

  const handleConfirm = () => {
    if (!canConfirm) return
    switch (action) {
      case 'resendInvitation':
        resendInvitation.mutate(user.id, { onSuccess: onClose })
        break
      case 'cancelInvitation':
        cancelInvitation.mutate(user.id, { onSuccess: onClose })
        break
      case 'unblock':
        unblockUser.mutate(user.id, { onSuccess: onClose })
        break
      case 'resetPassword':
        resetPassword.mutate(user.id, { onSuccess: onClose })
        break
      case 'revokeAllSessions':
        revokeAllSessions.mutate(user.id, { onSuccess: onClose })
        break
      case 'softDelete':
        softDeleteUser.mutate(user.id, { onSuccess: onClose })
        break
      case 'restore':
        restoreUser.mutate(user.id, { onSuccess: onClose })
        break
      case 'permanentDelete':
        permanentDeleteUser.mutate(
          { id: user.id, confirmEmail: confirmEmail.trim() },
          { onSuccess: onClose },
        )
        break
    }
  }

  return (
    <AlertDialog
      open={Boolean(action)}
      onOpenChange={(open) => !open && !isPending && onClose()}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{t(`lifecycle.${action}.title`)}</AlertDialogTitle>
          <AlertDialogDescription>
            {t(`lifecycle.${action}.description`, {
              name: user.fullName,
              email: user.email,
            })}
          </AlertDialogDescription>
        </AlertDialogHeader>

        {isPermanentDelete && (
          <div className="space-y-3">
            {eligibilityQuery.isLoading ? (
              <div className="space-y-2 rounded-lg border border-border p-3">
                <p className="text-xs text-muted-foreground">
                  {t('lifecycle.permanentDelete.checkingEligibility')}
                </p>
                <Skeleton className="h-4 w-3/4" />
                <Skeleton className="h-4 w-1/2" />
              </div>
            ) : eligibilityQuery.isError ? (
              <div className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-sm text-destructive">
                <ShieldAlertIcon className="mt-0.5 size-4 shrink-0" />
                <span>{t('lifecycle.permanentDelete.eligibilityError')}</span>
              </div>
            ) : eligibility && !eligibility.canPermanentlyDelete ? (
              <div className="space-y-1.5 rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-sm text-destructive">
                <div className="flex items-center gap-2 font-semibold">
                  <ShieldAlertIcon className="size-4 shrink-0" />
                  <span>{t('lifecycle.permanentDelete.blockedTitle')}</span>
                </div>
                <ul className="list-disc space-y-1 ps-5 text-xs">
                  {eligibility.blockingReasons.map((reason) => (
                    <li key={`${reason.code}-${reason.resourceName ?? ''}`}>
                      {isArabic ? reason.messageAr : reason.messageEn}
                    </li>
                  ))}
                </ul>
              </div>
            ) : (
              eligibility && (
                <>
                  {eligibility.removableMemberships.length > 0 && (
                    <div className="space-y-1.5 rounded-lg border border-warning/40 bg-warning/10 p-3 text-xs text-foreground">
                      <div className="flex items-center gap-2 font-semibold text-warning-foreground dark:text-warning">
                        <AlertTriangleIcon className="size-4 shrink-0" />
                        <span>
                          {t('lifecycle.permanentDelete.removableMembershipsTitle')}
                        </span>
                      </div>
                      <p className="text-muted-foreground">
                        {t(
                          'lifecycle.permanentDelete.removableMembershipsDescription',
                        )}
                      </p>
                      <ul className="list-disc space-y-0.5 ps-5">
                        {eligibility.removableMemberships.map((m) => (
                          <li key={m.membershipId}>
                            {m.tenantName} — {t(`memberships.roles.${m.role}`)}
                          </li>
                        ))}
                      </ul>
                    </div>
                  )}

                  <p className="rounded-lg border border-border bg-surface-subtle/50 px-3 py-2 text-xs text-muted-foreground">
                    {t('lifecycle.permanentDelete.cleanupSummary', {
                      roles: eligibility.rolesCount,
                      sessions: eligibility.sessionsCount,
                      invitations: eligibility.invitationsCount,
                    })}
                  </p>

                  <div className="space-y-1.5">
                    <Label htmlFor="permanent-delete-email">
                      {t('lifecycle.permanentDelete.confirmEmailLabel', {
                        email: user.email,
                      })}
                    </Label>
                    <Input
                      id="permanent-delete-email"
                      value={confirmEmail}
                      onChange={(e) => setConfirmEmail(e.target.value)}
                      disabled={isPending}
                      placeholder={user.email}
                    />
                  </div>
                </>
              )
            )}
          </div>
        )}

        <AlertDialogFooter>
          <AlertDialogCancel disabled={isPending} onClick={onClose}>
            {t('form.cancel')}
          </AlertDialogCancel>
          <Button
            type="button"
            variant={isDestructive ? 'destructive' : 'default'}
            disabled={isPending || !canConfirm}
            onClick={handleConfirm}
          >
            {isPending ? <Spinner /> : t(`lifecycle.${action}.confirm`)}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
