import * as React from 'react'
import { Controller, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import {
  ArrowLeftIcon,
  ArrowRightIcon,
  ChevronLeftIcon,
  ChevronRightIcon,
  ShieldCheckIcon,
  XIcon,
} from 'lucide-react'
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
  ExpandableDialog,
  ExpandableDialogBody,
  ExpandableDialogContent,
  ExpandableDialogDescription,
  ExpandableDialogFooter,
  ExpandableDialogHeader,
  ExpandableDialogPrimaryPanel,
  ExpandableDialogSecondaryPanel,
  ExpandableDialogTitle,
} from '#/components/ui/expandable-dialog'
import { Field, FieldError, FieldGroup, FieldLabel } from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { useDirection } from '#/hooks/use-direction'
import { rolesApi } from '../api/roles-api'
import {
  MY_PERMISSIONS_QUERY_KEY,
  ROLES_QUERY_KEY,
  useCreateRole,
  useHasPlatformPermission,
  usePlatformRole,
} from '../hooks/use-roles'
import { createRoleSchema } from '../roles-schema'
import type { RoleFormValues } from '../roles-schema'
import type { RoleListItem } from '../roles-types'
import { PermissionSelector } from './PermissionSelector'

interface RoleFormDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  role: RoleListItem | null
}

function setsEqual(a: Set<string>, b: Set<string>): boolean {
  if (a.size !== b.size) return false
  for (const item of a) {
    if (!b.has(item)) return false
  }
  return true
}

function extractApiError(error: unknown, fallback: string): string {
  const err = error as
    | AxiosError<{ message?: string; errors?: string[] }>
    | undefined
  return (
    err?.response?.data.errors?.[0] ?? err?.response?.data.message ?? fallback
  )
}

export function RoleFormDialog({
  open,
  onOpenChange,
  role,
}: RoleFormDialogProps) {
  const { t } = useTranslation('roles')
  const direction = useDirection()
  const isRtl = direction === 'rtl'
  const queryClient = useQueryClient()

  const isEdit = Boolean(role)
  const isSystem = Boolean(role?.isSystemRole)

  const canEditPermission = useHasPlatformPermission('Platform.Roles.Edit')
  const canManagePermissionsPermission = useHasPlatformPermission(
    'Platform.Roles.ManagePermissions',
  )

  const canEditMetadata = !isEdit || (canEditPermission && !isSystem)
  const canEditPermissions =
    !isEdit || (canManagePermissionsPermission && !isSystem)

  const createRole = useCreateRole()
  const { data: roleDetail, isLoading: isDetailLoading } = usePlatformRole(
    open && isEdit && role ? role.id : null,
  )

  const [isPermissionsOpen, setIsPermissionsOpen] = React.useState(false)
  const [selectedPermissions, setSelectedPermissions] = React.useState<
    string[]
  >([])
  const [baselineMetadata, setBaselineMetadata] = React.useState<{
    name: string
    description: string
  }>({ name: '', description: '' })
  const [baselinePermissions, setBaselinePermissions] = React.useState<
    string[]
  >([])
  const [isSubmittingEdit, setIsSubmittingEdit] = React.useState(false)
  const [discardAlertOpen, setDiscardAlertOpen] = React.useState(false)

  const configureBtnRef = React.useRef<HTMLButtonElement>(null)

  const form = useForm<RoleFormValues>({
    resolver: zodResolver(createRoleSchema()),
    defaultValues: {
      name: '',
      description: '',
    },
  })

  // Initialize form state when dialog opens or role changes
  React.useEffect(() => {
    if (!open) return

    const initialName = role?.name ?? ''
    const initialDesc = role?.description ?? ''

    form.reset({ name: initialName, description: initialDesc })
    setBaselineMetadata({ name: initialName, description: initialDesc })
    setIsPermissionsOpen(false)
    setDiscardAlertOpen(false)

    if (!isEdit) {
      setSelectedPermissions([])
      setBaselinePermissions([])
    }
  }, [open, isEdit, role, form])

  // Populate preselected permissions once roleDetail resolves in Edit mode
  React.useEffect(() => {
    if (open && isEdit && roleDetail) {
      setSelectedPermissions(roleDetail.permissions)
      setBaselinePermissions(roleDetail.permissions)
    }
  }, [open, isEdit, roleDetail])

  const isPending = createRole.isPending || isSubmittingEdit

  const watchedName = form.watch('name')
  const watchedDescription = form.watch('description')

  const metadataChanged = React.useMemo(() => {
    return (
      watchedName.trim() !== baselineMetadata.name.trim() ||
      (watchedDescription?.trim() || '') !== baselineMetadata.description.trim()
    )
  }, [watchedName, watchedDescription, baselineMetadata])

  const permissionsChanged = React.useMemo(() => {
    return !setsEqual(
      new Set(baselinePermissions),
      new Set(selectedPermissions),
    )
  }, [baselinePermissions, selectedPermissions])

  const hasUnsavedChanges = metadataChanged || permissionsChanged

  const collapsePermissionsPanel = React.useCallback(() => {
    setIsPermissionsOpen(false)
    requestAnimationFrame(() => {
      configureBtnRef.current?.focus()
    })
  }, [])

  const handleOpenChange = (nextOpen: boolean) => {
    if (!nextOpen && hasUnsavedChanges && !isPending) {
      setDiscardAlertOpen(true)
      return
    }
    onOpenChange(nextOpen)
  }

  const handleConfirmDiscard = () => {
    setDiscardAlertOpen(false)
    onOpenChange(false)
  }

  const onSubmit = async (values: RoleFormValues) => {
    const trimmedName = values.name.trim()
    const cleanDescription = values.description?.trim() || null

    if (!isEdit || !role) {
      createRole.mutate(
        {
          name: trimmedName,
          description: cleanDescription,
          permissions: selectedPermissions,
        },
        {
          onSuccess: () => onOpenChange(false),
        },
      )
      return
    }

    if (isSystem) return

    if (!metadataChanged && !permissionsChanged) {
      onOpenChange(false)
      return
    }

    setIsSubmittingEdit(true)
    let metadataSaved = false

    try {
      if (metadataChanged && canEditMetadata) {
        await rolesApi.updateRole(role.id, {
          name: trimmedName,
          description: cleanDescription,
        })
        metadataSaved = true
        setBaselineMetadata({
          name: trimmedName,
          description: cleanDescription ?? '',
        })
        form.reset({
          name: trimmedName,
          description: cleanDescription ?? '',
        })
        await queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY })
      }

      if (permissionsChanged && canEditPermissions) {
        await rolesApi.updateRolePermissions(role.id, selectedPermissions)
        setBaselinePermissions(selectedPermissions)
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: ROLES_QUERY_KEY }),
          queryClient.invalidateQueries({ queryKey: MY_PERMISSIONS_QUERY_KEY }),
        ])
      }

      toast.add({
        title:
          permissionsChanged && !metadataChanged
            ? t('toasts.permissionsUpdated')
            : t('toasts.updated'),
        type: 'success',
      })
      onOpenChange(false)
    } catch (error) {
      if (metadataSaved) {
        toast.add({
          title: t('toasts.error'),
          description: t('form.partialUpdateError'),
          type: 'error',
        })
      } else {
        toast.add({
          title: t('toasts.error'),
          description: extractApiError(error, t('toasts.error')),
          type: 'error',
        })
      }
    } finally {
      setIsSubmittingEdit(false)
    }
  }

  const DirectionalChevron = isRtl ? ChevronLeftIcon : ChevronRightIcon
  const DirectionalBackArrow = isRtl ? ArrowRightIcon : ArrowLeftIcon

  const displayPermissionsCount =
    isEdit && isDetailLoading
      ? (role?.permissionsCount ?? 0)
      : selectedPermissions.length

  return (
    <>
      <ExpandableDialog
        open={open}
        expanded={isPermissionsOpen}
        onOpenChange={handleOpenChange}
        onCollapseExpanded={collapsePermissionsPanel}
        disableEscapeCollapse={isPending}
      >
        <ExpandableDialogContent expanded={isPermissionsOpen}>
          <ExpandableDialogHeader>
            <ExpandableDialogTitle className="text-lg font-bold text-foreground">
              {isEdit ? t('form.editTitle') : t('form.createTitle')}
            </ExpandableDialogTitle>
            <ExpandableDialogDescription className="text-sm text-muted-foreground">
              {isEdit ? t('form.editDescription') : t('form.createDescription')}
            </ExpandableDialogDescription>
          </ExpandableDialogHeader>

          <form
            onSubmit={form.handleSubmit(onSubmit)}
            className="flex min-h-0 flex-1 flex-col overflow-hidden"
          >
            <ExpandableDialogBody>
              {/* Role Information Panel */}
              <ExpandableDialogPrimaryPanel expanded={isPermissionsOpen}>
                <FieldGroup className="space-y-4">
                  <Controller
                    name="name"
                    control={form.control}
                    render={({ field, fieldState }) => (
                      <Field data-invalid={fieldState.invalid}>
                        <FieldLabel htmlFor={field.name}>
                          {t('form.name')}
                        </FieldLabel>
                        <Input
                          {...field}
                          id={field.name}
                          disabled={!canEditMetadata || isPending}
                          placeholder={t('form.namePlaceholder')}
                          aria-invalid={fieldState.invalid}
                        />
                        {fieldState.invalid && (
                          <FieldError errors={[fieldState.error]} />
                        )}
                      </Field>
                    )}
                  />

                  <Controller
                    name="description"
                    control={form.control}
                    render={({ field, fieldState }) => (
                      <Field data-invalid={fieldState.invalid}>
                        <FieldLabel htmlFor={field.name}>
                          {t('form.description')}
                        </FieldLabel>
                        <textarea
                          {...field}
                          id={field.name}
                          rows={3}
                          disabled={!canEditMetadata || isPending}
                          placeholder={t('form.descriptionPlaceholder')}
                          className="flex w-full rounded-lg border border-input bg-input-background px-3.5 py-2.5 text-sm text-foreground shadow-2xs transition-colors placeholder:text-muted-foreground/80 hover:border-foreground/30 focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring/25 focus-visible:outline-none disabled:cursor-not-allowed disabled:opacity-60"
                          aria-invalid={fieldState.invalid}
                        />
                        {fieldState.invalid && (
                          <FieldError errors={[fieldState.error]} />
                        )}
                      </Field>
                    )}
                  />
                </FieldGroup>

                {/* Configure Permissions Trigger */}
                {canEditPermissions && (
                  <div className="mt-5 border-t border-border/70 pt-4">
                    <Button
                      ref={configureBtnRef}
                      type="button"
                      variant={isPermissionsOpen ? 'secondary' : 'outline'}
                      aria-expanded={isPermissionsOpen}
                      disabled={isPending}
                      onClick={() =>
                        isPermissionsOpen
                          ? collapsePermissionsPanel()
                          : setIsPermissionsOpen(true)
                      }
                      className="w-full justify-between"
                    >
                      <span className="flex items-center gap-2 truncate">
                        <ShieldCheckIcon className="size-4 shrink-0 text-primary" />
                        <span className="truncate">
                          {t('form.configurePermissions', {
                            count: displayPermissionsCount,
                          })}
                        </span>
                      </span>
                      <DirectionalChevron
                        className={`size-4 shrink-0 text-muted-foreground transition-transform duration-200 ${
                          isPermissionsOpen ? 'rotate-180' : ''
                        }`}
                      />
                    </Button>
                  </div>
                )}
              </ExpandableDialogPrimaryPanel>

              {/* Expandable Permissions Panel */}
              {isPermissionsOpen && canEditPermissions && (
                <ExpandableDialogSecondaryPanel>
                  <div className="flex shrink-0 items-center justify-between gap-3 border-b border-border bg-surface-subtle/40 px-5 py-3.5">
                    <div className="flex min-w-0 items-center gap-2.5">
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        onClick={collapsePermissionsPanel}
                        aria-label={t('form.backToDetails')}
                        className="lg:hidden"
                      >
                        <DirectionalBackArrow className="size-4" />
                      </Button>
                      <h2 className="truncate text-sm font-semibold text-foreground">
                        {t('form.initialPermissions')}
                      </h2>
                      <Badge variant="secondary" className="tabular-nums">
                        {t('permissionsEditor.selectedCount', {
                          count: selectedPermissions.length,
                        })}
                      </Badge>
                    </div>

                    <Button
                      type="button"
                      variant="ghost"
                      size="icon-sm"
                      onClick={collapsePermissionsPanel}
                      aria-label={t('form.collapsePermissions')}
                      className="hidden lg:inline-flex"
                    >
                      <XIcon className="size-4" />
                    </Button>
                  </div>

                  <div className="min-h-0 flex-1 overflow-y-auto p-4 sm:p-5">
                    {isEdit && isDetailLoading ? (
                      <div className="space-y-3">
                        <Skeleton className="h-10 w-full" />
                        <Skeleton className="h-24 w-full" />
                        <Skeleton className="h-24 w-full" />
                      </div>
                    ) : (
                      <PermissionSelector
                        selectedPermissions={selectedPermissions}
                        onChange={setSelectedPermissions}
                        columns={1}
                        collapsible
                        defaultCollapsed
                        hideTechnicalKeysByDefault
                        disabled={isPending}
                      />
                    )}
                  </div>

                  <div className="flex shrink-0 items-center justify-between gap-3 border-t border-border bg-surface-subtle/30 px-5 py-3">
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={collapsePermissionsPanel}
                      className="gap-1.5 lg:hidden"
                    >
                      <DirectionalBackArrow className="size-3.5" />
                      <span>{t('form.backToDetails')}</span>
                    </Button>
                    <Button
                      type="button"
                      variant="secondary"
                      size="sm"
                      onClick={collapsePermissionsPanel}
                      className="ms-auto"
                    >
                      {t('form.confirmSelection')}
                    </Button>
                  </div>
                </ExpandableDialogSecondaryPanel>
              )}
            </ExpandableDialogBody>

            <ExpandableDialogFooter expanded={isPermissionsOpen}>
              <Button
                type="button"
                variant="outline"
                onClick={() => handleOpenChange(false)}
                disabled={isPending}
              >
                {t('form.cancel')}
              </Button>
              <Button type="submit" disabled={isPending}>
                {isPending ? (
                  <>
                    <Spinner />
                    <span>{t('form.saving')}</span>
                  </>
                ) : isEdit ? (
                  t('form.submitEdit')
                ) : (
                  t('form.submitCreate')
                )}
              </Button>
            </ExpandableDialogFooter>
          </form>
        </ExpandableDialogContent>
      </ExpandableDialog>

      {/* Discard Unsaved Changes AlertDialog */}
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
              onClick={handleConfirmDiscard}
            >
              {t('discardDialog.confirm')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
