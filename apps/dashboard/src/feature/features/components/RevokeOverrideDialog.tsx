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
import { Label } from '#/components/ui/label'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { useRevokeFeatureOverride } from '../hooks/use-features'
import type { FeatureOverrideItem } from '../types/feature-types'

interface RevokeOverrideDialogProps {
  override: FeatureOverrideItem | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function RevokeOverrideDialog({
  override,
  open,
  onOpenChange,
}: RevokeOverrideDialogProps) {
  const { t } = useTranslation('features')
  const revokeMutation = useRevokeFeatureOverride()
  const [reason, setReason] = React.useState('')

  React.useEffect(() => {
    if (open) setReason('')
  }, [open, override?.id])

  const handleConfirm = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!override || !reason.trim() || revokeMutation.isPending) return
    try {
      await revokeMutation.mutateAsync({
        id: override.id,
        payload: {
          reason: reason.trim(),
          expectedConcurrencyStamp: override.concurrencyStamp,
        },
      })
      toast.add({ title: t('toasts.overrideRevoked'), type: 'success' })
      onOpenChange(false)
    } catch {
      toast.add({ title: t('toasts.error'), type: 'error' })
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next && revokeMutation.isPending) return
        onOpenChange(next)
      }}
    >
      <DialogContent className="w-[min(95vw,480px)] max-w-[min(95vw,480px)] sm:max-w-[min(95vw,480px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('revokeDialog.title')}</DialogTitle>
          <DialogDescription>{t('revokeDialog.description')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={(e) => void handleConfirm(e)} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="revoke-reason">{t('revokeDialog.reason')}</Label>
            <Textarea
              id="revoke-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t('revokeDialog.reasonPlaceholder')}
              rows={3}
              required
            />
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={revokeMutation.isPending}
            >
              {t('revokeDialog.cancel')}
            </Button>
            <Button
              type="submit"
              variant="destructive"
              disabled={!reason.trim() || revokeMutation.isPending}
            >
              {revokeMutation.isPending && <Spinner className="me-2 size-4" />}
              {t('revokeDialog.confirm')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
