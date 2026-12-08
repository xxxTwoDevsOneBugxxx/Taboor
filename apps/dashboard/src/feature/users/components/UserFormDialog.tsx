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
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  useCreateUser,
  usePlatformUser,
  useUpdateUser,
} from '../hooks/use-users'
import { createUserSchema, editUserSchema } from '../users-schema'
import type { UserListItem } from '../users-types'
import { RoleMultiSelect } from './RoleMultiSelect'

interface UserFormDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  user: UserListItem | null
}

export function UserFormDialog({
  open,
  onOpenChange,
  user,
}: UserFormDialogProps) {
  const { t } = useTranslation('users')
  const isEdit = Boolean(user)
  const canManageRoles = useHasPlatformPermission('Platform.Users.ManageRoles')

  const { data: detail, isLoading: isDetailLoading } = usePlatformUser(
    isEdit && open ? user!.id : null,
  )

  const createUser = useCreateUser()
  const updateUser = useUpdateUser()

  const [fullName, setFullName] = React.useState('')
  const [email, setEmail] = React.useState('')
  const [phoneNumber, setPhoneNumber] = React.useState('')
  const [nationalId, setNationalId] = React.useState('')
  const [preferredLanguage, setPreferredLanguage] = React.useState<'en' | 'ar'>('en')
  const [roleIds, setRoleIds] = React.useState<string[]>([])
  const [errors, setErrors] = React.useState<Record<string, string>>({})

  React.useEffect(() => {
    if (!open) return
    setErrors({})
    if (!isEdit) {
      setFullName('')
      setEmail('')
      setPhoneNumber('')
      setNationalId('')
      setPreferredLanguage('en')
      setRoleIds([])
    } else if (detail) {
      setFullName(detail.fullName)
      setEmail(detail.email)
      setPhoneNumber(detail.phoneNumber ?? '')
      setNationalId('')
      setPreferredLanguage(detail.preferredLanguage === 'ar' ? 'ar' : 'en')
      setRoleIds(detail.roles.map((r) => r.id))
    }
  }, [open, isEdit, detail])

  const isPending = createUser.isPending || updateUser.isPending

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    setErrors({})

    if (!isEdit) {
      const parsed = createUserSchema.safeParse({
        fullName,
        email,
        phoneNumber: phoneNumber || undefined,
        nationalId: nationalId || undefined,
        preferredLanguage,
        roleIds,
      })
      if (!parsed.success) {
        const nextErrors: Record<string, string> = {}
        for (const issue of parsed.error.issues) {
          const key = String(issue.path[0] ?? 'form')
          nextErrors[key] = t(`form.validation.${issue.message}`, {
            defaultValue: issue.message,
          })
        }
        setErrors(nextErrors)
        return
      }

      createUser.mutate(
        {
          fullName: parsed.data.fullName,
          email: parsed.data.email,
          phoneNumber: parsed.data.phoneNumber ?? null,
          nationalId: parsed.data.nationalId ?? null,
          preferredLanguage: parsed.data.preferredLanguage ?? 'en',
          roleIds: canManageRoles ? parsed.data.roleIds : [],
        },
        {
          onSuccess: () => onOpenChange(false),
        },
      )
      return
    }

    const parsedEdit = editUserSchema.safeParse({
      fullName,
      phoneNumber: phoneNumber || undefined,
      nationalId: nationalId || undefined,
      preferredLanguage,
      roleIds,
    })
    if (!parsedEdit.success) {
      const nextErrors: Record<string, string> = {}
      for (const issue of parsedEdit.error.issues) {
        const key = String(issue.path[0] ?? 'form')
        nextErrors[key] = t(`form.validation.${issue.message}`, {
          defaultValue: issue.message,
        })
      }
      setErrors(nextErrors)
      return
    }

    updateUser.mutate(
      {
        id: user!.id,
        payload: {
          fullName: parsedEdit.data.fullName,
          phoneNumber: parsedEdit.data.phoneNumber ?? null,
          nationalId: parsedEdit.data.nationalId ?? null,
          preferredLanguage: parsedEdit.data.preferredLanguage ?? 'en',
          roleIds: canManageRoles ? parsedEdit.data.roleIds : undefined,
        },
      },
      {
        onSuccess: () => onOpenChange(false),
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={(next) => !isPending && onOpenChange(next)}>
      <DialogContent className="w-[min(95vw,600px)] max-w-[min(95vw,600px)] sm:max-w-[min(95vw,600px)]">
        <DialogHeader>
          <DialogTitle>
            {isEdit ? t('form.editTitle') : t('form.createTitle')}
          </DialogTitle>
          <DialogDescription>
            {isEdit ? t('form.editDescription') : t('form.createDescription')}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5 sm:col-span-2">
              <Label htmlFor="user-fullname">{t('form.fullName')}</Label>
              <Input
                id="user-fullname"
                value={fullName}
                onChange={(e) => setFullName(e.target.value)}
                disabled={isPending || (isEdit && isDetailLoading)}
                placeholder={t('form.fullNamePlaceholder')}
                aria-invalid={Boolean(errors.fullName)}
              />
              {errors.fullName && (
                <p className="text-xs text-destructive">{errors.fullName}</p>
              )}
            </div>

            {!isEdit && (
              <div className="space-y-1.5 sm:col-span-2">
                <Label htmlFor="user-email">{t('form.email')}</Label>
                <Input
                  id="user-email"
                  type="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  disabled={isPending}
                  placeholder={t('form.emailPlaceholder')}
                  aria-invalid={Boolean(errors.email)}
                />
                {errors.email && (
                  <p className="text-xs text-destructive">{errors.email}</p>
                )}
              </div>
            )}

            <div className="space-y-1.5">
              <Label htmlFor="user-phone">{t('form.phoneNumber')}</Label>
              <Input
                id="user-phone"
                value={phoneNumber}
                onChange={(e) => setPhoneNumber(e.target.value)}
                disabled={isPending || (isEdit && isDetailLoading)}
                placeholder={t('form.phonePlaceholder')}
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="user-national-id">{t('form.nationalId')}</Label>
              <Input
                id="user-national-id"
                value={nationalId}
                onChange={(e) => setNationalId(e.target.value)}
                disabled={isPending || (isEdit && isDetailLoading)}
                placeholder={
                  isEdit && detail?.maskedNationalId
                    ? detail.maskedNationalId
                    : t('form.nationalIdPlaceholder')
                }
              />
            </div>

            <div className="space-y-1.5 sm:col-span-2">
              <Label htmlFor="user-language">
                {t('form.preferredLanguage')}
              </Label>
              <Select
                value={preferredLanguage}
                onValueChange={(val) =>
                  setPreferredLanguage(val === 'ar' ? 'ar' : 'en')
                }
                disabled={isPending || (isEdit && isDetailLoading)}
              >
                <SelectTrigger id="user-language">
                  <SelectValue>
                    {(val) =>
                      val === 'ar' ? t('languages.ar') : t('languages.en')
                    }
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="en">{t('languages.en')}</SelectItem>
                  <SelectItem value="ar">{t('languages.ar')}</SelectItem>
                </SelectContent>
              </Select>
            </div>

            {canManageRoles && (
              <div className="space-y-1.5 sm:col-span-2">
                <Label htmlFor="user-roles-select">
                  {t('form.assignedRoles')}
                </Label>
                <RoleMultiSelect
                  id="user-roles-select"
                  selectedRoleIds={roleIds}
                  onChange={setRoleIds}
                  existingAssignedRoles={detail?.roles ?? []}
                  disabled={isPending || (isEdit && isDetailLoading)}
                />
              </div>
            )}
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={isPending}
            >
              {t('form.cancel')}
            </Button>
            <Button
              type="submit"
              disabled={isPending || (isEdit && isDetailLoading)}
            >
              {isPending ? (
                <Spinner />
              ) : isEdit ? (
                t('form.submitEdit')
              ) : (
                t('form.submitCreate')
              )}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
