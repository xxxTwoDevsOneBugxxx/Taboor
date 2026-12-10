import * as React from 'react'
import { AlertCircleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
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
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { extractTenantErrorMessage } from '#/feature/tenants/hooks/use-tenants'
import { formatLocalDateTime } from '#/lib/date-format'
import { useScheduleCancellation } from '../../hooks/use-subscriptions'
import type { SubscriptionActionTarget } from './SubscriptionActionTarget'

interface CancelSubscriptionDialogProps {
  subscription: SubscriptionActionTarget | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function CancelSubscriptionDialog({
  subscription,
  open,
  onOpenChange,
}: CancelSubscriptionDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const [lastSub, setLastSub] = React.useState<SubscriptionActionTarget | null>(null)
  React.useEffect(() => {
    if (subscription) setLastSub(subscription)
  }, [subscription])
  const target = subscription ?? lastSub

  const cancelMutation = useScheduleCancellation()
  const [reason, setReason] = React.useState('')

  React.useEffect(() => {
    if (open) setReason('')
  }, [open, target?.id])

  const effectiveDate = target
    ? formatLocalDateTime(
        target.status === 'Trialing' && target.trialEndsAt
          ? target.trialEndsAt
          : target.endDate,
        i18n.language,
      )
    : '—'

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!target || reason.trim().length < 3) return

    cancelMutation.mutate(
      {
        id: target.id,
        payload: { reason: reason.trim() },
      },
      {
        onSuccess: () => {
          toast.add({
            title: t('toasts.cancellationScheduled'),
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
        if (cancelMutation.isPending && !next) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(next) => {
        if (!next) setLastSub(null)
      }}
    >
      <DialogContent className="sm:max-w-[520px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.cancel.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.cancel.description', {
              company: target?.tenantName ?? '',
            })}
          </DialogDescription>
        </DialogHeader>

        {target ? (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="rounded-lg border border-amber-500/35 bg-amber-500/10 p-3 text-sm">
              <div className="flex items-center gap-2 font-medium text-amber-800 dark:text-amber-200">
                <AlertCircleIcon className="size-4 shrink-0" />
                <span>{t('dialogs.cancel.consequencesTitle')}</span>
              </div>
              <ul className="mt-2 list-disc space-y-1 ps-5 text-xs text-muted-foreground">
                <li>
                  {t('dialogs.cancel.consequence1', { date: effectiveDate })}
                </li>
                <li>{t('dialogs.cancel.consequence2')}</li>
                <li>{t('dialogs.cancel.consequence3')}</li>
                <li>
                  {t('dialogs.cancel.consequence4', { date: effectiveDate })}
                </li>
                <li>{t('dialogs.cancel.consequence5')}</li>
              </ul>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="schedule-cancel-reason">
                {t('dialogs.cancel.reasonLabel')}
              </Label>
              <Textarea
                id="schedule-cancel-reason"
                rows={3}
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder={t('dialogs.cancel.reasonPlaceholder')}
                required
              />
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={cancelMutation.isPending}
                onClick={() => onOpenChange(false)}
              >
                {t('dialogs.cancelButton')}
              </Button>
              <Button
                type="submit"
                variant="destructive"
                disabled={cancelMutation.isPending || reason.trim().length < 3}
              >
                {cancelMutation.isPending ? <Spinner /> : null}
                {t('dialogs.cancel.submit')}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}
