import * as React from 'react'
import { MessageSquareText, Pencil, Plus, Search, Trash2 } from 'lucide-react'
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
  useDeleteCannedResponse,
  useSupportCannedResponses,
  useSupportCategories,
  useUpsertCannedResponse,
} from '../../hooks/use-support'
import type { SupportCannedResponseDto } from '../../types/support-types'

interface SupportCannedResponsesSettingsProps {
  canManage: boolean
}

const TEMPLATE_VARIABLES = [
  '{{ticket_number}}',
  '{{customer_name}}',
  '{{agent_name}}',
  '{{tenant_name}}',
] as const

export function SupportCannedResponsesSettings({
  canManage,
}: SupportCannedResponsesSettingsProps) {
  const { t, i18n } = useTranslation('support')
  const isAr = i18n.language.startsWith('ar')

  const { data: responses = [], isLoading } = useSupportCannedResponses()
  const { data: categories = [] } = useSupportCategories(false)
  const upsertCanned = useUpsertCannedResponse()
  const deleteCanned = useDeleteCannedResponse()

  const [search, setSearch] = React.useState('')
  const [scopeFilter, setScopeFilter] = React.useState<
    'all' | 'shared' | 'personal'
  >('all')
  const [categoryFilter, setCategoryFilter] = React.useState<string>('all')
  const [statusFilter, setStatusFilter] = React.useState<
    'all' | 'active' | 'inactive'
  >('all')

  const [editorOpen, setEditorOpen] = React.useState(false)
  const [editing, setEditing] =
    React.useState<SupportCannedResponseDto | null>(null)
  const [deleteTarget, setDeleteTarget] =
    React.useState<SupportCannedResponseDto | null>(null)

  const [titleEn, setTitleEn] = React.useState('')
  const [titleAr, setTitleAr] = React.useState('')
  const [bodyEn, setBodyEn] = React.useState('')
  const [bodyAr, setBodyAr] = React.useState('')
  const [categoryId, setCategoryId] = React.useState<string>('none')
  const [isShared, setIsShared] = React.useState(true)
  const [isActive, setIsActive] = React.useState(true)
  const [showPreview, setShowPreview] = React.useState(false)

  const openCreate = () => {
    setEditing(null)
    setTitleEn('')
    setTitleAr('')
    setBodyEn('')
    setBodyAr('')
    setCategoryId('none')
    setIsShared(true)
    setIsActive(true)
    setShowPreview(false)
    setEditorOpen(true)
  }

  const openEdit = (item: SupportCannedResponseDto) => {
    setEditing(item)
    setTitleEn(item.titleEn)
    setTitleAr(item.titleAr)
    setBodyEn(item.bodyEn)
    setBodyAr(item.bodyAr)
    setCategoryId(item.categoryId ?? 'none')
    setIsShared(item.isShared)
    setIsActive(item.isActive)
    setShowPreview(false)
    setEditorOpen(true)
  }

  const insertVar = (token: string, lang: 'en' | 'ar') => {
    if (lang === 'en') {
      setBodyEn((prev) => (prev ? `${prev} ${token}` : token))
    } else {
      setBodyAr((prev) => (prev ? `${prev} ${token}` : token))
    }
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!titleEn.trim() || !titleAr.trim() || !bodyEn.trim() || !bodyAr.trim())
      return
    try {
      await upsertCanned.mutateAsync({
        id: editing?.id ?? null,
        categoryId: categoryId === 'none' ? null : categoryId,
        isShared,
        titleEn: titleEn.trim(),
        titleAr: titleAr.trim(),
        bodyEn: bodyEn.trim(),
        bodyAr: bodyAr.trim(),
        isActive,
      })
      toast.add({ title: t('settings.canned.saved'), type: 'success' })
      setEditorOpen(false)
    } catch {
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Failed to save canned response.',
        }),
        type: 'error',
      })
    }
  }

  const confirmDelete = async () => {
    if (!deleteTarget) return
    try {
      await deleteCanned.mutateAsync(deleteTarget.id)
      toast.add({ title: t('settings.canned.deleted'), type: 'success' })
      setDeleteTarget(null)
    } catch {
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Failed to delete canned response.',
        }),
        type: 'error',
      })
    }
  }

  const categoryMap = React.useMemo(() => {
    const map = new Map<string, string>()
    for (const c of categories) map.set(c.id, isAr ? c.nameAr : c.nameEn)
    return map
  }, [categories, isAr])

  const filtered = React.useMemo(() => {
    const q = search.trim().toLowerCase()
    return responses.filter((item) => {
      if (scopeFilter === 'shared' && !item.isShared) return false
      if (scopeFilter === 'personal' && item.isShared) return false
      if (statusFilter === 'active' && !item.isActive) return false
      if (statusFilter === 'inactive' && item.isActive) return false
      if (categoryFilter !== 'all' && item.categoryId !== categoryFilter) {
        return false
      }
      if (!q) return true
      return (
        item.titleEn.toLowerCase().includes(q) ||
        item.titleAr.toLowerCase().includes(q) ||
        item.bodyEn.toLowerCase().includes(q) ||
        item.bodyAr.toLowerCase().includes(q)
      )
    })
  }, [responses, search, scopeFilter, categoryFilter, statusFilter])

  const previewText = (raw: string) =>
    raw
      .replaceAll('{{ticket_number}}', 'TBR-2026-000042')
      .replaceAll('{{customer_name}}', isAr ? 'أحمد محمود' : 'Ahmed Mahmoud')
      .replaceAll('{{agent_name}}', 'Taboor Admin')
      .replaceAll('{{tenant_name}}', 'Al Noor Clinic')

  return (
    <SettingsSection
      title={t('settings.sections.canned-responses')}
      description={t('settings.sections.cannedResponsesDesc')}
      icon={MessageSquareText}
      width="wide"
      actions={
        canManage ? (
          <Button type="button" size="sm" onClick={openCreate}>
            <Plus className="size-4" />
            {t('settings.canned.create')}
          </Button>
        ) : null
      }
    >
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="relative min-w-[200px] flex-1">
          <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('settings.canned.searchPlaceholder')}
            className="ps-9"
          />
        </div>
        <Select
          value={scopeFilter}
          onValueChange={(v) =>
            setScopeFilter(v as 'all' | 'shared' | 'personal')
          }
        >
          <SelectTrigger className="w-36">
            <SelectValue>
              {scopeFilter === 'all'
                ? t('settings.canned.allScopes')
                : scopeFilter === 'shared'
                  ? t('settings.canned.sharedOnly')
                  : t('settings.canned.personalOnly')}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('settings.canned.allScopes')}</SelectItem>
            <SelectItem value="shared">
              {t('settings.canned.sharedOnly')}
            </SelectItem>
            <SelectItem value="personal">
              {t('settings.canned.personalOnly')}
            </SelectItem>
          </SelectContent>
        </Select>
        <Select
          value={categoryFilter}
          onValueChange={(v) => setCategoryFilter(v ?? 'all')}
        >
          <SelectTrigger className="w-44">
            <SelectValue>
              {categoryFilter === 'all'
                ? t('settings.canned.allCategories')
                : (categoryMap.get(categoryFilter) ?? categoryFilter)}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">
              {t('settings.canned.allCategories')}
            </SelectItem>
            {categories.map((cat) => (
              <SelectItem key={cat.id} value={cat.id}>
                {isAr ? cat.nameAr : cat.nameEn}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
        <Select
          value={statusFilter}
          onValueChange={(v) =>
            setStatusFilter(v as 'all' | 'active' | 'inactive')
          }
        >
          <SelectTrigger className="w-36">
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
      ) : filtered.length === 0 ? (
        <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-border/80 py-12 text-center">
          <MessageSquareText className="mb-2 size-8 text-muted-foreground/60" />
          <p className="text-sm text-muted-foreground">
            {t('settings.canned.empty')}
          </p>
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border/70">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('settings.canned.title')}</TableHead>
                <TableHead>{t('settings.canned.scopeCol')}</TableHead>
                <TableHead>{t('settings.canned.categoryCol')}</TableHead>
                <TableHead>{t('settings.common.status')}</TableHead>
                {canManage ? (
                  <TableHead className="text-end">
                    {t('settings.common.actions')}
                  </TableHead>
                ) : null}
              </TableRow>
            </TableHeader>
            <TableBody>
              {filtered.map((item) => (
                <TableRow key={item.id}>
                  <TableCell className="max-w-md">
                    <div className="font-medium text-foreground">
                      {isAr ? item.titleAr : item.titleEn}
                    </div>
                    <div className="line-clamp-1 text-xs text-muted-foreground">
                      {isAr ? item.bodyAr : item.bodyEn}
                    </div>
                  </TableCell>
                  <TableCell>
                    <Badge variant="outline">
                      {item.isShared
                        ? t('settings.canned.sharedOnly')
                        : t('settings.canned.personalOnly')}
                    </Badge>
                  </TableCell>
                  <TableCell>
                    {item.categoryId
                      ? (categoryMap.get(item.categoryId) ?? '—')
                      : t('settings.canned.generalCategory')}
                  </TableCell>
                  <TableCell>
                    <Badge variant={item.isActive ? 'default' : 'secondary'}>
                      {item.isActive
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
                          size="icon-sm"
                          aria-label={t('settings.common.edit')}
                          onClick={() => openEdit(item)}
                        >
                          <Pencil className="size-4" />
                        </Button>
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon-sm"
                          aria-label={t('settings.common.delete')}
                          onClick={() => setDeleteTarget(item)}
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
        <DialogContent className="sm:max-w-2xl max-h-[88dvh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {editing
                ? t('settings.canned.edit')
                : t('settings.canned.create')}
            </DialogTitle>
          </DialogHeader>
          <form onSubmit={handleSave} className="space-y-4">
            <div className="grid gap-4 sm:grid-cols-2">
              <SettingsField
                label={t('settings.canned.titleEn')}
                htmlFor="cannedTitleEn"
                required
              >
                <Input
                  id="cannedTitleEn"
                  required
                  value={titleEn}
                  onChange={(e) => setTitleEn(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.canned.titleAr')}
                htmlFor="cannedTitleAr"
                required
              >
                <Input
                  id="cannedTitleAr"
                  dir="rtl"
                  required
                  value={titleAr}
                  onChange={(e) => setTitleAr(e.target.value)}
                />
              </SettingsField>
            </div>

            <SettingsField
              label={t('settings.canned.categoryCol')}
              htmlFor="cannedCategory"
            >
              <Select
                value={categoryId}
                onValueChange={(v) => setCategoryId(v ?? 'none')}
              >
                <SelectTrigger id="cannedCategory">
                  <SelectValue>
                    {categoryId === 'none'
                      ? t('settings.canned.generalCategory')
                      : (categoryMap.get(categoryId) ?? categoryId)}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="none">
                    {t('settings.canned.generalCategory')}
                  </SelectItem>
                  {categories.map((cat) => (
                    <SelectItem key={cat.id} value={cat.id}>
                      {isAr ? cat.nameAr : cat.nameEn}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </SettingsField>

            <div className="space-y-2">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="text-xs font-medium text-muted-foreground">
                  {t('settings.canned.insertVariable')}
                </span>
                <Button
                  type="button"
                  variant="ghost"
                  size="xs"
                  onClick={() => setShowPreview((p) => !p)}
                >
                  {t('settings.canned.preview')}
                </Button>
              </div>
              <div className="flex flex-wrap gap-1.5">
                {TEMPLATE_VARIABLES.map((token) => (
                  <Button
                    key={token}
                    type="button"
                    variant="outline"
                    size="xs"
                    dir="ltr"
                    onClick={() => insertVar(token, isAr ? 'ar' : 'en')}
                  >
                    {token}
                  </Button>
                ))}
              </div>
            </div>

            <SettingsField
              label={t('settings.canned.bodyEn')}
              htmlFor="cannedBodyEn"
              required
            >
              <Textarea
                id="cannedBodyEn"
                rows={4}
                required
                value={bodyEn}
                onChange={(e) => setBodyEn(e.target.value)}
              />
            </SettingsField>

            <SettingsField
              label={t('settings.canned.bodyAr')}
              htmlFor="cannedBodyAr"
              required
            >
              <Textarea
                id="cannedBodyAr"
                dir="rtl"
                rows={4}
                required
                value={bodyAr}
                onChange={(e) => setBodyAr(e.target.value)}
              />
            </SettingsField>

            {showPreview ? (
              <div className="rounded-xl border border-border/70 bg-muted/30 p-3 text-sm">
                <div className="mb-1 text-xs font-semibold text-muted-foreground">
                  {t('settings.canned.preview')}
                </div>
                <p className="whitespace-pre-wrap">
                  {previewText(isAr ? bodyAr : bodyEn)}
                </p>
              </div>
            ) : null}

            <div className="grid gap-3 sm:grid-cols-2">
              <SettingsField
                layout="horizontal"
                htmlFor="cannedShared"
                label={t('settings.canned.isShared')}
              >
                <Checkbox
                  id="cannedShared"
                  checked={isShared}
                  onCheckedChange={(c) => setIsShared(Boolean(c))}
                />
              </SettingsField>
              <SettingsField
                layout="horizontal"
                htmlFor="cannedActive"
                label={t('settings.canned.isActive')}
              >
                <Checkbox
                  id="cannedActive"
                  checked={isActive}
                  onCheckedChange={(c) => setIsActive(Boolean(c))}
                />
              </SettingsField>
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setEditorOpen(false)}
              >
                {t('settings.common.cancel')}
              </Button>
              <Button type="submit" disabled={upsertCanned.isPending}>
                {upsertCanned.isPending ? (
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
              {t('settings.canned.deleteDesc')}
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
