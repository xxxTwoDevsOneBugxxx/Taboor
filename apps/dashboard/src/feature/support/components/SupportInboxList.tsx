import {
  BookmarkIcon,
  ChevronLeftIcon,
  ChevronRightIcon,
  SearchIcon,
  SlidersHorizontalIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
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
import { formatLocalDateTime, parseUtcDate } from '#/lib/date-format'
import { cn } from '#/lib/utils'
import type {
  SupportSavedViewDto,
  SupportTicketListItemDto,
  SupportTicketsFilter,
  TicketPriority,
  TicketSource,
  TicketStatus,
} from '../types/support-types'
import { TicketPriorityBadge, TicketStatusBadge } from './TicketStatusBadges'

interface SupportInboxListProps {
  tickets: SupportTicketListItemDto[]
  totalCount: number
  totalPages: number
  isLoading: boolean
  selectedTicketId: string | null
  onSelectTicket: (id: string) => void
  filter: SupportTicketsFilter
  onFilterChange: (updater: (prev: SupportTicketsFilter) => SupportTicketsFilter) => void
  savedViews: SupportSavedViewDto[]
  canCreateOnBehalf: boolean
  canAddInternalNote: boolean
  onOpenCreate: () => void
  onOpenSaveView: () => void
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'U'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function SupportInboxList({
  tickets,
  totalCount,
  totalPages,
  isLoading,
  selectedTicketId,
  onSelectTicket,
  filter,
  onFilterChange,
  savedViews,
  canCreateOnBehalf: _canCreateOnBehalf,
  canAddInternalNote,
  onOpenCreate: _onOpenCreate,
  onOpenSaveView,
}: SupportInboxListProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')
  const pageNumber = filter.pageNumber ?? 1

  const activeAdvancedCount =
    (filter.status ? 1 : 0) +
    (filter.source ? 1 : 0) +
    (filter.quickView && filter.quickView !== 'All' ? 1 : 0)

  const formatRelative = (utc: string) => {
    const d = parseUtcDate(utc)
    const diffMins = Math.max(0, Math.floor((Date.now() - d.getTime()) / 60000))
    if (diffMins < 1) return t('inbox.justNow')
    if (diffMins < 60) return t('inbox.minutesAgo', { count: diffMins })
    const diffHrs = Math.floor(diffMins / 60)
    if (diffHrs < 24) return t('inbox.hoursAgo', { count: diffHrs })
    const diffDays = Math.floor(diffHrs / 24)
    if (diffDays < 7) return t('inbox.daysAgo', { count: diffDays })
    return formatLocalDateTime(utc, i18n.language)
  }

  return (
    <div className="flex h-full min-h-0 flex-col border-e border-border bg-card">
      {/* Compact Inbox Header */}
      <div className="shrink-0 space-y-2.5 border-b border-border p-3.5">
        <div className="flex items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <h2 className="text-[16px] font-semibold text-foreground">
              {t('views.inbox')}
            </h2>
            <Badge
              variant="secondary"
              className="rounded-full px-2 py-0 text-xs font-semibold tabular-nums"
            >
              {totalCount}
            </Badge>
          </div>

          <div className="flex items-center gap-1">
            <Button
              type="button"
              variant="ghost"
              size="icon-sm"
              onClick={onOpenSaveView}
              title={t('actions.saveView')}
              aria-label={t('actions.saveView')}
            >
              <BookmarkIcon className="size-3.5" />
            </Button>
          </div>
        </div>

        {/* Search Input */}
        <div className="relative">
          <SearchIcon className="text-muted-foreground pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2" />
          <Input
            value={filter.search ?? ''}
            onChange={(e) =>
              onFilterChange((prev) => ({
                ...prev,
                search: e.target.value || undefined,
                pageNumber: 1,
              }))
            }
            placeholder={t('filters.searchPlaceholder')}
            className="h-9 ps-8 pe-7 text-[13px]"
          />
          {filter.search && (
            <button
              type="button"
              onClick={() =>
                onFilterChange((prev) => ({
                  ...prev,
                  search: undefined,
                  pageNumber: 1,
                }))
              }
              className="text-muted-foreground hover:text-foreground absolute end-2 top-1/2 -translate-y-1/2"
              aria-label={t('actions.clearFilters')}
            >
              <XIcon className="size-3.5" />
            </button>
          )}
        </div>

        {/* Quick Filters + Advanced Filters Popover */}
        <div className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] items-center gap-1.5">
          <Select
            value={filter.quickView ?? 'All'}
            onValueChange={(v) =>
              onFilterChange((prev) => ({
                ...prev,
                quickView: v ?? 'All',
                pageNumber: 1,
              }))
            }
          >
            <SelectTrigger className="h-7 w-full min-w-0 text-xs">
              <SelectValue>
                {(() => {
                  const qv = filter.quickView ?? 'All'
                  if (qv === 'All') return t('summary.total')
                  if (qv === 'Open') return t('summary.open')
                  if (qv === 'Unassigned') return t('summary.unassigned')
                  if (qv === 'MyTickets') return t('summary.myTickets')
                  if (qv === 'Unread') return t('inbox.unread')
                  return t('summary.slaBreached')
                })()}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="All">{t('summary.total')}</SelectItem>
              <SelectItem value="Open">{t('summary.open')}</SelectItem>
              <SelectItem value="Unassigned">
                {t('summary.unassigned')}
              </SelectItem>
              <SelectItem value="MyTickets">
                {t('summary.myTickets')}
              </SelectItem>
              <SelectItem value="Unread">{t('inbox.unread')}</SelectItem>
              <SelectItem value="SlaBreached">
                {t('summary.slaBreached')}
              </SelectItem>
            </SelectContent>
          </Select>

          <Select
            value={filter.priority ?? 'all'}
            onValueChange={(v) =>
              onFilterChange((prev) => ({
                ...prev,
                priority:
                  v && v !== 'all' ? (v as TicketPriority) : undefined,
                pageNumber: 1,
              }))
            }
          >
            <SelectTrigger className="h-7 w-full min-w-0 whitespace-nowrap text-xs">
              <SelectValue>
                {filter.priority
                  ? t(`priority.${filter.priority}`)
                  : t('filters.allPriorities')}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{t('filters.allPriorities')}</SelectItem>
              {(['Low', 'Medium', 'High', 'Urgent'] as TicketPriority[]).map(
                (p) => (
                  <SelectItem key={p} value={p}>
                    {t(`priority.${p}`)}
                  </SelectItem>
                ),
              )}
            </SelectContent>
          </Select>

          <Popover>
            <PopoverTrigger
              render={
                <Button
                  type="button"
                  variant={activeAdvancedCount > 0 ? 'secondary' : 'outline'}
                  size="icon-sm"
                  className="relative h-7 w-7 shrink-0"
                  title={t('inbox.advancedFilters')}
                  aria-label={t('inbox.advancedFilters')}
                />
              }
            >
              <SlidersHorizontalIcon className="size-3.5" />
              {activeAdvancedCount > 0 && (
                <span className="bg-primary absolute -top-1 -end-1 size-2 rounded-full" />
              )}
            </PopoverTrigger>
            <PopoverContent align="end" className="w-64 space-y-3 p-3 text-xs">
              <div className="space-y-1">
                <span className="text-muted-foreground font-medium">
                  {t('dialogs.status')}
                </span>
                <Select
                  value={filter.status ?? 'all'}
                  onValueChange={(v) =>
                    onFilterChange((prev) => ({
                      ...prev,
                      status:
                        v && v !== 'all' ? (v as TicketStatus) : undefined,
                      pageNumber: 1,
                    }))
                  }
                >
                  <SelectTrigger className="h-8 w-full text-xs">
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

              <div className="space-y-1">
                <span className="text-muted-foreground font-medium">
                  {t('dialogs.source')}
                </span>
                <Select
                  value={filter.source ?? 'all'}
                  onValueChange={(v) =>
                    onFilterChange((prev) => ({
                      ...prev,
                      source:
                        v && v !== 'all' ? (v as TicketSource) : undefined,
                      pageNumber: 1,
                    }))
                  }
                >
                  <SelectTrigger className="h-8 w-full text-xs">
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

              {savedViews.length > 0 && (
                <div className="space-y-1">
                  <span className="text-muted-foreground font-medium">
                    {t('filters.savedViews')}
                  </span>
                  <Select
                    value=""
                    onValueChange={(v) => {
                      const found = savedViews.find((sv) => sv.id === v)
                      if (found) {
                        try {
                          const parsed = JSON.parse(
                            found.filtersJson,
                          ) as SupportTicketsFilter
                          onFilterChange(() => ({
                            ...parsed,
                            pageNumber: 1,
                          }))
                        } catch {
                          // ignore malformed saved view
                        }
                      }
                    }}
                  >
                    <SelectTrigger className="h-8 w-full text-xs">
                      <SelectValue placeholder={t('filters.savedViews')} />
                    </SelectTrigger>
                    <SelectContent>
                      {savedViews.map((sv) => (
                        <SelectItem key={sv.id} value={sv.id}>
                          {sv.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              )}

              <Button
                type="button"
                variant="outline"
                size="xs"
                className="w-full"
                onClick={() =>
                  onFilterChange(() => ({
                    quickView: 'All',
                    pageNumber: 1,
                    pageSize: 20,
                  }))
                }
              >
                {t('actions.clearFilters')}
              </Button>
            </PopoverContent>
          </Popover>
        </div>
      </div>

      {/* Scrollable Conversation List */}
      <div className="min-h-0 flex-1 divide-y divide-border overflow-y-auto">
        {isLoading && tickets.length === 0 ? (
          <div className="space-y-3 p-3.5">
            {[1, 2, 3, 4].map((n) => (
              <div
                key={n}
                className="bg-muted/50 h-20 animate-pulse rounded-lg"
              />
            ))}
          </div>
        ) : tickets.length === 0 ? (
          <div className="text-muted-foreground flex h-full items-center justify-center p-6 text-center text-xs">
            {t('inbox.emptyList')}
          </div>
        ) : (
          tickets.map((tk) => {
            const isSelected = tk.id === selectedTicketId
            const showPreview =
              Boolean(tk.lastMessagePreview) &&
              (!tk.lastMessageIsInternal || canAddInternalNote)

            return (
              <button
                key={tk.id}
                type="button"
                onClick={() => onSelectTicket(tk.id)}
                className={cn(
                  'hover:bg-muted/40 focus-visible:ring-ring flex w-full items-start gap-2.5 px-3.5 py-3 text-start transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset',
                  isSelected
                    ? 'bg-primary/8 border-s-primary border-s-2'
                    : tk.unreadCount > 0
                      ? 'bg-primary/[0.02]'
                      : '',
                )}
              >
                {/* Avatar / Initials */}
                <div className="relative mt-0.5 shrink-0">
                  <div className="bg-primary/10 text-primary flex size-10 items-center justify-center rounded-full text-xs font-semibold">
                    {getInitials(tk.ownerName)}
                  </div>
                  {tk.unreadCount > 0 && (
                    <span
                      className="bg-primary ring-card absolute -top-0.5 -end-0.5 size-2.5 rounded-full ring-2"
                      aria-label={t('inbox.unread')}
                    />
                  )}
                </div>

                {/* Conversation Item Content */}
                <div className="min-w-0 flex-1 space-y-1">
                  <div className="flex items-center justify-between gap-2">
                    <span
                      className={cn(
                        'truncate text-sm',
                        tk.unreadCount > 0
                          ? 'font-semibold text-foreground'
                          : 'font-medium text-foreground',
                      )}
                    >
                      {tk.ownerName}
                    </span>
                    <span
                      className="text-muted-foreground shrink-0 text-xs tabular-nums"
                      title={formatLocalDateTime(
                        tk.lastActivityAtUtc,
                        i18n.language,
                      )}
                    >
                      {formatRelative(tk.lastActivityAtUtc)}
                    </span>
                  </div>

                  <div className="flex items-center gap-1.5">
                    <span
                      dir="ltr"
                      className="text-primary shrink-0 font-mono text-xs font-medium"
                    >
                      {tk.ticketNumber}
                    </span>
                    <span className="text-muted-foreground text-xs">·</span>
                    <span
                      className={cn(
                        'truncate text-[13px]',
                        tk.unreadCount > 0
                          ? 'font-semibold text-foreground'
                          : 'text-foreground/90',
                      )}
                    >
                      {tk.subject}
                    </span>
                  </div>

                  {showPreview && (
                    <p className="text-muted-foreground line-clamp-1 text-xs">
                      {tk.lastMessageIsInternal ? '🔒 ' : ''}
                      {tk.lastMessagePreview}
                    </p>
                  )}

                  <div className="flex items-center justify-between gap-1.5 pt-0.5">
                    <div className="flex flex-wrap items-center gap-1">
                      <TicketStatusBadge status={tk.status} />
                      <TicketPriorityBadge priority={tk.priority} />
                      {(tk.firstResponseBreached || tk.resolutionBreached) && (
                        <span className="text-[10px] font-semibold text-rose-600">
                          SLA
                        </span>
                      )}
                    </div>

                    <div className="flex items-center gap-1.5">
                      {tk.assignedAgentName && (
                        <span className="text-muted-foreground max-w-[85px] truncate text-[10px]">
                          {tk.assignedAgentName}
                        </span>
                      )}
                      {tk.unreadCount > 0 && (
                        <span className="bg-primary text-primary-foreground flex h-4 min-w-4 items-center justify-center rounded-full px-1 text-[10px] font-semibold tabular-nums">
                          {tk.unreadCount}
                        </span>
                      )}
                    </div>
                  </div>
                </div>
              </button>
            )
          })
        )}
      </div>

      {/* Pagination Footer */}
      {totalPages > 1 && (
        <div className="flex shrink-0 items-center justify-between border-t border-border px-3 py-2 text-xs">
          <Button
            type="button"
            variant="ghost"
            size="xs"
            disabled={pageNumber <= 1}
            onClick={() =>
              onFilterChange((prev) => ({
                ...prev,
                pageNumber: Math.max(1, (prev.pageNumber ?? 1) - 1),
              }))
            }
          >
            {isArabic ? (
              <ChevronRightIcon className="size-3.5" />
            ) : (
              <ChevronLeftIcon className="size-3.5" />
            )}
          </Button>
          <span className="text-muted-foreground tabular-nums">
            {pageNumber} / {totalPages}
          </span>
          <Button
            type="button"
            variant="ghost"
            size="xs"
            disabled={pageNumber >= totalPages}
            onClick={() =>
              onFilterChange((prev) => ({
                ...prev,
                pageNumber: (prev.pageNumber ?? 1) + 1,
              }))
            }
          >
            {isArabic ? (
              <ChevronLeftIcon className="size-3.5" />
            ) : (
              <ChevronRightIcon className="size-3.5" />
            )}
          </Button>
        </div>
      )}
    </div>
  )
}
