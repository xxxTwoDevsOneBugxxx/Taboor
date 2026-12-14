import * as React from 'react'
import { Eye, Pencil, Plus, Search, Users } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsField, SettingsSection } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Dialog,
  DialogContent,
  DialogDescription,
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
  useSupportAgents,
  useSupportCategories,
  useSupportTeams,
  useUpsertSupportTeam,
} from '../../hooks/use-support'
import type { SupportTeamDto } from '../../types/support-types'
import {
  DAY_KEYS,
  parseWorkingHoursJson
  
} from './support-settings-config'
import type {WeeklyWorkingHours} from './support-settings-config';

interface SupportTeamsSettingsProps {
  canManage: boolean
}

export function SupportTeamsSettings({ canManage }: SupportTeamsSettingsProps) {
  const { t, i18n } = useTranslation('support')
  const isAr = i18n.language.startsWith('ar')

  const { data: teams = [], isLoading } = useSupportTeams()
  const { data: agents = [] } = useSupportAgents()
  const { data: categories = [] } = useSupportCategories(false)
  const upsertTeam = useUpsertSupportTeam()

  const [search, setSearch] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<
    'all' | 'active' | 'inactive'
  >('all')

  const [detailsTeam, setDetailsTeam] = React.useState<SupportTeamDto | null>(
    null,
  )
  const [editorOpen, setEditorOpen] = React.useState(false)
  const [editingTeam, setEditingTeam] = React.useState<SupportTeamDto | null>(
    null,
  )

  const [code, setCode] = React.useState('')
  const [nameEn, setNameEn] = React.useState('')
  const [nameAr, setNameAr] = React.useState('')
  const [descriptionEn, setDescriptionEn] = React.useState('')
  const [descriptionAr, setDescriptionAr] = React.useState('')
  const [isActive, setIsActive] = React.useState(true)
  const [escalationTargetTeamId, setEscalationTargetTeamId] =
    React.useState<string>('none')
  const [memberUserIds, setMemberUserIds] = React.useState<string[]>([])
  const [categoryIds, setCategoryIds] = React.useState<string[]>([])
  const [useCustomHours, setUseCustomHours] = React.useState(false)
  const [customHours, setCustomHours] = React.useState<WeeklyWorkingHours>(() =>
    parseWorkingHoursJson(null),
  )

  const openCreate = () => {
    setEditingTeam(null)
    setCode('')
    setNameEn('')
    setNameAr('')
    setDescriptionEn('')
    setDescriptionAr('')
    setIsActive(true)
    setEscalationTargetTeamId('none')
    setMemberUserIds([])
    setCategoryIds([])
    setUseCustomHours(false)
    setCustomHours(parseWorkingHoursJson(null))
    setEditorOpen(true)
  }

  const openEdit = (team: SupportTeamDto) => {
    setEditingTeam(team)
    setCode(team.code)
    setNameEn(team.nameEn)
    setNameAr(team.nameAr)
    setDescriptionEn(team.descriptionEn ?? '')
    setDescriptionAr(team.descriptionAr ?? '')
    setIsActive(team.isActive)
    setEscalationTargetTeamId(team.escalationTargetTeamId ?? 'none')
    setMemberUserIds(team.members.map((m) => m.agentUserId))
    setCategoryIds(team.categoryIds)
    setUseCustomHours(Boolean(team.workingHoursJson))
    setCustomHours(parseWorkingHoursJson(team.workingHoursJson))
    setEditorOpen(true)
  }

  const toggleMember = (userId: string) => {
    setMemberUserIds((prev) =>
      prev.includes(userId)
        ? prev.filter((id) => id !== userId)
        : [...prev, userId],
    )
  }

  const toggleCategory = (catId: string) => {
    setCategoryIds((prev) =>
      prev.includes(catId)
        ? prev.filter((id) => id !== catId)
        : [...prev, catId],
    )
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!code.trim() || !nameEn.trim() || !nameAr.trim()) return
    try {
      await upsertTeam.mutateAsync({
        id: editingTeam?.id ?? null,
        code: code.trim(),
        nameEn: nameEn.trim(),
        nameAr: nameAr.trim(),
        descriptionEn: descriptionEn.trim() || null,
        descriptionAr: descriptionAr.trim() || null,
        isActive,
        escalationTargetTeamId:
          escalationTargetTeamId === 'none' ? null : escalationTargetTeamId,
        workingHoursJson: useCustomHours ? JSON.stringify(customHours) : null,
        memberUserIds,
        categoryIds,
      })
      toast.add({ title: t('settings.teams.saved'), type: 'success' })
      setEditorOpen(false)
    } catch {
      toast.add({
        title: t('common:errorOccurred', { defaultValue: 'Failed to save team.' }),
        type: 'error',
      })
    }
  }

  const filteredTeams = React.useMemo(() => {
    const q = search.trim().toLowerCase()
    return teams.filter((team) => {
      if (statusFilter === 'active' && !team.isActive) return false
      if (statusFilter === 'inactive' && team.isActive) return false
      if (!q) return true
      return (
        team.code.toLowerCase().includes(q) ||
        team.nameEn.toLowerCase().includes(q) ||
        team.nameAr.toLowerCase().includes(q)
      )
    })
  }, [teams, search, statusFilter])

  const teamNameById = React.useMemo(() => {
    const map = new Map<string, string>()
    for (const team of teams) {
      map.set(team.id, isAr ? team.nameAr : team.nameEn)
    }
    return map
  }, [teams, isAr])

  const categoryNameById = React.useMemo(() => {
    const map = new Map<string, string>()
    for (const cat of categories) {
      map.set(cat.id, isAr ? cat.nameAr : cat.nameEn)
    }
    return map
  }, [categories, isAr])

  return (
    <SettingsSection
      title={t('settings.sections.teams')}
      description={t('settings.sections.teamsDesc')}
      icon={Users}
      width="wide"
      actions={
        canManage ? (
          <Button type="button" size="sm" onClick={openCreate}>
            <Plus className="size-4" />
            {t('settings.teams.create')}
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
            placeholder={t('settings.teams.searchPlaceholder')}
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
      ) : filteredTeams.length === 0 ? (
        <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-border/80 py-12 text-center">
          <Users className="mb-2 size-8 text-muted-foreground/60" />
          <p className="text-sm text-muted-foreground">
            {search || statusFilter !== 'all'
              ? t('settings.common.noResults')
              : t('settings.teams.empty')}
          </p>
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border/70">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('settings.teams.title')}</TableHead>
                <TableHead>{t('settings.teams.membersCount')}</TableHead>
                <TableHead>{t('settings.teams.categoriesCount')}</TableHead>
                <TableHead>{t('settings.teams.activeTickets')}</TableHead>
                <TableHead>{t('settings.teams.escalationTarget')}</TableHead>
                <TableHead>{t('settings.common.status')}</TableHead>
                <TableHead className="text-end">
                  {t('settings.common.actions')}
                </TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {filteredTeams.map((team) => (
                <TableRow key={team.id}>
                  <TableCell>
                    <div className="space-y-0.5">
                      <div className="font-medium text-foreground">
                        {isAr ? team.nameAr : team.nameEn}
                      </div>
                      <div className="text-xs text-muted-foreground" dir="ltr">
                        {team.code}
                      </div>
                    </div>
                  </TableCell>
                  <TableCell>{team.members.length}</TableCell>
                  <TableCell>{team.categoryIds.length}</TableCell>
                  <TableCell>{team.activeTicketCount ?? 0}</TableCell>
                  <TableCell>
                    {team.escalationTargetTeamId
                      ? (teamNameById.get(team.escalationTargetTeamId) ?? '—')
                      : t('settings.teams.noEscalationTarget')}
                  </TableCell>
                  <TableCell>
                    <Badge variant={team.isActive ? 'default' : 'secondary'}>
                      {team.isActive
                        ? t('settings.common.active')
                        : t('settings.common.inactive')}
                    </Badge>
                  </TableCell>
                  <TableCell className="text-end">
                    <div className="inline-flex items-center gap-1">
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        aria-label={t('settings.common.view')}
                        onClick={() => setDetailsTeam(team)}
                      >
                        <Eye className="size-4" />
                      </Button>
                      {canManage ? (
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon-sm"
                          aria-label={t('settings.common.edit')}
                          onClick={() => openEdit(team)}
                        >
                          <Pencil className="size-4" />
                        </Button>
                      ) : null}
                    </div>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}

      {/* Team Details Dialog */}
      <Dialog
        open={Boolean(detailsTeam)}
        onOpenChange={(open) => {
          if (!open) setDetailsTeam(null)
        }}
      >
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <DialogTitle>
              {detailsTeam
                ? isAr
                  ? detailsTeam.nameAr
                  : detailsTeam.nameEn
                : ''}
            </DialogTitle>
            <DialogDescription dir="ltr">
              {detailsTeam?.code}
            </DialogDescription>
          </DialogHeader>
          {detailsTeam ? (
            <div className="space-y-4 text-sm">
              <div className="grid grid-cols-2 gap-3 rounded-xl border border-border/70 bg-muted/25 p-3">
                <div>
                  <div className="text-xs text-muted-foreground">
                    {t('settings.teams.activeTickets')}
                  </div>
                  <div className="font-semibold">
                    {detailsTeam.activeTicketCount ?? 0}
                  </div>
                </div>
                <div>
                  <div className="text-xs text-muted-foreground">
                    {t('settings.teams.escalationTarget')}
                  </div>
                  <div className="font-semibold">
                    {detailsTeam.escalationTargetTeamId
                      ? (teamNameById.get(detailsTeam.escalationTargetTeamId) ??
                        '—')
                      : t('settings.teams.noEscalationTarget')}
                  </div>
                </div>
              </div>

              <div>
                <div className="mb-1.5 text-xs font-semibold text-muted-foreground">
                  {t('settings.teams.members')} ({detailsTeam.members.length})
                </div>
                <div className="flex flex-wrap gap-1.5">
                  {detailsTeam.members.length === 0 ? (
                    <span className="text-xs text-muted-foreground">—</span>
                  ) : (
                    detailsTeam.members.map((m) => (
                      <Badge key={m.agentUserId} variant="secondary">
                        {m.fullName}
                      </Badge>
                    ))
                  )}
                </div>
              </div>

              <div>
                <div className="mb-1.5 text-xs font-semibold text-muted-foreground">
                  {t('settings.teams.categories')} (
                  {detailsTeam.categoryIds.length})
                </div>
                <div className="flex flex-wrap gap-1.5">
                  {detailsTeam.categoryIds.length === 0 ? (
                    <span className="text-xs text-muted-foreground">—</span>
                  ) : (
                    detailsTeam.categoryIds.map((catId) => (
                      <Badge key={catId} variant="outline">
                        {categoryNameById.get(catId) ?? catId}
                      </Badge>
                    ))
                  )}
                </div>
              </div>
            </div>
          ) : null}
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => setDetailsTeam(null)}
            >
              {t('settings.common.close')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Create / Edit Team Dialog */}
      <Dialog open={editorOpen} onOpenChange={setEditorOpen}>
        <DialogContent className="sm:max-w-2xl max-h-[88dvh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {editingTeam
                ? t('settings.teams.edit')
                : t('settings.teams.create')}
            </DialogTitle>
          </DialogHeader>
          <form onSubmit={handleSave} className="space-y-4">
            <div className="grid gap-4 sm:grid-cols-2">
              <SettingsField
                label={t('settings.teams.code')}
                htmlFor="teamCode"
                required
              >
                <Input
                  id="teamCode"
                  dir="ltr"
                  required
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.teams.escalationTarget')}
                htmlFor="teamEscalation"
              >
                <Select
                  value={escalationTargetTeamId}
                  onValueChange={(v) => setEscalationTargetTeamId(v ?? 'none')}
                >
                  <SelectTrigger id="teamEscalation">
                    <SelectValue>
                      {escalationTargetTeamId === 'none'
                        ? t('settings.teams.noEscalationTarget')
                        : (teamNameById.get(escalationTargetTeamId) ??
                          escalationTargetTeamId)}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="none">
                      {t('settings.teams.noEscalationTarget')}
                    </SelectItem>
                    {teams
                      .filter((item) => item.id !== editingTeam?.id)
                      .map((item) => (
                        <SelectItem key={item.id} value={item.id}>
                          {isAr ? item.nameAr : item.nameEn}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
              </SettingsField>

              <SettingsField
                label={t('settings.teams.nameEn')}
                htmlFor="teamNameEn"
                required
              >
                <Input
                  id="teamNameEn"
                  required
                  value={nameEn}
                  onChange={(e) => setNameEn(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.teams.nameAr')}
                htmlFor="teamNameAr"
                required
              >
                <Input
                  id="teamNameAr"
                  dir="rtl"
                  required
                  value={nameAr}
                  onChange={(e) => setNameAr(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.teams.descriptionEn')}
                htmlFor="teamDescEn"
              >
                <Textarea
                  id="teamDescEn"
                  rows={2}
                  value={descriptionEn}
                  onChange={(e) => setDescriptionEn(e.target.value)}
                />
              </SettingsField>

              <SettingsField
                label={t('settings.teams.descriptionAr')}
                htmlFor="teamDescAr"
              >
                <Textarea
                  id="teamDescAr"
                  dir="rtl"
                  rows={2}
                  value={descriptionAr}
                  onChange={(e) => setDescriptionAr(e.target.value)}
                />
              </SettingsField>
            </div>

            <SettingsField
              layout="horizontal"
              htmlFor="teamActive"
              label={t('settings.common.active')}
            >
              <Checkbox
                id="teamActive"
                checked={isActive}
                onCheckedChange={(checked) => setIsActive(Boolean(checked))}
              />
            </SettingsField>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2 rounded-xl border border-border/70 p-3">
                <div className="text-xs font-semibold text-foreground">
                  {t('settings.teams.members')}
                </div>
                <div className="max-h-36 space-y-1.5 overflow-y-auto">
                  {agents.map((agent) => (
                    <label
                      key={agent.userId}
                      className="flex cursor-pointer items-center gap-2 text-xs"
                    >
                      <Checkbox
                        checked={memberUserIds.includes(agent.userId)}
                        onCheckedChange={() => toggleMember(agent.userId)}
                      />
                      <span className="truncate">{agent.fullName}</span>
                    </label>
                  ))}
                </div>
              </div>

              <div className="space-y-2 rounded-xl border border-border/70 p-3">
                <div className="text-xs font-semibold text-foreground">
                  {t('settings.teams.categories')}
                </div>
                <div className="max-h-36 space-y-1.5 overflow-y-auto">
                  {categories.map((cat) => (
                    <label
                      key={cat.id}
                      className="flex cursor-pointer items-center gap-2 text-xs"
                    >
                      <Checkbox
                        checked={categoryIds.includes(cat.id)}
                        onCheckedChange={() => toggleCategory(cat.id)}
                      />
                      <span className="truncate">
                        {isAr ? cat.nameAr : cat.nameEn}
                      </span>
                    </label>
                  ))}
                </div>
              </div>
            </div>

            <div className="space-y-2 rounded-xl border border-border/70 p-3">
              <label className="flex cursor-pointer items-center justify-between text-xs font-medium">
                <span>{t('settings.teams.customHours')}</span>
                <Checkbox
                  checked={useCustomHours}
                  onCheckedChange={(checked) =>
                    setUseCustomHours(Boolean(checked))
                  }
                />
              </label>
              {useCustomHours ? (
                <div className="grid gap-2 pt-2">
                  {DAY_KEYS.map((day) => (
                    <div
                      key={day}
                      className="flex flex-wrap items-center gap-2 text-xs"
                    >
                      <Checkbox
                        checked={customHours[day].isWorkingDay}
                        onCheckedChange={(checked) =>
                          setCustomHours((prev) => ({
                            ...prev,
                            [day]: {
                              ...prev[day],
                              isWorkingDay: Boolean(checked),
                            },
                          }))
                        }
                      />
                      <span className="w-20 font-medium">
                        {t(`settings.days.${day}`)}
                      </span>
                      <Input
                        type="time"
                        className="h-8 w-28 text-xs"
                        disabled={!customHours[day].isWorkingDay}
                        value={customHours[day].start}
                        onChange={(e) =>
                          setCustomHours((prev) => ({
                            ...prev,
                            [day]: { ...prev[day], start: e.target.value },
                          }))
                        }
                      />
                      <Input
                        type="time"
                        className="h-8 w-28 text-xs"
                        disabled={!customHours[day].isWorkingDay}
                        value={customHours[day].end}
                        onChange={(e) =>
                          setCustomHours((prev) => ({
                            ...prev,
                            [day]: { ...prev[day], end: e.target.value },
                          }))
                        }
                      />
                    </div>
                  ))}
                </div>
              ) : null}
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setEditorOpen(false)}
              >
                {t('settings.common.cancel')}
              </Button>
              <Button type="submit" disabled={upsertTeam.isPending}>
                {upsertTeam.isPending ? (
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
    </SettingsSection>
  )
}
