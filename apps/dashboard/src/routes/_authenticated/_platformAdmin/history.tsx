import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { DownloadIcon, SearchIcon, XIcon } from 'lucide-react'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { HistoryDetailDialog } from '#/feature/history/components/HistoryDetailDialog'
import { HistorySummaryCards } from '#/feature/history/components/HistorySummaryCards'
import type { HistorySummaryCardKey } from '#/feature/history/components/HistorySummaryCards'
import { HistoryTable } from '#/feature/history/components/HistoryTable'
import {
  useHistory,
  useHistoryFilters,
  useSearchHistoryActors,
} from '#/feature/history/hooks/use-history'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import type {
  HistoryDatePreset,
  HistoryItem,
  HistoryQueryParams,
  HistorySortBy,
  HistorySortDirection,
} from '#/feature/history/history-types'

export const Route = createFileRoute('/_authenticated/_platformAdmin/history')({
  component: HistoryPage,
})

export function HistoryPage() {
  const { t } = useTranslation(['history', 'reports'])
  const canExport = useHasPlatformPermission('Platform.History.Export')
  const [exportOpen, setExportOpen] = React.useState(false)

  const [searchInput, setSearchInput] = React.useState('')
  const [debouncedSearch, setDebouncedSearch] = React.useState('')
  const [moduleKey, setModuleKey] = React.useState<string>('all')
  const [actionKey, setActionKey] = React.useState<string>('all')
  const [actorUserId, setActorUserId] = React.useState<string>('all')
  const [datePreset, setDatePreset] = React.useState<HistoryDatePreset>('all')
  const [customFrom, setCustomFrom] = React.useState('')
  const [customTo, setCustomTo] = React.useState('')
  const [viewsOnly, setViewsOnly] = React.useState<boolean | undefined>(
    undefined,
  )
  const [sortBy, setSortBy] = React.useState<HistorySortBy>('createdAt')
  const [sortDirection, setSortDirection] =
    React.useState<HistorySortDirection>('desc')
  const [pageNumber, setPageNumber] = React.useState(1)
  const [pageSize, setPageSize] = React.useState(20)
  const [selectedHistoryId, setSelectedHistoryId] = React.useState<
    string | null
  >(null)

  React.useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
      setPageNumber(1)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const visitPayload = React.useMemo(
    () => ({
      moduleKey: 'history' as const,
      entityType: 'History',
      entityId: 'platform',
      resourceName: null,
    }),
    [],
  )
  useIntentionalViewTracking(true, visitPayload, 'history-page-visit', {
    skipOnReload: true,
  })

  const tzOffsetMinutes = React.useMemo(() => new Date().getTimezoneOffset(), [])

  const queryParams = React.useMemo<HistoryQueryParams>(() => {
    const params: HistoryQueryParams = {
      tzOffsetMinutes,
      sortBy,
      sortDirection,
      pageNumber,
      pageSize,
    }
    if (debouncedSearch) params.search = debouncedSearch
    if (moduleKey !== 'all') params.moduleKey = moduleKey
    if (actionKey !== 'all') params.actionKey = actionKey
    if (actorUserId !== 'all') params.actorUserId = actorUserId
    if (viewsOnly !== undefined) params.viewsOnly = viewsOnly

    if (datePreset === 'custom') {
      if (customFrom) params.fromUtc = new Date(`${customFrom}T00:00:00`).toISOString()
      if (customTo) params.toUtc = new Date(`${customTo}T23:59:59.999`).toISOString()
    } else if (datePreset !== 'all') {
      params.datePreset = datePreset
    }

    return params
  }, [
    actionKey,
    actorUserId,
    customFrom,
    customTo,
    datePreset,
    debouncedSearch,
    moduleKey,
    pageNumber,
    pageSize,
    sortBy,
    sortDirection,
    tzOffsetMinutes,
    viewsOnly,
  ])

  const { data, isLoading, isError, refetch } = useHistory(queryParams)
  const { data: filters } = useHistoryFilters()
  const { data: actors } = useSearchHistoryActors('')

  const selectedSummaryCard: HistorySummaryCardKey | null = React.useMemo(() => {
    if (viewsOnly === true) return 'views'
    if (viewsOnly === false) return 'changes'
    if (datePreset === 'today') return 'today'
    if (
      moduleKey === 'all' &&
      actionKey === 'all' &&
      actorUserId === 'all' &&
      datePreset === 'all' &&
      !debouncedSearch
    ) {
      return 'total'
    }
    return null
  }, [
    actionKey,
    actorUserId,
    datePreset,
    debouncedSearch,
    moduleKey,
    viewsOnly,
  ])

  const handleSelectSummaryCard = (card: HistorySummaryCardKey) => {
    setPageNumber(1)
    if (card === 'total') {
      setViewsOnly(undefined)
      setDatePreset('all')
      setCustomFrom('')
      setCustomTo('')
      return
    }
    if (card === 'today') {
      setViewsOnly(undefined)
      setDatePreset('today')
      return
    }
    if (card === 'changes') {
      setViewsOnly(false)
      return
    }
    setViewsOnly(true)
  }

  const handleViewDetails = (item: HistoryItem) => {
    setSelectedHistoryId(item.id)
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          canExport ? (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => setExportOpen(true)}
              className="gap-1.5"
            >
              <DownloadIcon className="size-4" />
              <span>{t('reports:actions.export')}</span>
            </Button>
          ) : undefined
        }
      />

      <HistorySummaryCards
        selectedCard={selectedSummaryCard}
        onSelectCard={handleSelectSummaryCard}
      />

      {/* Responsive @container/toolbar */}
      <div className="@container/toolbar rounded-xl border bg-card p-4">
        <div className="flex flex-col gap-3 @[920px]/toolbar:flex-row @[920px]/toolbar:flex-wrap @[920px]/toolbar:items-center">
          {/* Search */}
          <div className="relative min-w-[220px] flex-1">
            <SearchIcon className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              type="text"
              value={searchInput}
              onChange={(e) => setSearchInput(e.target.value)}
              placeholder={t('toolbar.searchPlaceholder')}
              className="pe-9 ps-9"
              aria-label={t('toolbar.searchPlaceholder')}
            />
            {searchInput && (
              <Button
                type="button"
                variant="ghost"
                size="icon"
                className="absolute end-1 top-1/2 size-7 -translate-y-1/2"
                onClick={() => setSearchInput('')}
                aria-label={t('toolbar.clearSearch')}
              >
                <XIcon className="size-3.5" />
              </Button>
            )}
          </div>

          {/* Filters */}
          <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 @[720px]/toolbar:flex @[720px]/toolbar:flex-wrap @[720px]/toolbar:items-center">
            <Select
              value={moduleKey}
              onValueChange={(val) => {
                if (!val) return
                setModuleKey(val)
                setPageNumber(1)
              }}
            >
              <SelectTrigger
                aria-label={t('toolbar.module')}
                className="w-full @[720px]/toolbar:w-[165px]"
              >
                <SelectValue>
                  {(val: string | null) =>
                    !val || val === 'all'
                      ? t('toolbar.allModules')
                      : (filters?.modules.find((m) => m.key === val)?.label ??
                        val)
                  }
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t('toolbar.allModules')}</SelectItem>
                {filters?.modules.map((opt) => (
                  <SelectItem key={opt.key} value={opt.key}>
                    {opt.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>

            <Select
              value={actionKey}
              onValueChange={(val) => {
                if (!val) return
                setActionKey(val)
                setPageNumber(1)
              }}
            >
              <SelectTrigger
                aria-label={t('toolbar.action')}
                className="w-full @[720px]/toolbar:w-[155px]"
              >
                <SelectValue>
                  {(val: string | null) =>
                    !val || val === 'all'
                      ? t('toolbar.allActions')
                      : (filters?.actions.find((a) => a.key === val)?.label ??
                        val)
                  }
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t('toolbar.allActions')}</SelectItem>
                {filters?.actions.map((opt) => (
                  <SelectItem key={opt.key} value={opt.key}>
                    {opt.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>

            <Select
              value={actorUserId}
              onValueChange={(val) => {
                if (!val) return
                setActorUserId(val)
                setPageNumber(1)
              }}
            >
              <SelectTrigger
                aria-label={t('toolbar.actor')}
                className="w-full @[720px]/toolbar:w-[170px]"
              >
                <SelectValue>
                  {(val: string | null) =>
                    !val || val === 'all'
                      ? t('toolbar.allActors')
                      : (actors?.find((a) => a.actorUserId === val)
                          ?.displayName ?? val)
                  }
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t('toolbar.allActors')}</SelectItem>
                {actors?.map((a) => (
                  <SelectItem key={a.actorUserId} value={a.actorUserId}>
                    {a.displayName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>

            <Select
              value={datePreset}
              onValueChange={(val) => {
                setDatePreset(val as HistoryDatePreset)
                setPageNumber(1)
              }}
            >
              <SelectTrigger
                aria-label={t('toolbar.dateRange')}
                className="w-full @[720px]/toolbar:w-[155px]"
              >
                <SelectValue>
                  {(val: string | null) => {
                    switch (val) {
                      case 'today':
                        return t('toolbar.today')
                      case 'yesterday':
                        return t('toolbar.yesterday')
                      case 'last7days':
                        return t('toolbar.last7days')
                      case 'last30days':
                        return t('toolbar.last30days')
                      case 'custom':
                        return t('toolbar.customRange')
                      default:
                        return t('toolbar.allTime')
                    }
                  }}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t('toolbar.allTime')}</SelectItem>
                <SelectItem value="today">{t('toolbar.today')}</SelectItem>
                <SelectItem value="yesterday">
                  {t('toolbar.yesterday')}
                </SelectItem>
                <SelectItem value="last7days">
                  {t('toolbar.last7days')}
                </SelectItem>
                <SelectItem value="last30days">
                  {t('toolbar.last30days')}
                </SelectItem>
                <SelectItem value="custom">
                  {t('toolbar.customRange')}
                </SelectItem>
              </SelectContent>
            </Select>

            <Select
              value={`${sortBy}:${sortDirection}`}
              onValueChange={(val) => {
                if (!val) return
                const [nextSort, nextDir] = val.split(':') as [
                  HistorySortBy,
                  HistorySortDirection,
                ]
                setSortBy(nextSort)
                setSortDirection(nextDir)
                setPageNumber(1)
              }}
            >
              <SelectTrigger
                aria-label={t('toolbar.sortBy')}
                className="w-full @[720px]/toolbar:w-[175px]"
              >
                <SelectValue>
                  {(val: string | null) => {
                    switch (val) {
                      case 'createdAt:asc':
                        return `${t('sort.createdAt')} (${t('sort.asc')})`
                      case 'actor:asc':
                        return t('sort.actor')
                      case 'module:asc':
                        return t('sort.module')
                      case 'action:asc':
                        return t('sort.action')
                      default:
                        return `${t('sort.createdAt')} (${t('sort.desc')})`
                    }
                  }}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="createdAt:desc">
                  {t('sort.createdAt')} ({t('sort.desc')})
                </SelectItem>
                <SelectItem value="createdAt:asc">
                  {t('sort.createdAt')} ({t('sort.asc')})
                </SelectItem>
                <SelectItem value="actor:asc">{t('sort.actor')}</SelectItem>
                <SelectItem value="module:asc">{t('sort.module')}</SelectItem>
                <SelectItem value="action:asc">{t('sort.action')}</SelectItem>
              </SelectContent>
            </Select>
          </div>
        </div>

        {datePreset === 'custom' && (
          <div className="mt-3 flex flex-wrap items-center gap-3 border-t pt-3">
            <div className="flex items-center gap-2 text-xs">
              <span className="text-muted-foreground">
                {t('toolbar.fromDate')}
              </span>
              <Input
                type="date"
                value={customFrom}
                onChange={(e) => {
                  setCustomFrom(e.target.value)
                  setPageNumber(1)
                }}
                className="h-8 w-[150px]"
              />
            </div>
            <div className="flex items-center gap-2 text-xs">
              <span className="text-muted-foreground">
                {t('toolbar.toDate')}
              </span>
              <Input
                type="date"
                value={customTo}
                onChange={(e) => {
                  setCustomTo(e.target.value)
                  setPageNumber(1)
                }}
                className="h-8 w-[150px]"
              />
            </div>
          </div>
        )}
      </div>

      <HistoryTable
        data={data}
        isLoading={isLoading}
        isError={isError}
        pageSize={pageSize}
        onPageChange={setPageNumber}
        onPageSizeChange={(size) => {
          setPageSize(size)
          setPageNumber(1)
        }}
        onRetry={() => void refetch()}
        onViewDetails={handleViewDetails}
      />

      <HistoryDetailDialog
        historyId={selectedHistoryId}
        open={Boolean(selectedHistoryId)}
        onOpenChange={(open) => {
          if (!open) setSelectedHistoryId(null)
        }}
      />

      <ExportDialog
        moduleKey="History"
        open={exportOpen}
        onOpenChange={setExportOpen}
        parameters={{
          search: debouncedSearch || undefined,
        }}
      />
    </div>
  )
}
