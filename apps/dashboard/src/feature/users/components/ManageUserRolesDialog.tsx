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
import { Spinner } from '#/components/ui/spinner'
import { usePlatformUser, useUpdateUserRoles } from '../hooks/use-users'
import type { UserListItem } from '../users-types'
import { RoleMultiSelect } from './RoleMultiSelect'

interface ManageUserRolesDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  user: UserListItem | null
}

export function ManageUserRolesDialog({
  open,
  onOpenChange,
  user,
}: ManageUserRolesDialogProps) {
  const { t } = useTranslation('users')
  const { data: detail, isLoading } = usePlatformUser(
    open && user ? user.id : null,
  )
  const updateRoles = useUpdateUserRoles()
  const [roleIds, setRoleIds] = React.useState<string[]>([])

  React.useEffect(() => {
    if (open && detail) {
      setRoleIds(detail.roles.map((r) => r.id))
    } else if (open && user) {
      setRoleIds(user.roles.map((r) => r.id))
    }
  }, [open, detail, user])

  if (!user) return null

  const handleSave = () => {
    updateRoles.mutate(
      { id: user.id, roleIds },
      { onSuccess: () => onOpenChange(false) },
    )
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => !updateRoles.isPending && onOpenChange(next)}
    >
      <DialogContent className="w-[min(95vw,520px)] max-w-[min(95vw,520px)] sm:max-w-[min(95vw,520px)]">
        <DialogHeader>
          <DialogTitle>{t('manageRoles.title')}</DialogTitle>
          <DialogDescription>
            {t('manageRoles.subtitle', { name: user.fullName })}
          </DialogDescription>
        </DialogHeader>

        <div className="py-2">
          <RoleMultiSelect
            selectedRoleIds={roleIds}
            onChange={setRoleIds}
            existingAssignedRoles={detail?.roles ?? user.roles}
            disabled={updateRoles.isPending || isLoading}
          />
        </div>

        <DialogFooter>
          <Button
            type="button"
            variant="outline"
            onClick={() => onOpenChange(false)}
            disabled={updateRoles.isPending}
          >
            {t('form.cancel')}
          </Button>
          <Button
            type="button"
            onClick={handleSave}
            disabled={updateRoles.isPending || isLoading}
          >
            {updateRoles.isPending ? <Spinner /> : t('manageRoles.save')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
