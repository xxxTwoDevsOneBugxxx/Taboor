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
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { useTransferTenantOwnership } from '../hooks/use-tenants'
import type { TenantListItem } from '../types/tenant-types'
import { ExistingUserCombobox } from './ExistingUserCombobox'

interface TransferOwnershipDialogProps {
  tenant: TenantListItem | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function TransferOwnershipDialog({
  tenant,
  open,
  onOpenChange,
}: TransferOwnershipDialogProps) {
  const { t } = useTranslation('tenants')
  const [lastTenant, setLastTenant] = React.useState<TenantListItem | null>(
    tenant,
  )
  if (open && tenant && tenant.id !== lastTenant?.id) {
    setLastTenant(tenant)
  }
  const activeTenant = open ? tenant : lastTenant

  const transferMutation = useTransferTenantOwnership(activeTenant?.id ?? '')

  const [targetUserId, setTargetUserId] = React.useState('')
  const [demoteMode, setDemoteMode] = React.useState<'Admin' | 'Staff' | 'keep'>(
    'Admin',
  )

  React.useEffect(() => {
    if (open) {
      setTargetUserId('')
      setDemoteMode('Admin')
    }
  }, [open, tenant?.id])

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!tenant || !targetUserId || transferMutation.isPending) return

    try {
      await transferMutation.mutateAsync({
        targetUserId,
        demotePreviousOwnerToRole: demoteMode === 'keep' ? null : demoteMode,
      })
      onOpenChange(false)
    } catch {
      // Handled by hook toast
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next && transferMutation.isPending) return
        onOpenChange(next)
      }}
      onOpenChangeComplete={(nextOpen) => {
        if (!nextOpen) setLastTenant(null)
      }}
    >
      <DialogContent className="w-[min(95vw,540px)] max-w-[min(95vw,540px)] sm:max-w-[min(95vw,540px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('ownershipDialog.title')}</DialogTitle>
          <DialogDescription>
            {activeTenant ? `${activeTenant.name} — ` : ''}
            {t('ownershipDialog.subtitle')}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
          <div className="space-y-2">
            <Label htmlFor="transfer-owner-user">
              {t('ownershipDialog.newOwner')}
            </Label>
            <ExistingUserCombobox
              id="transfer-owner-user"
              value={targetUserId}
              onValueChange={setTargetUserId}
              enabled={open}
              placeholder={t('ownershipDialog.selectUser')}
            />
          </div>

          <div className="space-y-1.5">
            <Label>{t('ownershipDialog.demotePrevious')}</Label>
            <Select
              value={demoteMode}
              onValueChange={(v) =>
                setDemoteMode((v ?? 'Admin'))
              }
            >
              <SelectTrigger>
                <SelectValue>
                  {demoteMode === 'keep'
                    ? t('ownershipDialog.keepAsOwner')
                    : demoteMode === 'Admin'
                      ? t('ownershipDialog.demoteToAdmin')
                      : t('ownershipDialog.demoteToStaff')}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Admin">
                  {t('ownershipDialog.demoteToAdmin')}
                </SelectItem>
                <SelectItem value="Staff">
                  {t('ownershipDialog.demoteToStaff')}
                </SelectItem>
                <SelectItem value="keep">
                  {t('ownershipDialog.keepAsOwner')}
                </SelectItem>
              </SelectContent>
            </Select>
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={transferMutation.isPending}
              onClick={() => onOpenChange(false)}
            >
              {t('actions.cancel')}
            </Button>
            <Button
              type="submit"
              disabled={!targetUserId || transferMutation.isPending}
            >
              {transferMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('ownershipDialog.transfer')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
