import * as React from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Label } from '#/components/ui/label'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { extractTenantErrorMessage } from '#/feature/tenants/hooks/use-tenants'
import { formatLocalDateTime } from '#/lib/date-format'
import { useUndoCancellation } from '../../hooks/use-subscriptions'
import type { SubscriptionActionTarget } from './SubscriptionActionTarget'

interface UndoCancellationDialogProps {
  subscription: SubscriptionActionTarget | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function UndoCancellationDialog({
  subscription,
  open,
  onOpenChange,
}: UndoCancellationDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const [lastSub, setLastSub] = React.useState<SubscriptionActionTarget | null>(null)
  React.useEffect(() => {
    if (subscription) setLastSub(subscription)
  }, [subscription])
  const target = subscription ?? lastSub

  const undoMutation = useUndoCancellation()
  const [restoreAutoRenew, setRestoreAutoRenew] = React.useState(true)

  React.useEffect(() => {
    if (open && target) {
      setRestoreAutoRenew(target.status === 'Active')
    }
  }, [open, target?.id])

  const effectiveDate = target?.scheduledCancellationEffectiveAt
    ? formatLocalDateTime(target.scheduledCancellationEffectiveAt, i18n.language)
    : target?.endDate
      ? formatLocalDateTime(target.endDate, i18n.language)
      : '—'

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!target) return

    undoMutation.mutate(
      {
        id: target.id,
        payload: {
          restoreAutoRenew: target.status === 'Active' ? restoreAutoRenew : false,
        },
      },
      {
        onSuccess: () => {
          toast.add({
            title: t('toasts.cancellationUndone'),
            type: 'success',
          })
          onOpenChange(false)
        },
        onError: (err) => {
          toast.add({ title: extractTenantErrorMessage(err), type: 'error' })
        },
      },
    )
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (undoMutation.isPending && !next) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(next) => {
        if (!next) setLastSub(null)
      }}
    >
      <DialogContent className="sm:max-w-[480px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.undoCancel.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.undoCancel.description', {
              company: target?.tenantName ?? '',
            })}
          </DialogDescription>
        </DialogHeader>

        {target ? (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="rounded-lg border border-border/70 bg-muted/30 p-3 text-sm text-muted-foreground">
              {t('dialogs.undoCancel.notice', { date: effectiveDate })}
            </div>

            {target.status === 'Active' ? (
              <div className="flex items-center gap-2.5 rounded-lg border border-border/70 p-3">
                <Checkbox
                  id="undo-cancel-autorenew"
                  checked={restoreAutoRenew}
                  onCheckedChange={(c) => setRestoreAutoRenew(c === true)}
                />
                <Label
                  htmlFor="undo-cancel-autorenew"
                  className="cursor-pointer font-medium"
                >
                  {t('dialogs.undoCancel.restoreAutoRenewLabel')}
                </Label>
              </div>
            ) : null}

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={undoMutation.isPending}
                onClick={() => onOpenChange(false)}
              >
                {t('dialogs.cancelButton')}
              </Button>
              <Button type="submit" disabled={undoMutation.isPending}>
                {undoMutation.isPending ? <Spinner /> : null}
                {t('dialogs.undoCancel.submit')}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}
