import { EyeIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { formatLocalDate, formatLocalTime } from '#/lib/date-format'
import type { HistoryItem, HistoryPagedResponse } from '../history-types'

const GUID_REGEX =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

function formatFallbackIdentifier(entityId: string): string {
  if (/^\d+$/.test(entityId)) return `#${entityId}`
  if (GUID_REGEX.test(entityId)) return `${entityId.slice(0, 8)}…`
  return entityId
}

interface HistoryTableProps {
  data?: HistoryPagedResponse
  isLoading: boolean
  isError: boolean
  pageSize: number
  onPageChange: (page: number) => void
  onPageSizeChange: (size: number) => void
  onRetry: () => void
  onViewDetails: (item: HistoryItem) => void
}

function getActionBadgeVariant(
  actionKey: string,
): 'success' | 'info' | 'warning' | 'destructive' | 'muted' {
  switch (actionKey) {
    case 'create':
    case 'activate':
    case 'restore':
    case 'unblock':
      return 'success'
    case 'delete':
    case 'block':
    case 'suspend':
    case 'cancel':
      return 'destructive'
    case 'deactivate':
    case 'security':
      return 'warning'
    case 'view':
      return 'muted'
    default:
      return 'info'
  }
}

export function HistoryTable({
  data,
  isLoading,
  isError,
  pageSize,
  onPageChange,
  onPageSizeChange,
  onRetry,
  onViewDetails,
}: HistoryTableProps) {
  const { t, i18n } = useTranslation('history')

  if (isLoading && !data) {
    return (
      <div className="rounded-xl border bg-card p-4">
        <div className="space-y-3">
          {Array.from({ length: 6 }).map((_, idx) => (
            <Skeleton key={idx} className="h-12 w-full" />
          ))}
        </div>
      </div>
    )
  }

  if (isError && !data) {
    return (
      <div className="flex flex-col items-center justify-center rounded-xl border bg-card px-6 py-12 text-center">
        <h3 className="text-base font-semibold">{t('states.errorTitle')}</h3>
        <p className="mt-1 text-sm text-muted-foreground">
          {t('states.errorDescription')}
        </p>
        <Button variant="outline" className="mt-4" onClick={onRetry}>
          {t('states.retry')}
        </Button>
      </div>
    )
  }

  const items = data?.items ?? []
  if (items.length === 0) {
    return (
      <div className="flex flex-col items-center justify-center rounded-xl border bg-card px-6 py-12 text-center">
        <h3 className="text-base font-semibold">{t('states.emptyTitle')}</h3>
        <p className="mt-1 text-sm text-muted-foreground">
          {t('states.emptyDescription')}
        </p>
      </div>
    )
  }

  const totalCount = data?.totalCount ?? 0
  const pageNumber = data?.pageNumber ?? 1
  const totalPages = Math.max(1, data?.totalPages ?? 1)
  const from = totalCount === 0 ? 0 : (pageNumber - 1) * pageSize + 1
  const to = Math.min(pageNumber * pageSize, totalCount)

  return (
    <div className="space-y-4">
      <div className="overflow-x-auto rounded-xl border bg-card">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{t('table.actor')}</TableHead>
              <TableHead>{t('table.action')}</TableHead>
              <TableHead>{t('table.module')}</TableHead>
              <TableHead>{t('table.resource')}</TableHead>
              <TableHead>{t('table.dateTime')}</TableHead>
              <TableHead className="text-end">{t('table.actions')}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {items.map((item) => (
              <TableRow key={item.id}>
                <TableCell className="max-w-[200px]">
                  <div className="truncate font-medium">
                    {item.actorDisplayName}
                  </div>
                  {item.actorEmail && (
                    <div className="truncate text-xs text-muted-foreground">
                      {item.actorEmail}
                    </div>
                  )}
                </TableCell>
                <TableCell className="max-w-[240px]">
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge variant={getActionBadgeVariant(item.actionKey)}>
                      {item.actionLabel}
                    </Badge>
                    <span className="truncate text-sm font-medium">
                      {item.eventTitle}
                    </span>
                  </div>
                </TableCell>
                <TableCell>
                  <Badge variant="outline">{item.moduleLabel}</Badge>
                </TableCell>
                <TableCell className="max-w-[200px]">
                  {item.actionKey === 'view' ? (
                    <span className="text-sm text-muted-foreground">
                      {t('table.noResource')}
                    </span>
                  ) : (
                    <div
                      className="truncate text-sm font-medium"
                      title={item.resourceName || item.entityId}
                    >
                      {item.resourceName ||
                        (item.entityId
                          ? formatFallbackIdentifier(item.entityId)
                          : t('table.noResource'))}
                    </div>
                  )}
                  {item.hasChanges && (
                    <div className="text-xs text-muted-foreground">
                      {t('table.changesCount', { count: item.changeCount })}
                    </div>
                  )}
                </TableCell>
                <TableCell className="whitespace-nowrap">
                  <div className="text-sm font-medium text-foreground tabular-nums">
                    {formatLocalDate(item.createdAt, i18n.language)}
                  </div>
                  <div className="text-xs text-muted-foreground tabular-nums">
                    {formatLocalTime(item.createdAt, i18n.language)}
                  </div>
                </TableCell>
                <TableCell className="text-end">
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    onClick={() => onViewDetails(item)}
                  >
                    <EyeIcon className="me-1.5 size-4" />
                    {t('table.viewDetails')}
                  </Button>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>

      <div className="flex flex-wrap items-center justify-between gap-3 px-1 text-sm text-muted-foreground">
        <div>{t('pagination.showing', { from, to, total: totalCount })}</div>
        <div className="flex flex-wrap items-center gap-3">
          <div className="flex items-center gap-2">
            <span>{t('pagination.perPage')}</span>
            <Select
              value={String(pageSize)}
              onValueChange={(val) => onPageSizeChange(Number(val))}
            >
              <SelectTrigger className="h-8 w-[72px]">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="10">10</SelectItem>
                <SelectItem value="20">20</SelectItem>
                <SelectItem value="50">50</SelectItem>
                <SelectItem value="100">100</SelectItem>
              </SelectContent>
            </Select>
          </div>
          <div className="flex items-center gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={pageNumber <= 1}
              onClick={() => onPageChange(pageNumber - 1)}
            >
              {t('activityTab.previous')}
            </Button>
            <span className="whitespace-nowrap">
              {t('pagination.pageOf', { page: pageNumber, totalPages })}
            </span>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={pageNumber >= totalPages}
              onClick={() => onPageChange(pageNumber + 1)}
            >
              {t('activityTab.next')}
            </Button>
          </div>
        </div>
      </div>
    </div>
  )
}
