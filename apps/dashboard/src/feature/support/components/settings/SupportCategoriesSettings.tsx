import * as React from 'react'
import { FolderTree, Pencil, Plus, Search, Trash2 } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsField, SettingsSection } from '#/components/settings'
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
import { Checkbox } from '#/components/ui/checkbox'
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import {
  useDeleteSupportCategory,
  useSupportCategories,
  useUpsertSupportCategory,
} from '../../hooks/use-support'
import type { SupportCategoryDto } from '../../types/support-types'

interface SupportCategoriesSettingsProps {
  canManage: boolean
}

export function SupportCategoriesSettings({
  canManage,
}: SupportCategoriesSettingsProps) {
  const { t, i18n } = useTranslation('support')
  const isAr = i18n.language.startsWith('ar')

  const { data: categories = [], isLoading } = useSupportCategories(false)
  const upsertCategory = useUpsertSupportCategory()
  const deleteCategory = useDeleteSupportCategory()

  const [search, setSearch] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<
    'all' | 'active' | 'inactive'
  >('all')

  const [editorOpen, setEditorOpen] = React.useState(false)
  const [editing, setEditing] = React.useState<SupportCategoryDto | null>(null)
  const [deleteTarget, setDeleteTarget] =
    React.useState<SupportCategoryDto | null>(null)

  const [code, setCode] = React.useState('')
  const [nameEn, setNameEn] = React.useState('')
  const [nameAr, setNameAr] = React.useState('')
  const [descriptionEn, setDescriptionEn] = React.useState('')
  const [descriptionAr, setDescriptionAr] = React.useState('')
  const [displayOrder, setDisplayOrder] = React.useState(0)
  const [allowMobileApp, setAllowMobileApp] = React.useState(true)
  const [allowBusinessDashboard, setAllowBusinessDashboard] =
    React.useState(true)
  const [allowPlatformAdmin, setAllowPlatformAdmin] = React.useState(true)
  const [isActive, setIsActive] = React.useState(true)

  const openCreate = () => {
    setEditing(null)
    setCode('')
    setNameEn('')
    setNameAr('')
    setDescriptionEn('')
    setDescriptionAr('')
    setDisplayOrder(categories.length + 1)
    setAllowMobileApp(true)
    setAllowBusinessDashboard(true)
    setAllowPlatformAdmin(true)
    setIsActive(true)
    setEditorOpen(true)
  }

  const openEdit = (cat: SupportCategoryDto) => {
    setEditing(cat)
    setCode(cat.code)
    setNameEn(cat.nameEn)
    setNameAr(cat.nameAr)
    setDescriptionEn(cat.descriptionEn ?? '')
    setDescriptionAr(cat.descriptionAr ?? '')
    setDisplayOrder(cat.displayOrder)
    setAllowMobileApp(cat.allowMobileApp)
    setAllowBusinessDashboard(cat.allowBusinessDashboard)
    setAllowPlatformAdmin(cat.allowPlatformAdmin)
    setIsActive(cat.isActive)
    setEditorOpen(true)
  }

  const hasSource =
    allowMobileApp || allowBusinessDashboard || allowPlatformAdmin

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!code.trim() || !nameEn.trim() || !nameAr.trim() || !hasSource) return
    try {
      await upsertCategory.mutateAsync({
        id: editing?.id ?? null,
        code: code.trim(),
        nameEn: nameEn.trim(),
        nameAr: nameAr.trim(),
        descriptionEn: descriptionEn.trim() || null,
        descriptionAr: descriptionAr.trim() || null,
        displayOrder,
        allowMobileApp,
        allowBusinessDashboard,
        allowPlatformAdmin,
        isActive,
      })
      toast.add({ title: t('settings.categories.saved'), type: 'success' })
      setEditorOpen(false)
    } catch {
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Failed to save category.',
        }),
        type: 'error',
      })
    }
  }

  const toggleActive = async (cat: SupportCategoryDto) => {
    try {
      await upsertCategory.mutateAsync({
        id: cat.id,
        code: cat.code,
        nameEn: cat.nameEn,
        nameAr: cat.nameAr,
        descriptionEn: cat.descriptionEn,
        descriptionAr: cat.descriptionAr,
        displayOrder: cat.displayOrder,
        allowMobileApp: cat.allowMobileApp,
        allowBusinessDashboard: cat.allowBusinessDashboard,
        allowPlatformAdmin: cat.allowPlatformAdmin,
        isActive: !cat.isActive,
      })
      toast.add({ title: t('settings.categories.saved'), type: 'success' })
    } catch {
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Failed to update category.',
        }),
        type: 'error',
      })
    }
  }

  const confirmDelete = async () => {
    if (!deleteTarget) return
    try {
      await deleteCategory.mutateAsync(deleteTarget.id)
      toast.add({ title: t('settings.categories.deleted'), type: 'success' })
      setDeleteTarget(null)
    } catch {
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Cannot delete this category.',
        }),
        type: 'error',
      })
    }
  }

  const filteredCategories = React.useMemo(() => {
    const q = search.trim().toLowerCase()
    return [...categories]
      .sort((a, b) => a.displayOrder - b.displayOrder)
      .filter((cat) => {
        if (statusFilter === 'active' && !cat.isActive) return false
        if (statusFilter === 'inactive' && cat.isActive) return false
        if (!q) return true
        return (
          cat.code.toLowerCase().includes(q) ||
          cat.nameEn.toLowerCase().includes(q) ||
          cat.nameAr.toLowerCase().includes(q)
        )
      })
  }, [categories, search, statusFilter])

  return (
    <SettingsSection
      title={t('settings.sections.categories')}
      description={t('settings.sections.categoriesDesc')}
      icon={FolderTree}
      width="wide"
      actions={
        canManage ? (
          <Button type="button" size="sm" onClick={openCreate}>
            <Plus className="size-4" />
            {t('settings.categories.create')}
          </Button>
        ) : null
      }
    >
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="relative min-w-[220px] flex-1">
          <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('settings.categories.searchPlaceholder')}
            className="ps-9"
          />
        </div>
        <Select
          value={statusFilter}
          onValueChange={(val) =>
            setStatusFilter(val as 'all' | 'active' | 'inactive')
          }
        >
          <SelectTrigger className="w-40">
            <SelectValue>
              {statusFilter === 'all'
                ? t('settings.common.all')
                : statusFilter === 'active'
                  ? t('settings.common.active')
                  : t('settings.common.inactive')}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('settings.common.all')}</SelectItem>
            <SelectItem value="active">
              {t('settings.common.active')}
            </SelectItem>
            <SelectItem value="inactive">
              {t('settings.common.inactive')}
            </SelectItem>
          </SelectContent>
        </Select>
      </div>

      {isLoading ? (
        <div className="flex items-center justify-center py-12">
          <Spinner className="size-5" />
        </div>
      ) : filteredCategories.length === 0 ? (
        <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-border/80 py-12 text-center">
          <FolderTree className="mb-2 size-8 text-muted-foreground/60" />
          <p className="text-sm text-muted-foreground">
            {search || statusFilter !== 'all'
              ? t('settings.common.noResults')
              : t('settings.categories.empty')}
          </p>
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border/70">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('settings.categories.title')}</TableHead>
                <TableHead>{t('settings.categories.displayOrder')}</TableHead>
                <TableHead>{t('settings.categories.sources')}</TableHead>
                <TableHead>{t('settings.common.status')}</TableHead>
                {canManage ? (
                  <TableHead className="text-end">
                    {t('settings.common.actions')}
                  </TableHead>
                ) : null}
              </TableRow>
            </TableHeader>
            <TableBody>
              {filteredCategories.map((cat) => (
                <TableRow key={cat.id}>
                  <TableCell>
                    <div className="space-y-0.5">
                      <div className="font-medium text-foreground">
                        {isAr ? cat.nameAr : cat.nameEn}
                      </div>
                      <div className="text-xs text-muted-foreground" dir="ltr">
                        {cat.code}
                      </div>
                    </div>
                  </TableCell>
                  <TableCell>{cat.displayOrder}</TableCell>
                  <TableCell>
                    <div className="flex flex-wrap gap-1">
                      {cat.allowMobileApp ? (
                        <Badge variant="outline">
                          {t('settings.categories.allowMobileApp')}
                        </Badge>
                      ) : null}
                      {cat.allowBusinessDashboard ? (
                        <Badge variant="outline">
                          {t('settings.categories.allowBusinessDashboard')}
                        </Badge>
                      ) : null}
                      {cat.allowPlatformAdmin ? (
                        <Badge variant="outline">
                          {t('settings.categories.allowPlatformAdmin')}
                        </Badge>
                      ) : null}
                    </div>
                  </TableCell>
                  <TableCell>
                    <Badge variant={cat.isActive ? 'default' : 'secondary'}>
                      {cat.isActive
                        ? t('settings.common.active')
                        : t('settings.common.inactive')}
                    </Badge>
                  </TableCell>
                  {canManage ? (
                    <TableCell className="text-end">
                      <div className="inline-flex items-center gap-1">
                        <Button
                          type="button"
                          variant="ghost"
                          size="xs"
                          onClick={() => toggleActive(cat)}
                        >
                          {cat.isActive
                            ? t('settings.common.deactivate')
                            : t('settings.common.activate')}
                        </Button>
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon-sm"
                          aria-label={t('settings.common.edit')}
                          onClick={() => openEdit(cat)}
                        >
                          <Pencil className="size-4" />
                        </Button>
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon-sm"
                          aria-label={t('settings.common.delete')}
                          onClick={() => setDeleteTarget(cat)}
                        >
                          <Trash2 className="size-4 text-destructive" />
                        </Button>
                      </div>
                    </TableCell>
                  ) : null}
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}

      <Dialog open={editorOpen} onOpenChange={setEditorOpen}>
        <DialogContent className="sm:max-w-lg max-h-[88dvh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {editing
                ? t('settings.categories.edit')
                : t('settings.categories.create')}
            </DialogTitle>
          </DialogHeader>
          <form onSubmit={handleSave} className="space-y-4">
            <div className="grid gap-4 sm:grid-cols-2">
              <SettingsField
                label={t('settings.categories.code')}
                htmlFor="catCode"
                required
              >
                <Input
                  id="catCode"
                  dir="ltr"
                  required
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.categories.displayOrder')}
                htmlFor="catOrder"
                required
              >
                <Input
                  id="catOrder"
                  type="number"
                  min={0}
                  value={displayOrder}
                  onChange={(e) =>
                    setDisplayOrder(Math.trunc(Number(e.target.value) || 0))
                  }
                />
              </SettingsField>

              <SettingsField
                label={t('settings.categories.nameEn')}
                htmlFor="catNameEn"
                required
              >
                <Input
                  id="catNameEn"
                  required
                  value={nameEn}
                  onChange={(e) => setNameEn(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.categories.nameAr')}
                htmlFor="catNameAr"
                required
              >
                <Input
                  id="catNameAr"
                  dir="rtl"
                  required
                  value={nameAr}
                  onChange={(e) => setNameAr(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.categories.descriptionEn')}
                htmlFor="catDescEn"
              >
                <Textarea
                  id="catDescEn"
                  rows={2}
                  value={descriptionEn}
                  onChange={(e) => setDescriptionEn(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.categories.descriptionAr')}
                htmlFor="catDescAr"
              >
                <Textarea
                  id="catDescAr"
                  dir="rtl"
                  rows={2}
                  value={descriptionAr}
                  onChange={(e) => setDescriptionAr(e.target.value)}
                />
              </SettingsField>
            </div>

            <div className="space-y-2 rounded-xl border border-border/70 p-3">
              <div className="text-xs font-semibold">
                {t('settings.categories.sources')}
              </div>
              <div className="flex flex-wrap gap-4">
                <label className="flex cursor-pointer items-center gap-2 text-xs">
                  <Checkbox
                    checked={allowMobileApp}
                    onCheckedChange={(c) => setAllowMobileApp(Boolean(c))}
                  />
                  {t('settings.categories.allowMobileApp')}
                </label>
                <label className="flex cursor-pointer items-center gap-2 text-xs">
                  <Checkbox
                    checked={allowBusinessDashboard}
                    onCheckedChange={(c) =>
                      setAllowBusinessDashboard(Boolean(c))
                    }
                  />
                  {t('settings.categories.allowBusinessDashboard')}
                </label>
                <label className="flex cursor-pointer items-center gap-2 text-xs">
                  <Checkbox
                    checked={allowPlatformAdmin}
                    onCheckedChange={(c) => setAllowPlatformAdmin(Boolean(c))}
                  />
                  {t('settings.categories.allowPlatformAdmin')}
                </label>
              </div>
              {!hasSource ? (
                <p className="text-xs text-destructive">
                  {t('settings.validation.atLeastOneSource')}
                </p>
              ) : null}
            </div>

            <SettingsField
              layout="horizontal"
              htmlFor="catActive"
              label={t('settings.common.active')}
            >
              <Checkbox
                id="catActive"
                checked={isActive}
                onCheckedChange={(c) => setIsActive(Boolean(c))}
              />
            </SettingsField>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setEditorOpen(false)}
              >
                {t('settings.common.cancel')}
              </Button>
              <Button
                type="submit"
                disabled={upsertCategory.isPending || !hasSource}
              >
                {upsertCategory.isPending ? (
                  <>
                    <Spinner className="size-4" />
                    {t('settings.common.saving')}
                  </>
                ) : (
                  t('settings.common.saveChanges')
                )}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={Boolean(deleteTarget)}
        onOpenChange={(open) => {
          if (!open) setDeleteTarget(null)
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('settings.common.confirmDelete')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('settings.categories.deleteDesc')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>
              {t('settings.common.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction variant="destructive" onClick={confirmDelete}>
              {t('settings.common.delete')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </SettingsSection>
  )
}
