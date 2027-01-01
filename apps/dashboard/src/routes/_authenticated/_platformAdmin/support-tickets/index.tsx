import { useEffect, useRef, useState } from 'react'
import { createFileRoute, useNavigate, useSearch } from '@tanstack/react-router'
import {
  AlertTriangleIcon,
  DownloadIcon,
  FilterIcon,
  InboxIcon,
  MailIcon,
  MoreHorizontalIcon,
  PlusIcon,
  RotateCcwIcon,
  SearchIcon,
  ShieldAlert,
  TicketIcon,
  UserCheckIcon,
  UserXIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '#/components/ui/dropdown-menu'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import { Dialog, DialogContent } from '#/components/ui/dialog'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { CreateTicketOnBehalfDialog } from '#/feature/support/components/CreateTicketOnBehalfDialog'
import { SupportInboxView } from '#/feature/support/components/SupportInboxView'
import { SupportTableView } from '#/feature/support/components/SupportTableView'
import { SupportTicketDetailPanel } from '#/feature/support/components/SupportTicketDetailPanel'
import { SaveViewDialog } from '#/feature/support/components/TicketOperationDialogs'
import {
  useSupportSavedViews,
  useSupportTickets,
} from '#/feature/support/hooks/use-support'
import { useSupportSignalR } from '#/feature/support/hooks/use-support-signalr'
import type {
  SupportTicketsFilter,
  TicketPriority,
  TicketSource,
  TicketStatus,
} from '#/feature/support/types/support-types'

export interface SupportTicketsSearch {
  status?: TicketStatus
  priority?: TicketPriority
  categoryId?: string
  source?: TicketSource
  assignedTeamId?: string
  assignee?: 'me'
  assigned?: 'unassigned'
}

export function validateSupportTicketsSearch(
  search: Record<string, unknown>,
): SupportTicketsSearch {
  const result: SupportTicketsSearch = {}
  const str = (k: string) => (typeof search[k] === 'string' ? search[k].trim() : undefined)
  const validStatuses = ['Open', 'InProgress', 'WaitingForCustomer', 'WaitingForInternalTeam', 'Resolved', 'Closed', 'Reopened']
  const validPriorities = ['Low', 'Medium', 'High', 'Urgent']
  const validSources = ['MobileApp', 'BusinessDashboard', 'PlatformAdmin']
  const status = str('status')
  const priority = str('priority')
  const source = str('source')
  const categoryId = str('categoryId')
  const assignedTeamId = str('assignedTeamId')
  const assignee = str('assignee')
  const assigned = str('assigned')
  if (status && validStatuses.includes(status)) result.status = status as TicketStatus
  if (priority && validPriorities.includes(priority)) result.priority = priority as TicketPriority
  if (source && validSources.includes(source)) result.source = source as TicketSource
  if (categoryId) result.categoryId = categoryId
  if (assignedTeamId) result.assignedTeamId = assignedTeamId
  if (assignee === 'me') result.assignee = 'me'
  if (assigned === 'unassigned') result.assigned = 'unassigned'
  return result
}

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/support-tickets/',
)({
  validateSearch: validateSupportTicketsSearch,
  component: SupportTicketsPage,
})

const VIEW_MODE_STORAGE_KEY = 'taboor.support.viewMode'

function getInitialViewMode(): 'inbox' | 'table' {
  try {
    if (
      typeof window !== 'undefined' &&
      typeof window.localStorage.getItem === 'function'
    ) {
      const saved = window.localStorage.getItem(VIEW_MODE_STORAGE_KEY)
      if (saved === 'table' || saved === 'inbox') return saved
    }
  } catch {
    // ignore storage errors
  }
  return 'inbox'
}

export function SupportTicketsPage() {
  const { t } = useTranslation('support')
  const navigate = useNavigate()
  const { isLoading: permsLoading } = useMyPlatformPermissions()
  const canViewAll = useHasPlatformPermission('Platform.Support.ViewAll')
  const canViewAssigned = useHasPlatformPermission(
    'Platform.Support.ViewAssigned',
  )
  const canViewUnassigned = useHasPlatformPermission(
    'Platform.Support.ViewUnassigned',
  )
  const canView = canViewAll || canViewAssigned || canViewUnassigned
  const canCreateOnBehalf = useHasPlatformPermission(
    'Platform.Support.CreateOnBehalf',
  )
  const canExport = useHasPlatformPermission('Platform.Support.Export')

  const rawSearch = useSearch({ strict: false })
  const routeDrill = validateSupportTicketsSearch(rawSearch)
  const routeDrillKey = JSON.stringify(routeDrill)

  const hasInitialDrill = Object.keys(routeDrill).length > 0

  const [viewMode, setViewModeState] = useState<'inbox' | 'table'>(() =>
    hasInitialDrill ? 'table' : getInitialViewMode(),
  )
  const setViewMode = (next: 'inbox' | 'table') => {
    setViewModeState(next)
    try {
      if (
        typeof window !== 'undefined' &&
        typeof window.localStorage.setItem === 'function'
      ) {
        window.localStorage.setItem(VIEW_MODE_STORAGE_KEY, next)
      }
    } catch {
      // ignore storage errors
    }
  }
  const [filter, setFilter] = useState<SupportTicketsFilter>(() => ({
    quickView:
      routeDrill.assignee === 'me'
        ? 'MyTickets'
        : routeDrill.assigned === 'unassigned'
          ? 'Unassigned'
          : 'All',
    pageNumber: 1,
    pageSize: 20,
    ...(routeDrill.status ? { status: routeDrill.status } : {}),
    ...(routeDrill.priority ? { priority: routeDrill.priority } : {}),
    ...(routeDrill.categoryId ? { categoryId: routeDrill.categoryId } : {}),
    ...(routeDrill.source ? { source: routeDrill.source } : {}),
    ...(routeDrill.assignedTeamId ? { assignedTeamId: routeDrill.assignedTeamId } : {}),
  }))

  const hasMountedRef = useRef(false)
  useEffect(() => {
    if (!hasMountedRef.current) {
      hasMountedRef.current = true
      return
    }
    const parsed = JSON.parse(routeDrillKey) as SupportTicketsSearch
    setFilter((prev) => ({
      ...prev,
      quickView:
        parsed.assignee === 'me'
          ? 'MyTickets'
          : parsed.assigned === 'unassigned'
            ? 'Unassigned'
            : 'All',
      status: parsed.status,
      priority: parsed.priority,
      categoryId: parsed.categoryId,
      source: parsed.source,
      assignedTeamId: parsed.assignedTeamId,
      pageNumber: 1,
    }))
    if (Object.keys(parsed).length > 0) {
      setViewModeState('table')
    }
  }, [routeDrillKey])
  const [selectedTicketId, setSelectedTicketId] = useState<string | null>(null)
  const [sheetTicketId, setSheetTicketId] = useState<string | null>(null)
  const [createOpen, setCreateOpen] = useState(false)
  const [exportOpen, setExportOpen] = useState(false)
  const [saveViewOpen, setSaveViewOpen] = useState(false)

  const { data, isLoading, isError } = useSupportTickets(filter, canView)
  const { data: savedViews = [] } = useSupportSavedViews(canView)
  const { isTicketTyping, sendTyping } = useSupportSignalR(
    viewMode === 'inbox' ? selectedTicketId : sheetTicketId,
  )

  if (!permsLoading && !canView) {
    return (
      <Card>
        <CardContent className="flex flex-col items-center gap-3 py-12 text-center">
          <ShieldAlert className="text-muted-foreground size-10" />
          <p className="text-sm font-medium">{t('title')}</p>
        </CardContent>
      </Card>
    )
  }

  const summary = data?.summary
  const tickets = data?.tickets.items ?? []

  const summaryCardItems: SummaryCardItem[] = [
    {
      key: 'All',
      label: t('summary.total'),
      value: summary?.totalTickets,
      icon: TicketIcon,
      tone: 'primary',
    },
    {
      key: 'Open',
      label: t('summary.open'),
      value: summary?.openTickets,
      icon: InboxIcon,
      tone: 'success',
    },
    {
      key: 'Unassigned',
      label: t('summary.unassigned'),
      value: summary?.unassignedTickets,
      icon: UserXIcon,
      tone: 'warning',
    },
    {
      key: 'MyTickets',
      label: t('summary.myTickets'),
      value: summary?.myTickets,
      icon: UserCheckIcon,
      tone: 'primary',
    },
    {
      key: 'Unread',
      label: t('inbox.unread'),
      value: summary?.unreadTickets,
      icon: MailIcon,
      tone: 'muted',
    },
    {
      key: 'SlaBreached',
      label: t('summary.slaBreached'),
      value: summary?.slaBreachedTickets,
      icon: AlertTriangleIcon,
      tone: 'destructive',
    },
  ]

  const activeTableFiltersCount =
    (filter.status ? 1 : 0) +
    (filter.priority ? 1 : 0) +
    (filter.source ? 1 : 0) +
    (filter.categoryId ? 1 : 0) +
    (filter.assignedTeamId ? 1 : 0) +
    (filter.quickView && filter.quickView !== 'All' ? 1 : 0)

  const handleResetTableFilters = () => {
    void navigate({ search: {} as never })
    setFilter((prev) => ({
      ...prev,
      search: undefined,
      quickView: 'All',
      status: undefined,
      priority: undefined,
      source: undefined,
      categoryId: undefined,
      assignedTeamId: undefined,
      pageNumber: 1,
    }))
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          <div className="hidden max-w-full flex-wrap items-center gap-1.5 lg:flex lg:gap-2">
            <SegmentedControl
              ariaLabel={t('title')}
              value={viewMode}
              onValueChange={setViewMode}
              options={[
                { value: 'inbox', label: t('views.inbox') },
                { value: 'table', label: t('views.table') },
              ]}
            />

            {canExport && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="hidden lg:inline-flex"
                onClick={() => setExportOpen(true)}
              >
                <DownloadIcon className="me-1.5 size-4" />
                {t('actions.export')}
              </Button>
            )}

            {canCreateOnBehalf && (
              <Button
                type="button"
                size="sm"
                className="hidden lg:inline-flex"
                onClick={() => setCreateOpen(true)}
              >
                <PlusIcon className="me-1.5 size-4" />
                {t('actions.newTicket')}
              </Button>
            )}
          </div>
        }
      />

      {/* Compact Mobile/Tablet View Switcher & Actions (< lg) */}
      <div className="flex items-center justify-between gap-2 lg:hidden">
        <SegmentedControl
          ariaLabel={t('title')}
          value={viewMode}
          onValueChange={setViewMode}
          options={[
            { value: 'inbox', label: t('views.inbox') },
            { value: 'table', label: t('views.table') },
          ]}
        />

        {(canExport || canCreateOnBehalf) && (
          <DropdownMenu>
            <DropdownMenuTrigger
              render={
                <Button
                  type="button"
                  size="icon-sm"
                  variant="outline"
                  aria-label={t('title')}
                />
              }
            >
              <MoreHorizontalIcon className="size-4" />
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-48">
              {canCreateOnBehalf && (
                <DropdownMenuItem onClick={() => setCreateOpen(true)}>
                  <PlusIcon className="me-2 size-3.5" />
                  {t('actions.newTicket')}
                </DropdownMenuItem>
              )}
              {canExport && (
                <DropdownMenuItem onClick={() => setExportOpen(true)}>
                  <DownloadIcon className="me-2 size-3.5" />
                  {t('actions.export')}
                </DropdownMenuItem>
              )}
            </DropdownMenuContent>
          </DropdownMenu>
        )}
      </div>

      {/* Table View Summary Cards & Filters Toolbar (Removed from Inbox View) */}
      {viewMode === 'table' && (
        <>
          <SummaryCards
            items={summaryCardItems}
            selectedKey={filter.quickView ?? 'All'}
            onSelect={(key) =>
              setFilter((prev) => ({
                ...prev,
                quickView: key,
                pageNumber: 1,
              }))
            }
            isLoading={isLoading}
            isError={isError}
            errorText={t('inbox.emptyList')}
            containerClassName="@container/summary"
            gridClassName="grid-cols-1 @[480px]/summary:grid-cols-2 @[900px]/summary:grid-cols-3 @[1500px]/summary:grid-cols-6"
          />

          {/* Filters Toolbar (@container/toolbar matching other dashboard tables) */}
          <div className="@container/toolbar rounded-xl border border-border bg-card p-3">
            <div className="flex flex-wrap items-center gap-2.5">
              <div className="relative min-w-[200px] flex-1">
                <SearchIcon className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  type="search"
                  value={filter.search ?? ''}
                  onChange={(e) =>
                    setFilter((prev) => ({
                      ...prev,
                      search: e.target.value || undefined,
                      pageNumber: 1,
                    }))
                  }
                  placeholder={t('filters.searchPlaceholder')}
                  className="h-9 ps-9 pe-8 [&::-webkit-search-cancel-button]:hidden"
                />
                {filter.search ? (
                  <button
                    type="button"
                    onClick={() =>
                      setFilter((prev) => ({
                        ...prev,
                        search: undefined,
                        pageNumber: 1,
                      }))
                    }
                    aria-label={t('actions.clear', { defaultValue: 'Clear' })}
                    className="absolute end-2.5 top-1/2 -translate-y-1/2 rounded-sm p-0.5 text-muted-foreground hover:text-foreground"
                  >
                    <XIcon className="size-3.5" />
                  </button>
                ) : null}
              </div>

              {/* Desktop inline filters (>= 920px container) */}
              <div className="hidden items-center gap-2 @[920px]/toolbar:flex">
                <Select
                  value={filter.status ?? 'all'}
                  onValueChange={(v) =>
                    setFilter((prev) => ({
                      ...prev,
                      status: v && v !== 'all' ? (v as TicketStatus) : undefined,
                      pageNumber: 1,
                    }))
                  }
                >
                  <SelectTrigger className="h-9 w-[155px]">
                    <SelectValue>
                      {filter.status
                        ? t(`status.${filter.status}`)
                        : t('filters.allStatuses')}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t('filters.allStatuses')}</SelectItem>
                    {(
                      [
                        'Open',
                        'InProgress',
                        'WaitingForCustomer',
                        'WaitingForInternalTeam',
                        'Resolved',
                        'Closed',
                        'Reopened',
                      ] as TicketStatus[]
                    ).map((s) => (
                      <SelectItem key={s} value={s}>
                        {t(`status.${s}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>

                <Select
                  value={filter.priority ?? 'all'}
                  onValueChange={(v) =>
                    setFilter((prev) => ({
                      ...prev,
                      priority: v && v !== 'all' ? (v as TicketPriority) : undefined,
                      pageNumber: 1,
                    }))
                  }
                >
                  <SelectTrigger className="h-9 w-[145px]">
                    <SelectValue>
                      {filter.priority
                        ? t(`priority.${filter.priority}`)
                        : t('filters.allPriorities')}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">
                      {t('filters.allPriorities')}
                    </SelectItem>
                    {(['Low', 'Medium', 'High', 'Urgent'] as TicketPriority[]).map(
                      (p) => (
                        <SelectItem key={p} value={p}>
                          {t(`priority.${p}`)}
                        </SelectItem>
                      ),
                    )}
                  </SelectContent>
                </Select>

                <Select
                  value={filter.source ?? 'all'}
                  onValueChange={(v) =>
                    setFilter((prev) => ({
                      ...prev,
                      source: v && v !== 'all' ? (v as TicketSource) : undefined,
                      pageNumber: 1,
                    }))
                  }
                >
                  <SelectTrigger className="h-9 w-[155px]">
                    <SelectValue>
                      {filter.source
                        ? t(`source.${filter.source}`)
                        : t('filters.allSources')}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t('filters.allSources')}</SelectItem>
                    {(
                      [
                        'MobileApp',
                        'BusinessDashboard',
                        'PlatformAdmin',
                      ] as TicketSource[]
                    ).map((src) => (
                      <SelectItem key={src} value={src}>
                        {t(`source.${src}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>

                {activeTableFiltersCount > 0 && (
                  <Button
                    type="button"
                    size="sm"
                    variant="ghost"
                    className="h-9"
                    onClick={handleResetTableFilters}
                  >
                    <RotateCcwIcon className="me-1.5 size-3.5" />
                    {t('filters.clearFilters')}
                  </Button>
                )}
              </div>

              {/* Compact / Mobile Filters Popover (< 920px container) */}
              <div className="flex items-center gap-2 @[920px]/toolbar:hidden">
                <Popover>
                  <PopoverTrigger
                    render={
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        className="h-9 gap-1.5"
                      />
                    }
                  >
                    <FilterIcon className="size-4" />
                    <span>{t('filters.filters')}</span>
                    {activeTableFiltersCount > 0 && (
                      <Badge
                        variant="secondary"
                        className="h-5 min-w-5 px-1.5 text-[11px] tabular-nums"
                      >
                        {activeTableFiltersCount}
                      </Badge>
                    )}
                  </PopoverTrigger>
                  <PopoverContent align="end" className="w-80 space-y-3 p-4">
                    <div className="space-y-1.5">
                      <Label>{t('dialogs.status')}</Label>
                      <Select
                        value={filter.status ?? 'all'}
                        onValueChange={(v) =>
                          setFilter((prev) => ({
                            ...prev,
                            status:
                              v && v !== 'all' ? (v as TicketStatus) : undefined,
                            pageNumber: 1,
                          }))
                        }
                      >
                        <SelectTrigger className="h-9 w-full">
                          <SelectValue>
                            {filter.status
                              ? t(`status.${filter.status}`)
                              : t('filters.allStatuses')}
                          </SelectValue>
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="all">
                            {t('filters.allStatuses')}
                          </SelectItem>
                          {(
                            [
                              'Open',
                              'InProgress',
                              'WaitingForCustomer',
                              'WaitingForInternalTeam',
                              'Resolved',
                              'Closed',
                              'Reopened',
                            ] as TicketStatus[]
                          ).map((s) => (
                            <SelectItem key={s} value={s}>
                              {t(`status.${s}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </div>

                    <div className="space-y-1.5">
                      <Label>{t('dialogs.priority')}</Label>
                      <Select
                        value={filter.priority ?? 'all'}
                        onValueChange={(v) =>
                          setFilter((prev) => ({
                            ...prev,
                            priority:
                              v && v !== 'all'
                                ? (v as TicketPriority)
                                : undefined,
                            pageNumber: 1,
                          }))
                        }
                      >
                        <SelectTrigger className="h-9 w-full">
                          <SelectValue>
                            {filter.priority
                              ? t(`priority.${filter.priority}`)
                              : t('filters.allPriorities')}
                          </SelectValue>
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="all">
                            {t('filters.allPriorities')}
                          </SelectItem>
                          {(
                            [
                              'Low',
                              'Medium',
                              'High',
                              'Urgent',
                            ] as TicketPriority[]
                          ).map((p) => (
                            <SelectItem key={p} value={p}>
                              {t(`priority.${p}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </div>

                    <div className="space-y-1.5">
                      <Label>{t('dialogs.source')}</Label>
                      <Select
                        value={filter.source ?? 'all'}
                        onValueChange={(v) =>
                          setFilter((prev) => ({
                            ...prev,
                            source:
                              v && v !== 'all' ? (v as TicketSource) : undefined,
                            pageNumber: 1,
                          }))
                        }
                      >
                        <SelectTrigger className="h-9 w-full">
                          <SelectValue>
                            {filter.source
                              ? t(`source.${filter.source}`)
                              : t('filters.allSources')}
                          </SelectValue>
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="all">
                            {t('filters.allSources')}
                          </SelectItem>
                          {(
                            [
                              'MobileApp',
                              'BusinessDashboard',
                              'PlatformAdmin',
                            ] as TicketSource[]
                          ).map((src) => (
                            <SelectItem key={src} value={src}>
                              {t(`source.${src}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </div>

                    {activeTableFiltersCount > 0 && (
                      <div className="flex items-center justify-end border-t border-border pt-3">
                        <Button
                          type="button"
                          size="sm"
                          variant="ghost"
                          onClick={handleResetTableFilters}
                        >
                          <RotateCcwIcon className="me-1.5 size-3.5" />
                          {t('filters.clearFilters')}
                        </Button>
                      </div>
                    )}
                  </PopoverContent>
                </Popover>
              </div>
            </div>
          </div>
        </>
      )}

      {/* Main Content */}
      {viewMode === 'inbox' ? (
        <SupportInboxView
          tickets={tickets}
          totalCount={data?.tickets.totalCount ?? tickets.length}
          totalPages={data?.tickets.totalPages ?? 1}
          isLoading={isLoading}
          selectedTicketId={selectedTicketId}
          onSelectTicket={(id) => setSelectedTicketId(id)}
          filter={filter}
          onFilterChange={setFilter}
          savedViews={savedViews}
          canCreateOnBehalf={canCreateOnBehalf}
          onOpenCreate={() => setCreateOpen(true)}
          onOpenSaveView={() => setSaveViewOpen(true)}
          isTicketTyping={isTicketTyping}
          onTypingChange={sendTyping}
        />
      ) : (
        <SupportTableView
          pagedTickets={data?.tickets}
          isLoading={isLoading}
          isError={isError}
          pageSize={filter.pageSize ?? 20}
          onOpenTicket={(id) => setSheetTicketId(id)}
          onPageChange={(page) =>
            setFilter((prev) => ({ ...prev, pageNumber: page }))
          }
          onPageSizeChange={(size) =>
            setFilter((prev) => ({ ...prev, pageSize: size, pageNumber: 1 }))
          }
        />
      )}

      {/* Table Row Detail Modal */}
      <Dialog
        open={Boolean(sheetTicketId)}
        onOpenChange={(open) => {
          if (!open) setSheetTicketId(null)
        }}
      >
        <DialogContent className="flex h-[min(92dvh,900px)] max-h-[92dvh] w-[min(94vw,1400px)] max-w-[min(94vw,1400px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-2xl sm:max-w-[min(94vw,1400px)]">
          {sheetTicketId && (
            <SupportTicketDetailPanel
              ticketId={sheetTicketId}
              isTyping={isTicketTyping}
              onTypingChange={sendTyping}
              onSelectRelatedTicket={(id) => setSheetTicketId(id)}
              inModal
            />
          )}
        </DialogContent>
      </Dialog>

      <CreateTicketOnBehalfDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
        onCreated={(id) => {
          setSelectedTicketId(id)
          setViewMode('inbox')
        }}
      />

      <SaveViewDialog
        filterJson={JSON.stringify(filter)}
        preferredView={viewMode === 'inbox' ? 'Inbox' : 'Table'}
        open={saveViewOpen}
        onOpenChange={setSaveViewOpen}
      />

      <ExportDialog
        moduleKey="support"
        parameters={{
          search: filter.search,
          filters: {
            quickView: filter.quickView ?? 'All',
            status: filter.status ?? '',
            priority: filter.priority ?? '',
            source: filter.source ?? '',
          },
          pageNumber: filter.pageNumber,
          pageSize: filter.pageSize,
        }}
        open={exportOpen}
        onOpenChange={setExportOpen}
      />
    </div>
  )
}
