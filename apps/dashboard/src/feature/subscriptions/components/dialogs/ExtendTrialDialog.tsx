import * as React from 'react'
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
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { extractTenantErrorMessage } from '#/feature/tenants/hooks/use-tenants'
import { formatLocalDateTime } from '#/lib/date-format'
import { useExtendTrial } from '../../hooks/use-subscriptions'
import type { SubscriptionActionTarget } from './SubscriptionActionTarget'

interface ExtendTrialDialogProps {
  subscription: SubscriptionActionTarget | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function ExtendTrialDialog({
  subscription,
  open,
  onOpenChange,
}: ExtendTrialDialogProps) {
  const { t, i18n } = useTranslation('subscriptions')
  const [lastSub, setLastSub] = React.useState<SubscriptionActionTarget | null>(null)
  React.useEffect(() => {
    if (subscription) setLastSub(subscription)
  }, [subscription])
  const target = subscription ?? lastSub

  const extendMutation = useExtendTrial()
  const [preset, setPreset] = React.useState<'7' | '14' | '30' | 'custom'>('7')
  const [customDays, setCustomDays] = React.useState('7')
  const [reason, setReason] = React.useState('')

  React.useEffect(() => {
    if (open) {
      setPreset('7')
      setCustomDays('7')
      setReason('')
    }
  }, [open, target?.id])

  const additionalDays =
    preset === 'custom'
      ? Number.parseInt(customDays, 10) || 0
      : Number.parseInt(preset, 10)

  const currentTrialEnd = target?.trialEndsAt ?? target?.endDate ?? null
  const projectedEnd = React.useMemo(() => {
    if (!currentTrialEnd || additionalDays <= 0) return null
    const base = new Date(currentTrialEnd)
    const now = new Date()
    const effectiveBase = base > now ? base : now
    return new Date(effectiveBase.getTime() + additionalDays * 86_400_000).toISOString()
  }, [currentTrialEnd, additionalDays])

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!target || additionalDays < 1 || additionalDays > 90 || reason.trim().length < 3) {
      return
    }

    extendMutation.mutate(
      {
        id: target.id,
        payload: {
          additionalDays,
          reason: reason.trim(),
        },
      },
      {
        onSuccess: () => {
          toast.add({ title: t('toasts.trialExtended'), type: 'success' })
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
        if (extendMutation.isPending && !next) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(next) => {
        if (!next) setLastSub(null)
      }}
    >
      <DialogContent className="sm:max-w-[500px]">
        <DialogHeader>
          <DialogTitle>{t('dialogs.extendTrial.title')}</DialogTitle>
          <DialogDescription>
            {t('dialogs.extendTrial.description', {
              company: target?.tenantName ?? '',
            })}
          </DialogDescription>
        </DialogHeader>

        {target ? (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="space-y-2">
              <Label>{t('dialogs.extendTrial.presetLabel')}</Label>
              <SegmentedControl
                value={preset}
                onValueChange={(v) =>
                  setPreset(v)
                }
                ariaLabel={t('dialogs.extendTrial.presetLabel')}
                className="w-full"
                options={[
                  { value: '7', label: t('dialogs.extendTrial.days7') },
                  { value: '14', label: t('dialogs.extendTrial.days14') },
                  { value: '30', label: t('dialogs.extendTrial.days30') },
                  { value: 'custom', label: t('dialogs.extendTrial.custom') },
                ]}
              />
              {preset === 'custom' ? (
                <div className="space-y-1.5 pt-1">
                  <Label htmlFor="extend-trial-days">
                    {t('dialogs.extendTrial.customDaysLabel')}
                  </Label>
                  <Input
                    id="extend-trial-days"
                    type="number"
                    min={1}
                    max={90}
                    value={customDays}
                    onChange={(e) => setCustomDays(e.target.value)}
                  />
                </div>
              ) : null}
            </div>

            <div className="grid grid-cols-2 gap-3 rounded-lg border border-border/70 bg-muted/30 p-3 text-sm">
              <div>
                <div className="text-xs text-muted-foreground">
                  {t('dialogs.extendTrial.currentEnd')}
                </div>
                <div className="mt-1 font-medium tabular-nums">
                  {currentTrialEnd
                    ? formatLocalDateTime(currentTrialEnd, i18n.language)
                    : '—'}
                </div>
              </div>
              <div>
                <div className="text-xs text-muted-foreground">
                  {t('dialogs.extendTrial.projectedEnd')}
                </div>
                <div className="mt-1 font-medium tabular-nums">
                  {projectedEnd
                    ? formatLocalDateTime(projectedEnd, i18n.language)
                    : '—'}
                </div>
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="extend-trial-reason">
                {t('dialogs.extendTrial.reasonLabel')}
              </Label>
              <Textarea
                id="extend-trial-reason"
                rows={3}
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder={t('dialogs.extendTrial.reasonPlaceholder')}
                required
              />
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={extendMutation.isPending}
                onClick={() => onOpenChange(false)}
              >
                {t('dialogs.cancelButton')}
              </Button>
              <Button
                type="submit"
                disabled={
                  extendMutation.isPending ||
                  additionalDays < 1 ||
                  additionalDays > 90 ||
                  reason.trim().length < 3
                }
              >
                {extendMutation.isPending ? <Spinner /> : null}
                {t('dialogs.extendTrial.submit')}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}
