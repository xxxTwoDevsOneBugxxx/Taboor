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
import { Spinner } from '#/components/ui/spinner'
import { useRequestEmailChange } from '../hooks/use-users'
import { changeEmailSchema } from '../users-schema'
import type { UserListItem } from '../users-types'

interface ChangeUserEmailDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  user: UserListItem | null
}

export function ChangeUserEmailDialog({
  open,
  onOpenChange,
  user,
}: ChangeUserEmailDialogProps) {
  const { t } = useTranslation('users')
  const requestEmailChange = useRequestEmailChange()
  const [newEmail, setNewEmail] = React.useState('')
  const [error, setError] = React.useState<string | null>(null)

  React.useEffect(() => {
    if (open) {
      setNewEmail('')
      setError(null)
    }
  }, [open])

  if (!user) return null

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    setError(null)
    const parsed = changeEmailSchema.safeParse({ newEmail })
    if (!parsed.success) {
      setError(t('form.validation.email'))
      return
    }
    requestEmailChange.mutate(
      { id: user.id, newEmail: parsed.data.newEmail },
      { onSuccess: () => onOpenChange(false) },
    )
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) =>
        !requestEmailChange.isPending && onOpenChange(next)
      }
    >
      <DialogContent className="w-[min(95vw,480px)] max-w-[min(95vw,480px)] sm:max-w-[min(95vw,480px)]">
        <DialogHeader>
          <DialogTitle>{t('changeEmail.title')}</DialogTitle>
          <DialogDescription>
            {user.isActivated
              ? t('changeEmail.activeDescription', { email: user.email })
              : t('changeEmail.invitedDescription', { email: user.email })}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="new-user-email">{t('changeEmail.newEmail')}</Label>
            <Input
              id="new-user-email"
              type="email"
              value={newEmail}
              onChange={(e) => setNewEmail(e.target.value)}
              disabled={requestEmailChange.isPending}
              placeholder="name@company.com"
              aria-invalid={Boolean(error)}
            />
            {error && <p className="text-xs text-destructive">{error}</p>}
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={requestEmailChange.isPending}
            >
              {t('form.cancel')}
            </Button>
            <Button type="submit" disabled={requestEmailChange.isPending}>
              {requestEmailChange.isPending ? (
                <Spinner />
              ) : (
                t('changeEmail.submit')
              )}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
