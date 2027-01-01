import * as React from 'react'
import { AlertTriangleIcon, ShieldAlertIcon } from 'lucide-react'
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
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { usePlatformRole, useUpdateRolePermissions } from '../hooks/use-roles'
import type { RoleListItem } from '../roles-types'
import { PermissionSelector } from './PermissionSelector'

const SENSITIVE_PERMISSIONS = new Set([
  'Platform.Roles.ManagePermissions',
  'Platform.Roles.Delete',
])

interface RolePermissionsDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  role: RoleListItem | null
}

export function RolePermissionsDialog({
  open,
  onOpenChange,
  role,
}: RolePermissionsDialogProps) {
  const { t } = useTranslation('roles')

  const { data: roleDetail, isLoading } = usePlatformRole(
    open && role ? role.id : null,
  )
  const updatePermissions = useUpdateRolePermissions()

  const [selected, setSelected] = React.useState<string[]>([])
  const [confirmSensitiveOpen, setConfirmSensitiveOpen] = React.useState(false)
  const [discardAlertOpen, setDiscardAlertOpen] = React.useState(false)

  React.useEffect(() => {
    if (roleDetail?.permissions) {
      setSelected(roleDetail.permissions)
    }
  }, [roleDetail])

  React.useEffect(() => {
    if (!open) {
      setConfirmSensitiveOpen(false)
      setDiscardAlertOpen(false)
    }
  }, [open])

  const initialSet = React.useMemo(
    () => new Set(roleDetail?.permissions ?? []),
    [roleDetail?.permissions],
  )
  const currentSet = React.useMemo(() => new Set(selected), [selected])

  const hasUnsavedChanges = React.useMemo(() => {
    if (!roleDetail) return false
    if (initialSet.size !== currentSet.size) return true
    for (const key of initialSet) {
      if (!currentSet.has(key)) return true
    }
    return false
  }, [roleDetail, initialSet, currentSet])

  const sensitiveChanged = React.useMemo(() => {
    for (const key of SENSITIVE_PERMISSIONS) {
      if (initialSet.has(key) !== currentSet.has(key)) {
        return true
      }
    }
    return false
  }, [initialSet, currentSet])

  const handleOpenChange = (nextOpen: boolean) => {
    if (!nextOpen && hasUnsavedChanges && !updatePermissions.isPending) {
      setDiscardAlertOpen(true)
      return
    }
    onOpenChange(nextOpen)
  }

  const executeSave = () => {
    if (!role) return
    updatePermissions.mutate(
      { id: role.id, permissions: selected },
      {
        onSuccess: () => {
          setConfirmSensitiveOpen(false)
          onOpenChange(false)
        },
      },
    )
  }

  const handleSaveClick = () => {
    if (sensitiveChanged) {
      setConfirmSensitiveOpen(true)
      return
    }
    executeSave()
  }

  const isSystem = Boolean(role?.isSystemRole)

  return (
    <>
      <Dialog open={open} onOpenChange={handleOpenChange}>
        <DialogContent className="flex max-h-[88dvh] w-[min(95vw,920px)] max-w-[min(95vw,920px)] sm:max-w-[min(95vw,920px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg">
          <DialogHeader className="shrink-0 border-b border-border px-6 py-4 pe-12 text-start">
            <div className="flex flex-wrap items-center gap-2.5">
              <DialogTitle className="text-lg font-bold text-foreground">
                {t('permissionsEditor.title')}
              </DialogTitle>
              <Badge variant="secondary" className="tabular-nums">
                {t('permissionsEditor.selectedCount', {
                  count: selected.length,
                })}
              </Badge>
            </div>
            <DialogDescription className="text-sm text-muted-foreground">
              {t('permissionsEditor.subtitle', { name: role?.name ?? '' })}
            </DialogDescription>
          </DialogHeader>

          <div className="min-h-0 flex-1 space-y-4 overflow-y-auto px-6 py-5">
            {isSystem && (
              <div className="flex items-center gap-2 rounded-lg border border-warning/35 bg-warning/15 p-3 text-sm text-warning-foreground">
                <ShieldAlertIcon className="size-4 shrink-0" />
                <span>{t('permissionsEditor.systemProtected')}</span>
              </div>
            )}

            {hasUnsavedChanges && !isSystem && (
              <div className="flex items-center gap-2 rounded-lg border border-primary/30 bg-primary/5 px-3.5 py-2 text-xs font-medium text-primary">
                <AlertTriangleIcon className="size-4 shrink-0" />
                <span>{t('permissionsEditor.unsavedChanges')}</span>
              </div>
            )}

            {isLoading ? (
              <div className="space-y-3">
                <Skeleton className="h-10 w-full" />
                <Skeleton className="h-24 w-full" />
                <Skeleton className="h-24 w-full" />
              </div>
            ) : (
              <PermissionSelector
                selectedPermissions={selected}
                onChange={setSelected}
                columns={1}
                collapsible
                defaultCollapsed
                hideTechnicalKeysByDefault
                disabled={isSystem || updatePermissions.isPending}
              />
            )}
          </div>

          <DialogFooter className="shrink-0 flex-row items-center justify-end gap-3 border-t border-border bg-surface-subtle/40 px-6 py-4">
            <Button
              type="button"
              variant="outline"
              onClick={() => handleOpenChange(false)}
              disabled={updatePermissions.isPending}
            >
              {t('permissionsEditor.cancel')}
            </Button>
            {!isSystem && (
              <Button
                type="button"
                onClick={handleSaveClick}
                disabled={!hasUnsavedChanges || updatePermissions.isPending}
              >
                {updatePermissions.isPending ? (
                  <>
                    <Spinner />
                    <span>{t('permissionsEditor.saving')}</span>
                  </>
                ) : (
                  t('permissionsEditor.save')
                )}
              </Button>
            )}
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Sensitive Permission Confirmation */}
      <AlertDialog
        open={confirmSensitiveOpen}
        onOpenChange={setConfirmSensitiveOpen}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('permissionsEditor.sensitiveConfirmTitle')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('permissionsEditor.sensitiveConfirmDescription')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={updatePermissions.isPending}>
              {t('permissionsEditor.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              onClick={executeSave}
              disabled={updatePermissions.isPending}
            >
              {updatePermissions.isPending ? (
                <Spinner />
              ) : (
                t('permissionsEditor.sensitiveConfirmProceed')
              )}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      {/* Discard Unsaved Changes Confirmation */}
      <AlertDialog open={discardAlertOpen} onOpenChange={setDiscardAlertOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t('discardDialog.title')}</AlertDialogTitle>
            <AlertDialogDescription>
              {t('discardDialog.description')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t('discardDialog.keepEditing')}</AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => {
                setDiscardAlertOpen(false)
                onOpenChange(false)
              }}
            >
              {t('discardDialog.confirm')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
