import * as React from 'react'
import { Trash2Icon, UserPlusIcon } from 'lucide-react'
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
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import {
  useAddOrInviteTenantMember,
  useRemoveTenantMember,
  useSetTenantMemberStatus,
  useTenantMembers,
  useUpdateTenantMember,
} from '../hooks/use-tenants'
import { ExistingUserCombobox } from './ExistingUserCombobox'
import type {
  TenantListItem,
  TenantMember,
  TenantRole,
} from '../types/tenant-types'

interface TenantMembersDialogProps {
  tenant: TenantListItem | null
  open: boolean
  onOpenChange: (open: boolean) => void
  canManageOwnership: boolean
}

export function TenantMembersDialog({
  tenant,
  open,
  onOpenChange,
  canManageOwnership,
}: TenantMembersDialogProps) {
  const { t } = useTranslation('tenants')
  const [lastTenant, setLastTenant] = React.useState<TenantListItem | null>(
    tenant,
  )
  if (open && tenant && tenant.id !== lastTenant?.id) {
    setLastTenant(tenant)
  }
  const activeTenant = open ? tenant : lastTenant

  const tenantId = activeTenant?.id ?? ''

  const { data: members = [], isLoading } = useTenantMembers(
    activeTenant?.id ?? null,
    open,
  )
  const addOrInviteMutation = useAddOrInviteTenantMember(tenantId)
  const updateMemberMutation = useUpdateTenantMember(tenantId)
  const setStatusMutation = useSetTenantMemberStatus(tenantId)
  const removeMutation = useRemoveTenantMember(tenantId)

  const [mode, setMode] = React.useState<'existing' | 'invite'>('existing')
  const [selectedUserId, setSelectedUserId] = React.useState('')
  const [fullName, setFullName] = React.useState('')
  const [email, setEmail] = React.useState('')
  const [phoneNumber, setPhoneNumber] = React.useState('')
  const [role, setRole] = React.useState<TenantRole>('Staff')
  const [jobTitle, setJobTitle] = React.useState('')
  const [memberToRemove, setMemberToRemove] = React.useState<TenantMember | null>(
    null,
  )

  const assignableRoles: TenantRole[] = canManageOwnership
    ? ['Owner', 'Admin', 'Staff']
    : ['Admin', 'Staff']

  const handleAdd = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!tenant || addOrInviteMutation.isPending) return

    try {
      await addOrInviteMutation.mutateAsync(
        mode === 'existing'
          ? {
              role,
              jobTitle: jobTitle.trim() || null,
              existingUserId: selectedUserId,
            }
          : {
              role,
              jobTitle: jobTitle.trim() || null,
              fullName: fullName.trim(),
              email: email.trim(),
              phoneNumber: phoneNumber.trim(),
            },
      )
      setSelectedUserId('')
      setFullName('')
      setEmail('')
      setPhoneNumber('')
      setJobTitle('')
    } catch {
      // Handled by hook toast
    }
  }

  return (
    <>
      <Dialog
        open={open}
        onOpenChange={(next) => {
          if (!next && (addOrInviteMutation.isPending || removeMutation.isPending)) {
            return
          }
          onOpenChange(next)
        }}
        onOpenChangeComplete={(nextOpen) => {
          if (!nextOpen) setLastTenant(null)
        }}
      >
        <DialogContent className="flex max-h-[88dvh] w-[min(95vw,720px)] max-w-[min(95vw,720px)] flex-col gap-0 overflow-hidden border-border p-0 sm:max-w-[min(95vw,720px)]">
          <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
            <DialogTitle>{t('membersDialog.title')}</DialogTitle>
            <DialogDescription>
              {activeTenant ? `${activeTenant.name} — ` : ''}
              {t('membersDialog.subtitle')}
            </DialogDescription>
          </DialogHeader>

          <div className="min-h-0 flex-1 space-y-5 overflow-y-auto px-6 py-5">
            <form
              onSubmit={(e) => void handleAdd(e)}
              className="space-y-3 rounded-xl border border-border bg-surface-subtle/30 p-4"
            >
              <SegmentedControl
                ariaLabel={t('membersDialog.title')}
                value={mode}
                onValueChange={(v) => setMode(v)}
                options={[
                  { value: 'existing', label: t('membersDialog.addExisting') },
                  { value: 'invite', label: t('membersDialog.inviteNew') },
                ]}
              />

              {mode === 'existing' ? (
                <ExistingUserCombobox
                  value={selectedUserId}
                  onValueChange={setSelectedUserId}
                  enabled={open}
                />
              ) : (
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                  <Input
                    value={fullName}
                    onChange={(e) => setFullName(e.target.value)}
                    placeholder={t('wizard.placeholders.ownerFullName')}
                  />
                  <Input
                    type="email"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder={t('wizard.placeholders.ownerEmail')}
                  />
                  <Input
                    value={phoneNumber}
                    onChange={(e) => setPhoneNumber(e.target.value)}
                    placeholder={t('wizard.placeholders.ownerPhone')}
                  />
                </div>
              )}

              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                <div className="space-y-1">
                  <Label className="text-xs">{t('membersDialog.role')}</Label>
                  <Select
                    value={role}
                    onValueChange={(v) => setRole((v ?? 'Staff'))}
                  >
                    <SelectTrigger className="h-8">
                      <SelectValue>{t(`roles.${role}`)}</SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      {assignableRoles.map((r) => (
                        <SelectItem key={r} value={r}>
                          {t(`roles.${r}`)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>

                <div className="space-y-1">
                  <Label className="text-xs">{t('membersDialog.jobTitle')}</Label>
                  <Input
                    value={jobTitle}
                    onChange={(e) => setJobTitle(e.target.value)}
                    placeholder={t('wizard.placeholders.ownerJobTitle')}
                    className="h-8"
                  />
                </div>

                <div className="flex items-end">
                  <Button
                    type="submit"
                    size="sm"
                    className="w-full"
                    disabled={
                      addOrInviteMutation.isPending ||
                      (mode === 'existing'
                        ? !selectedUserId
                        : !fullName.trim() || !email.trim() || !phoneNumber.trim())
                    }
                  >
                    {addOrInviteMutation.isPending ? (
                      <Spinner className="me-1.5 size-3.5" />
                    ) : (
                      <UserPlusIcon className="me-1.5 size-3.5" />
                    )}
                    {mode === 'existing'
                      ? t('membersDialog.add')
                      : t('membersDialog.invite')}
                  </Button>
                </div>
              </div>
            </form>

            <div className="space-y-2">
              {isLoading ? (
                <div className="py-6 text-center text-sm text-muted-foreground">
                  ...
                </div>
              ) : members.length === 0 ? (
                <div className="rounded-xl border border-dashed border-border py-8 text-center text-sm text-muted-foreground">
                  {t('details.fields.noMembers')}
                </div>
              ) : (
                members.map((m) => {
                  const lockedOwner = m.role === 'Owner' && !canManageOwnership
                  return (
                    <div
                      key={m.id}
                      className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-card p-3"
                    >
                      <div className="min-w-0">
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="font-medium text-foreground">
                            {m.fullName}
                          </span>
                          <Badge variant={m.role === 'Owner' ? 'info' : 'outline'}>
                            {t(`roles.${m.role}`)}
                          </Badge>
                          {m.hasPendingInvitation ? (
                            <Badge variant="warning">
                              {t('details.fields.pendingInvitation')}
                            </Badge>
                          ) : (
                            <Badge variant={m.isActive ? 'success' : 'muted'}>
                              {m.isActive
                                ? t('details.fields.active')
                                : t('details.fields.inactive')}
                            </Badge>
                          )}
                        </div>
                        <div className="mt-0.5 text-xs text-muted-foreground">
                          {m.email ?? t('details.fields.restricted')}
                          {m.jobTitle ? ` · ${m.jobTitle}` : ''}
                        </div>
                      </div>

                      <div className="flex flex-wrap items-center gap-1.5">
                        {!lockedOwner && (
                          <Select
                            value={m.role}
                            onValueChange={(newRole) => {
                              if (!newRole || newRole === m.role) return
                              void updateMemberMutation.mutateAsync({
                                memberId: m.id,
                                payload: {
                                  role: newRole,
                                  jobTitle: m.jobTitle,
                                },
                              })
                            }}
                          >
                            <SelectTrigger className="h-8 w-[105px]">
                              <SelectValue>{t(`roles.${m.role}`)}</SelectValue>
                            </SelectTrigger>
                            <SelectContent>
                              {assignableRoles.map((r) => (
                                <SelectItem key={r} value={r}>
                                  {t(`roles.${r}`)}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        )}

                        {!lockedOwner && !m.hasPendingInvitation && (
                          <Button
                            type="button"
                            variant="outline"
                            size="sm"
                            disabled={setStatusMutation.isPending}
                            onClick={() =>
                              void setStatusMutation.mutateAsync({
                                memberId: m.id,
                                isActive: !m.isActive,
                              })
                            }
                          >
                            {m.isActive
                              ? t('membersDialog.deactivate')
                              : t('membersDialog.activate')}
                          </Button>
                        )}

                        {!lockedOwner && (
                          <Button
                            type="button"
                            variant="ghost"
                            size="icon-sm"
                            className="text-destructive hover:text-destructive"
                            onClick={() => setMemberToRemove(m)}
                            aria-label={t('membersDialog.remove')}
                          >
                            <Trash2Icon className="size-4" />
                          </Button>
                        )}
                      </div>
                    </div>
                  )
                })
              )}
            </div>
          </div>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={Boolean(memberToRemove)}
        onOpenChange={(next) => !next && setMemberToRemove(null)}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('membersDialog.removeConfirmTitle')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('membersDialog.removeConfirmDescription', {
                name: memberToRemove?.fullName ?? '',
              })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={removeMutation.isPending}>
              {t('actions.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              disabled={removeMutation.isPending}
              onClick={() => {
                if (!memberToRemove) return
                void removeMutation
                  .mutateAsync(memberToRemove.id)
                  .then(() => setMemberToRemove(null))
              }}
            >
              {removeMutation.isPending && (
                <Spinner className="me-1.5 size-4" />
              )}
              {t('membersDialog.remove')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
