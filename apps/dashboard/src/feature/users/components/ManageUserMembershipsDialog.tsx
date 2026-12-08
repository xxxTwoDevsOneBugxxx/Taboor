import * as React from 'react'
import { BuildingIcon, PlusIcon, Trash2Icon } from 'lucide-react'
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
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '#/components/ui/command'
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
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Separator } from '#/components/ui/separator'
import { Spinner } from '#/components/ui/spinner'
import {
  useAddUserMembership,
  usePlatformUser,
  useRemoveUserMembership,
  useTenantsLookup,
  useUpdateUserMembership,
} from '../hooks/use-users'
import type {
  TenantRole,
  UserListItem,
  UserMembershipSummary,
} from '../users-types'

interface ManageUserMembershipsDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  user: UserListItem | null
}

export function ManageUserMembershipsDialog({
  open,
  onOpenChange,
  user,
}: ManageUserMembershipsDialogProps) {
  const { t } = useTranslation('users')
  const { data: detail, isLoading } = usePlatformUser(
    open && user ? user.id : null,
  )

  const [tenantSearch, setTenantSearch] = React.useState('')
  const [tenantPickerOpen, setTenantPickerOpen] = React.useState(false)
  const [selectedTenantId, setSelectedTenantId] = React.useState<string>('')
  const [selectedTenantName, setSelectedTenantName] = React.useState<string>('')
  const [newRole, setNewRole] = React.useState<TenantRole>('Staff')
  const [newJobTitle, setNewJobTitle] = React.useState('')
  const [removeTarget, setRemoveTarget] =
    React.useState<UserMembershipSummary | null>(null)

  const { data: tenants } = useTenantsLookup(tenantSearch, open)
  const addMembership = useAddUserMembership()
  const updateMembership = useUpdateUserMembership()
  const removeMembership = useRemoveUserMembership()

  React.useEffect(() => {
    if (open) {
      setTenantSearch('')
      setSelectedTenantId('')
      setSelectedTenantName('')
      setNewRole('Staff')
      setNewJobTitle('')
      setRemoveTarget(null)
    }
  }, [open])

  if (!user) return null

  const existingTenantIds = new Set(
    (detail?.memberships ?? []).map((m) => m.tenantId),
  )
  const availableTenants = (tenants ?? []).filter(
    (tn) => !existingTenantIds.has(tn.id),
  )

  const handleAdd = (e: React.FormEvent) => {
    e.preventDefault()
    if (!selectedTenantId) return
    addMembership.mutate(
      {
        userId: user.id,
        tenantId: selectedTenantId,
        role: newRole,
        jobTitle: newJobTitle.trim() || null,
      },
      {
        onSuccess: () => {
          setSelectedTenantId('')
          setSelectedTenantName('')
          setNewJobTitle('')
        },
      },
    )
  }

  return (
    <>
      <Dialog open={open} onOpenChange={onOpenChange}>
        <DialogContent className="flex max-h-[88dvh] w-[min(95vw,700px)] max-w-[min(95vw,700px)] flex-col overflow-hidden sm:max-w-[min(95vw,700px)]">
          <DialogHeader>
            <DialogTitle>{t('memberships.title')}</DialogTitle>
            <DialogDescription>
              {t('memberships.subtitle', { name: user.fullName })}
            </DialogDescription>
          </DialogHeader>

          <div className="flex-1 space-y-5 overflow-y-auto py-1">
            <form
              onSubmit={handleAdd}
              className="space-y-3 rounded-lg border border-border bg-surface-subtle/60 p-3.5"
            >
              <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
                {t('memberships.addSectionTitle')}
              </p>
              <div className="grid gap-3 sm:grid-cols-3">
                <div className="space-y-1.5 sm:col-span-2">
                  <Label>{t('memberships.businessLabel')}</Label>
                  <Popover
                    open={tenantPickerOpen}
                    onOpenChange={setTenantPickerOpen}
                  >
                    <PopoverTrigger
                      render={
                        <Button
                          type="button"
                          variant="outline"
                          className="h-10 w-full justify-start font-normal"
                        />
                      }
                    >
                      <BuildingIcon className="me-2 size-4 text-muted-foreground" />
                      <span className="truncate">
                        {selectedTenantName ||
                          t('memberships.selectBusinessPlaceholder')}
                      </span>
                    </PopoverTrigger>
                    <PopoverContent
                      align="start"
                      className="w-(--anchor-width) min-w-64 p-0"
                    >
                      <Command shouldFilter={false}>
                        <CommandInput
                          value={tenantSearch}
                          onValueChange={setTenantSearch}
                          placeholder={t('memberships.searchBusinesses')}
                        />
                        <CommandList>
                          <CommandEmpty>
                            {t('memberships.noBusinessesFound')}
                          </CommandEmpty>
                          <CommandGroup>
                            {availableTenants.map((tenant) => (
                              <CommandItem
                                key={tenant.id}
                                value={tenant.id}
                                onSelect={() => {
                                  setSelectedTenantId(tenant.id)
                                  setSelectedTenantName(tenant.name)
                                  setTenantPickerOpen(false)
                                }}
                              >
                                <span dir="auto" className="truncate font-medium">
                                  {tenant.name}
                                </span>
                                <span className="ms-auto text-xs text-muted-foreground">
                                  /{tenant.slug}
                                </span>
                              </CommandItem>
                            ))}
                          </CommandGroup>
                        </CommandList>
                      </Command>
                    </PopoverContent>
                  </Popover>
                </div>

                <div className="space-y-1.5">
                  <Label>{t('memberships.roleLabel')}</Label>
                  <Select
                    value={newRole}
                    onValueChange={(v) => setNewRole(v as TenantRole)}
                  >
                    <SelectTrigger>
                      <SelectValue>
                        {(val) =>
                          t(`memberships.roles.${String(val || 'Staff')}`)
                        }
                      </SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="Owner">
                        {t('memberships.roles.Owner')}
                      </SelectItem>
                      <SelectItem value="Admin">
                        {t('memberships.roles.Admin')}
                      </SelectItem>
                      <SelectItem value="Staff">
                        {t('memberships.roles.Staff')}
                      </SelectItem>
                    </SelectContent>
                  </Select>
                </div>

                <div className="space-y-1.5 sm:col-span-2">
                  <Label>{t('memberships.jobTitleLabel')}</Label>
                  <Input
                    value={newJobTitle}
                    onChange={(e) => setNewJobTitle(e.target.value)}
                    placeholder={t('memberships.jobTitlePlaceholder')}
                  />
                </div>

                <div className="flex items-end">
                  <Button
                    type="submit"
                    className="w-full gap-1.5"
                    disabled={!selectedTenantId || addMembership.isPending}
                  >
                    {addMembership.isPending ? (
                      <Spinner />
                    ) : (
                      <>
                        <PlusIcon className="size-4" />
                        <span>{t('memberships.addButton')}</span>
                      </>
                    )}
                  </Button>
                </div>
              </div>
            </form>

            <Separator />

            <div className="space-y-2.5">
              <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
                {t('memberships.currentTitle')}
              </p>

              {isLoading ? (
                <div className="py-6 text-center text-sm text-muted-foreground">
                  <Spinner />
                </div>
              ) : (detail?.memberships ?? []).length === 0 ? (
                <div className="rounded-lg border border-dashed border-border p-6 text-center text-sm text-muted-foreground">
                  {t('memberships.empty')}
                </div>
              ) : (
                <div className="space-y-2">
                  {(detail?.memberships ?? []).map((m) => (
                    <div
                      key={m.membershipId}
                      className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-card p-3"
                    >
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-2">
                          <span dir="auto" className="truncate font-semibold">
                            {m.tenantName}
                          </span>
                          <Badge variant={m.isActive ? 'success' : 'muted'}>
                            {m.isActive
                              ? t('badges.active')
                              : t('badges.inactive')}
                          </Badge>
                        </div>
                        <p className="text-xs text-muted-foreground">
                          /{m.tenantSlug}
                          {m.jobTitle ? ` · ${m.jobTitle}` : ''}
                        </p>
                      </div>

                      <div className="flex items-center gap-2">
                        <Select
                          value={m.role}
                          onValueChange={(nextRole) =>
                            updateMembership.mutate({
                              userId: user.id,
                              membershipId: m.membershipId,
                              role: nextRole as TenantRole,
                              jobTitle: m.jobTitle,
                            })
                          }
                          disabled={updateMembership.isPending}
                        >
                          <SelectTrigger className="h-9 w-32">
                            <SelectValue>
                              {(val) =>
                                t(`memberships.roles.${String(val || 'Staff')}`)
                              }
                            </SelectValue>
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value="Owner">
                              {t('memberships.roles.Owner')}
                            </SelectItem>
                            <SelectItem value="Admin">
                              {t('memberships.roles.Admin')}
                            </SelectItem>
                            <SelectItem value="Staff">
                              {t('memberships.roles.Staff')}
                            </SelectItem>
                          </SelectContent>
                        </Select>

                        <Button
                          type="button"
                          variant="destructive"
                          size="icon"
                          className="size-9"
                          aria-label={t('memberships.removeButton')}
                          onClick={() => setRemoveTarget(m)}
                        >
                          <Trash2Icon className="size-4" />
                        </Button>
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              {t('details.close')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={Boolean(removeTarget)}
        onOpenChange={(next) => !next && setRemoveTarget(null)}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('memberships.removeConfirmTitle')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('memberships.removeConfirmDescription', {
                tenant: removeTarget?.tenantName ?? '',
              })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={removeMembership.isPending}>
              {t('form.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              disabled={removeMembership.isPending}
              onClick={() => {
                if (!removeTarget) return
                removeMembership.mutate(
                  { userId: user.id, membershipId: removeTarget.membershipId },
                  { onSuccess: () => setRemoveTarget(null) },
                )
              }}
            >
              {removeMembership.isPending ? (
                <Spinner />
              ) : (
                t('memberships.removeButton')
              )}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
