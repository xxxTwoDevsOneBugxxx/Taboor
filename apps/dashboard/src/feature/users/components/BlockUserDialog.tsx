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
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import { useBlockUser, usePlatformUser } from '../hooks/use-users'
import { blockUserSchema } from '../users-schema'
import type { UserListItem } from '../users-types'

type BlockDurationOption =
  | '1h'
  | '6h'
  | '24h'
  | '3d'
  | '7d'
  | '14d'
  | '30d'
  | '90d'
  | 'custom'
  | 'indefinite'

function computeBlockedUntil(
  duration: BlockDurationOption,
  customValue: string,
): Date | null {
  const now = Date.now()
  switch (duration) {
    case '1h':
      return new Date(now + 1 * 3600_000)
    case '6h':
      return new Date(now + 6 * 3600_000)
    case '24h':
      return new Date(now + 24 * 3600_000)
    case '3d':
      return new Date(now + 3 * 86400_000)
    case '7d':
      return new Date(now + 7 * 86400_000)
    case '14d':
      return new Date(now + 14 * 86400_000)
    case '30d':
      return new Date(now + 30 * 86400_000)
    case '90d':
      return new Date(now + 90 * 86400_000)
    case 'custom': {
      if (!customValue) return null
      const parsed = new Date(customValue)
      return Number.isNaN(parsed.getTime()) ? null : parsed
    }
    case 'indefinite':
      return null
  }
}

function toLocalDateTimeInput(iso: string): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return ''
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

interface BlockUserDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  user: UserListItem | null
}

export function BlockUserDialog({
  open,
  onOpenChange,
  user,
}: BlockUserDialogProps) {
  const { t, i18n } = useTranslation('users')
  const blockUser = useBlockUser()
  const { data: detail } = usePlatformUser(
    open && user?.isBlocked ? user.id : null,
  )
  const [reason, setReason] = React.useState('')
  const [duration, setDuration] = React.useState<BlockDurationOption>('24h')
  const [customDate, setCustomDate] = React.useState('')
  const [error, setError] = React.useState<string | null>(null)
  const prefilledForUserRef = React.useRef<string | null>(null)

  React.useEffect(() => {
    if (!open) {
      prefilledForUserRef.current = null
      return
    }
    setReason('')
    setDuration(user?.isBlocked && !user.blockedUntil ? 'indefinite' : '24h')
    setCustomDate(
      user?.isBlocked && user.blockedUntil
        ? toLocalDateTimeInput(user.blockedUntil)
        : '',
    )
    setError(null)
  }, [open, user?.id, user?.isBlocked, user?.blockedUntil])

  React.useEffect(() => {
    if (!open || !user?.isBlocked || !detail) return
    if (prefilledForUserRef.current === detail.id) return
    prefilledForUserRef.current = detail.id
    if (detail.blockReason) {
      setReason(detail.blockReason)
    }
    if (!detail.blockedUntil) {
      setDuration('indefinite')
      setCustomDate('')
    } else if (new Date(detail.blockedUntil).getTime() > Date.now()) {
      setDuration('custom')
      setCustomDate(toLocalDateTimeInput(detail.blockedUntil))
    }
  }, [open, user?.isBlocked, detail])

  if (!user) return null

  const isUpdating = user.isBlocked
  const resolvedExpiration = computeBlockedUntil(duration, customDate)

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    setError(null)
    const parsed = blockUserSchema.safeParse({
      reason,
      duration,
      customBlockedUntil: customDate || undefined,
    })
    if (!parsed.success) {
      setError(t('block.reasonRequired'))
      return
    }
    if (
      duration === 'custom' &&
      (!resolvedExpiration || resolvedExpiration.getTime() <= Date.now())
    ) {
      setError(t('block.customDateFuture'))
      return
    }

    blockUser.mutate(
      {
        id: user.id,
        reason: parsed.data.reason,
        blockedUntil: resolvedExpiration ? resolvedExpiration.toISOString() : null,
      },
      { onSuccess: () => onOpenChange(false) },
    )
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => !blockUser.isPending && onOpenChange(next)}
    >
      <DialogContent className="w-[min(95vw,520px)] max-w-[min(95vw,520px)] sm:max-w-[min(95vw,520px)]">
        <DialogHeader>
          <DialogTitle>
            {isUpdating ? t('block.updateTitle') : t('block.title')}
          </DialogTitle>
          <DialogDescription>
            {t('block.description', { name: user.fullName, email: user.email })}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="block-reason">{t('block.reasonLabel')}</Label>
            <Textarea
              id="block-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              disabled={blockUser.isPending}
              placeholder={t('block.reasonPlaceholder')}
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="block-duration">{t('block.durationLabel')}</Label>
            <Select
              value={duration}
              onValueChange={(v) => setDuration(v as BlockDurationOption)}
              disabled={blockUser.isPending}
            >
              <SelectTrigger id="block-duration">
                <SelectValue>
                  {(val) => t(`block.durations.${String(val || '24h')}`)}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="1h">{t('block.durations.1h')}</SelectItem>
                <SelectItem value="6h">{t('block.durations.6h')}</SelectItem>
                <SelectItem value="24h">{t('block.durations.24h')}</SelectItem>
                <SelectItem value="3d">{t('block.durations.3d')}</SelectItem>
                <SelectItem value="7d">{t('block.durations.7d')}</SelectItem>
                <SelectItem value="14d">{t('block.durations.14d')}</SelectItem>
                <SelectItem value="30d">{t('block.durations.30d')}</SelectItem>
                <SelectItem value="90d">{t('block.durations.90d')}</SelectItem>
                <SelectItem value="custom">
                  {t('block.durations.custom')}
                </SelectItem>
                <SelectItem value="indefinite">
                  {t('block.durations.indefinite')}
                </SelectItem>
              </SelectContent>
            </Select>
          </div>

          {duration === 'custom' && (
            <div className="space-y-1.5">
              <Label htmlFor="block-custom-date">
                {t('block.customDateLabel')}
              </Label>
              <Input
                id="block-custom-date"
                type="datetime-local"
                value={customDate}
                onChange={(e) => setCustomDate(e.target.value)}
                disabled={blockUser.isPending}
              />
            </div>
          )}

          <div className="rounded-lg border border-border bg-surface-subtle px-3 py-2 text-xs text-muted-foreground">
            <span className="font-medium text-foreground">
              {t('block.expiresLabel')}:{' '}
            </span>
            {duration === 'indefinite'
              ? t('block.neverExpires')
              : resolvedExpiration
                ? resolvedExpiration.toLocaleString(
                    i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US',
                  )
                : '—'}
          </div>

          {error && <p className="text-xs text-destructive">{error}</p>}

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={blockUser.isPending}
            >
              {t('form.cancel')}
            </Button>
            <Button
              type="submit"
              variant="destructive"
              disabled={blockUser.isPending}
            >
              {blockUser.isPending ? (
                <Spinner />
              ) : isUpdating ? (
                t('block.updateConfirm')
              ) : (
                t('block.confirm')
              )}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
