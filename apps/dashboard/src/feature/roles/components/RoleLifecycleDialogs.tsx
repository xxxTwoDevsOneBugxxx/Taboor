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
import { Spinner } from '#/components/ui/spinner'
import {
  useActivateRole,
  useDeactivateRole,
  useDeleteRole,
} from '../hooks/use-roles'
import type { RoleListItem } from '../roles-types'

export type RoleLifecycleAction = 'activate' | 'deactivate' | 'delete' | null

interface RoleLifecycleDialogsProps {
  role: RoleListItem | null
  action: RoleLifecycleAction
  onClose: () => void
}

export function RoleLifecycleDialogs({
  role,
  action,
  onClose,
}: RoleLifecycleDialogsProps) {
  const { t } = useTranslation('roles')
  const activateRole = useActivateRole()
  const deactivateRole = useDeactivateRole()
  const deleteRole = useDeleteRole()

  const isPending =
    activateRole.isPending || deactivateRole.isPending || deleteRole.isPending

  if (!role || !action) {
    return null
  }

  const handleConfirm = () => {
    if (action === 'activate') {
      activateRole.mutate(role.id, { onSuccess: onClose })
    } else if (action === 'deactivate') {
      deactivateRole.mutate(role.id, { onSuccess: onClose })
    } else {
      deleteRole.mutate(role.id, { onSuccess: onClose })
    }
  }

  const title =
    action === 'activate'
      ? t('lifecycle.activateTitle')
      : action === 'deactivate'
        ? t('lifecycle.deactivateTitle')
        : t('lifecycle.deleteTitle')

  const description =
    action === 'activate'
      ? t('lifecycle.activateDescription', { name: role.name })
      : action === 'deactivate'
        ? t('lifecycle.deactivateDescription', { name: role.name })
        : t('lifecycle.deleteDescription', { name: role.name })

  const confirmLabel =
    action === 'activate'
      ? t('lifecycle.activateConfirm')
      : action === 'deactivate'
        ? t('lifecycle.deactivateConfirm')
        : t('lifecycle.deleteConfirm')

  return (
    <AlertDialog
      open={Boolean(action)}
      onOpenChange={(open) => !open && !isPending && onClose()}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel disabled={isPending} onClick={onClose}>
            {t('form.cancel')}
          </AlertDialogCancel>
          <AlertDialogAction
            variant={action === 'delete' ? 'destructive' : 'default'}
            onClick={handleConfirm}
            disabled={isPending}
          >
            {isPending ? <Spinner /> : confirmLabel}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
