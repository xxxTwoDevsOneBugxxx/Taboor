import * as React from 'react'
import { Pencil, Plus, Search, UserCheck } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsField, SettingsSection } from '#/components/settings'
import { Avatar, AvatarFallback } from '#/components/ui/avatar'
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
import { toast } from '#/components/ui/toast'
import {
  useSupportAgents,
  useSupportCategories,
  useSupportTeams,
  useSupportUsersLookup,
  useUpdateSupportAgent,
} from '../../hooks/use-support'
import type { SupportAgentDto } from '../../types/support-types'

interface SupportAgentsSettingsProps {
  canManage: boolean
}

export function SupportAgentsSettings({
  canManage,
}: SupportAgentsSettingsProps) {
  const { t, i18n } = useTranslation('support')
  const isAr = i18n.language.startsWith('ar')

  const { data: agents = [], isLoading } = useSupportAgents()
  const { data: teams = [] } = useSupportTeams()
  const { data: categories = [] } = useSupportCategories(false)
  const updateAgent = useUpdateSupportAgent()

  const [search, setSearch] = React.useState('')
  const [editorOpen, setEditorOpen] = React.useState(false)
  const [editingAgent, setEditingAgent] = React.useState<SupportAgentDto | null>(
    null,
  )
  const [selectedUserId, setSelectedUserId] = React.useState('')
  const [isEligible, setIsEligible] = React.useState(true)
  const [maxActiveTickets, setMaxActiveTickets] = React.useState(15)
  const [teamIds, setTeamIds] = React.useState<string[]>([])
  const [categoryIds, setCategoryIds] = React.useState<string[]>([])

  const { data: usersLookup = [] } = useSupportUsersLookup(
    '',
    editorOpen && !editingAgent && canManage,
  )

  const openAdd = () => {
    setEditingAgent(null)
    setSelectedUserId('')
    setIsEligible(true)
    setMaxActiveTickets(15)
    setTeamIds([])
    setCategoryIds([])
    setEditorOpen(true)
  }

  const openEdit = (agent: SupportAgentDto) => {
    setEditingAgent(agent)
    setSelectedUserId(agent.userId)
    setIsEligible(agent.isEligible)
    setMaxActiveTickets(agent.maxActiveTickets)
    setTeamIds(agent.teamIds)
    setCategoryIds(agent.categoryIds)
    setEditorOpen(true)
  }

  const toggleTeam = (id: string) => {
    setTeamIds((prev) =>
      prev.includes(id) ? prev.filter((item) => item !== id) : [...prev, id],
    )
  }

  const toggleCategory = (id: string) => {
    setCategoryIds((prev) =>
      prev.includes(id) ? prev.filter((item) => item !== id) : [...prev, id],
    )
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    const userId = editingAgent?.userId ?? selectedUserId
    if (!userId) return
    try {
      await updateAgent.mutateAsync({
        userId,
        payload: {
          isEligible,
          maxActiveTickets: Math.max(1, Math.min(100, maxActiveTickets)),
          teamIds,
          categoryIds,
        },
      })
      toast.add({ title: t('settings.agents.saved'), type: 'success' })
      setEditorOpen(false)
    } catch {
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Failed to save agent.',
        }),
        type: 'error',
      })
    }
  }

  const filteredAgents = React.useMemo(() => {
    const q = search.trim().toLowerCase()
    if (!q) return agents
    return agents.filter(
      (a) =>
        a.fullName.toLowerCase().includes(q) ||
        a.email.toLowerCase().includes(q),
    )
  }, [agents, search])

  const teamMap = React.useMemo(() => {
    const map = new Map<string, string>()
    for (const tm of teams) map.set(tm.id, isAr ? tm.nameAr : tm.nameEn)
    return map
  }, [teams, isAr])

  const categoryMap = React.useMemo(() => {
    const map = new Map<string, string>()
    for (const cat of categories) map.set(cat.id, isAr ? cat.nameAr : cat.nameEn)
    return map
  }, [categories, isAr])

  const configuredIds = React.useMemo(
    () => new Set(agents.map((a) => a.userId)),
    [agents],
  )

  return (
    <SettingsSection
      title={t('settings.sections.agents')}
      description={t('settings.sections.agentsDesc')}
      icon={UserCheck}
      width="wide"
      actions={
        canManage ? (
          <Button type="button" size="sm" onClick={openAdd}>
            <Plus className="size-4" />
            {t('settings.agents.add')}
          </Button>
        ) : null
      }
    >
      <div className="mb-4 max-w-md relative">
        <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
        <Input
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder={t('settings.agents.searchPlaceholder')}
          className="ps-9"
        />
      </div>

      {isLoading ? (
        <div className="flex items-center justify-center py-12">
          <Spinner className="size-5" />
        </div>
      ) : filteredAgents.length === 0 ? (
        <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-border/80 py-12 text-center">
          <UserCheck className="mb-2 size-8 text-muted-foreground/60" />
          <p className="text-sm text-muted-foreground">
            {search ? t('settings.common.noResults') : t('settings.agents.empty')}
          </p>
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border/70">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('settings.agents.agentCol')}</TableHead>
                <TableHead>{t('settings.agents.teamsCol')}</TableHead>
                <TableHead>{t('settings.agents.presenceCol')}</TableHead>
                <TableHead>{t('settings.agents.workloadCol')}</TableHead>
                <TableHead>{t('settings.agents.categoriesCol')}</TableHead>
                <TableHead>{t('settings.agents.eligibleCol')}</TableHead>
                {canManage ? (
                  <TableHead className="text-end">
                    {t('settings.common.actions')}
                  </TableHead>
                ) : null}
              </TableRow>
            </TableHeader>
            <TableBody>
              {filteredAgents.map((agent) => (
                <TableRow key={agent.userId}>
                  <TableCell>
                    <div className="flex items-center gap-2.5">
                      <Avatar className="size-8">
                        <AvatarFallback className="text-xs">
                          {agent.fullName.slice(0, 2).toUpperCase()}
                        </AvatarFallback>
                      </Avatar>
                      <div className="min-w-0">
                        <div className="font-medium text-foreground">
                          {agent.fullName}
                        </div>
                        <div
                          className="truncate text-xs text-muted-foreground"
                          dir="ltr"
                        >
                          {agent.email}
                        </div>
                      </div>
                    </div>
                  </TableCell>
                  <TableCell>
                    <div className="flex flex-wrap gap-1">
                      {agent.teamIds.length === 0 ? (
                        <span className="text-xs text-muted-foreground">—</span>
                      ) : (
                        agent.teamIds.map((id) => (
                          <Badge key={id} variant="secondary">
                            {teamMap.get(id) ?? id}
                          </Badge>
                        ))
                      )}
                    </div>
                  </TableCell>
                  <TableCell>
                    <Badge variant="outline">
                      {t(`presence.${agent.presenceStatus}`)}
                    </Badge>
                  </TableCell>
                  <TableCell dir="ltr">
                    {agent.activeTicketCount} / {agent.maxActiveTickets}
                  </TableCell>
                  <TableCell>
                    <div className="flex flex-wrap gap-1">
                      {agent.categoryIds.length === 0 ? (
                        <span className="text-xs text-muted-foreground">—</span>
                      ) : (
                        agent.categoryIds.map((id) => (
                          <Badge key={id} variant="outline">
                            {categoryMap.get(id) ?? id}
                          </Badge>
                        ))
                      )}
                    </div>
                  </TableCell>
                  <TableCell>
                    <Badge variant={agent.isEligible ? 'default' : 'secondary'}>
                      {agent.isEligible
                        ? t('settings.agents.eligible')
                        : t('settings.agents.notEligible')}
                    </Badge>
                  </TableCell>
                  {canManage ? (
                    <TableCell className="text-end">
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        aria-label={t('settings.common.edit')}
                        onClick={() => openEdit(agent)}
                      >
                        <Pencil className="size-4" />
                      </Button>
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
              {editingAgent
                ? t('settings.agents.edit')
                : t('settings.agents.add')}
            </DialogTitle>
          </DialogHeader>
          <form onSubmit={handleSave} className="space-y-4">
            {editingAgent ? (
              <div className="rounded-xl border border-border/70 bg-muted/25 p-3 text-sm">
                <div className="font-medium">{editingAgent.fullName}</div>
                <div className="text-xs text-muted-foreground" dir="ltr">
                  {editingAgent.email}
                </div>
              </div>
            ) : (
              <SettingsField
                label={t('settings.agents.userLabel')}
                htmlFor="agentUserSelect"
                required
              >
                <Select
                  value={selectedUserId}
                  onValueChange={(val) => setSelectedUserId(val ?? '')}
                >
                  <SelectTrigger id="agentUserSelect">
                    <SelectValue placeholder={t('settings.agents.selectUser')} />
                  </SelectTrigger>
                  <SelectContent>
                    {usersLookup
                      .filter((u) => !configuredIds.has(u.id))
                      .map((u) => (
                        <SelectItem key={u.id} value={u.id}>
                          {u.fullName} ({u.email})
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
              </SettingsField>
            )}

            <SettingsField
              layout="horizontal"
              htmlFor="agentEligible"
              label={t('settings.agents.eligible')}
            >
              <Checkbox
                id="agentEligible"
                checked={isEligible}
                onCheckedChange={(checked) => setIsEligible(Boolean(checked))}
              />
            </SettingsField>

            <SettingsField
              label={t('settings.agents.maxActiveTickets')}
              htmlFor="agentMaxActive"
              required
            >
              <Input
                id="agentMaxActive"
                type="number"
                min={1}
                max={100}
                value={maxActiveTickets}
                onChange={(e) =>
                  setMaxActiveTickets(Math.trunc(Number(e.target.value) || 1))
                }
              />
            </SettingsField>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2 rounded-xl border border-border/70 p-3">
                <div className="text-xs font-semibold">
                  {t('settings.agents.teamsCol')}
                </div>
                <div className="max-h-36 space-y-1.5 overflow-y-auto">
                  {teams.map((tm) => (
                    <label
                      key={tm.id}
                      className="flex cursor-pointer items-center gap-2 text-xs"
                    >
                      <Checkbox
                        checked={teamIds.includes(tm.id)}
                        onCheckedChange={() => toggleTeam(tm.id)}
                      />
                      <span className="truncate">
                        {isAr ? tm.nameAr : tm.nameEn}
                      </span>
                    </label>
                  ))}
                </div>
              </div>

              <div className="space-y-2 rounded-xl border border-border/70 p-3">
                <div className="text-xs font-semibold">
                  {t('settings.agents.categoriesCol')}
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
                disabled={
                  updateAgent.isPending || (!editingAgent && !selectedUserId)
                }
              >
                {updateAgent.isPending ? (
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
