import { ChevronLeftIcon, ChevronRightIcon, EyeIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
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
import { formatLocalDateTime } from '#/lib/date-format'
import type {
  SupportPagedResult,
  SupportTicketListItemDto,
} from '../types/support-types'
import {
  TicketPriorityBadge,
  TicketSlaBadge,
  TicketSourceBadge,
  TicketStatusBadge,
} from './TicketStatusBadges'

interface SupportTableViewProps {
  pagedTickets?: SupportPagedResult<SupportTicketListItemDto>
  isLoading?: boolean
  isError?: boolean
  pageSize?: number
  onOpenTicket: (ticketId: string) => void
  onPageChange: (page: number) => void
  onPageSizeChange?: (size: number) => void
}

export function SupportTableView({
  pagedTickets,
  isLoading = false,
  isError = false,
  pageSize = 20,
  onOpenTicket,
  onPageChange,
  onPageSizeChange,
}: SupportTableViewProps) {
  const { t, i18n } = useTranslation(['support', 'common'])

  const items = pagedTickets?.items ?? []
  const pageNumber = pagedTickets?.pageNumber ?? 1
  const totalCount = pagedTickets?.totalCount ?? items.length
  const totalPages = pagedTickets?.totalPages ?? 1

  if (isLoading) {
    return (
      <div className="space-y-2 rounded-xl border border-border bg-card p-4">
        {Array.from({ length: 6 }).map((_, idx) => (
          <Skeleton key={idx} className="h-12 w-full" />
        ))}
      </div>
    )
  }

  if (isError) {
    return (
      <div className="rounded-xl border border-destructive/40 bg-card p-8 text-center text-sm text-destructive">
        {t('support:inbox.emptyList')}
      </div>
    )
  }

  if (items.length === 0) {
    return (
      <div className="rounded-xl border border-border bg-card p-10 text-center">
        <p className="font-medium text-foreground">{t('support:inbox.emptyList')}</p>
      </div>
    )
  }

  const from = (pageNumber - 1) * pageSize + 1
  const to = Math.min(totalCount, pageNumber * pageSize)

  return (
    <div className="space-y-3">
      <div className="overflow-x-auto rounded-xl border border-border bg-card">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead className="whitespace-nowrap">#</TableHead>
              <TableHead>{t('support:dialogs.subject')}</TableHead>
              <TableHead className="hidden sm:table-cell">
                {t('support:details.requester')}
              </TableHead>
              <TableHead className="hidden xl:table-cell">
                {t('support:dialogs.source')}
              </TableHead>
              <TableHead className="hidden md:table-cell">
                {t('support:dialogs.priority')}
              </TableHead>
              <TableHead>{t('support:dialogs.status')}</TableHead>
              <TableHead className="hidden lg:table-cell">
                {t('support:details.sla')}
              </TableHead>
              <TableHead className="hidden lg:table-cell">
                {t('support:details.agent')}
              </TableHead>
              <TableHead className="text-end" />
            </TableRow>
          </TableHeader>
          <TableBody>
            {items.map((tk) => (
              <TableRow
                key={tk.id}
                className="hover:bg-muted/40 cursor-pointer"
                onClick={() => onOpenTicket(tk.id)}
              >
                <TableCell className="whitespace-nowrap font-mono text-xs font-semibold text-primary">
                  <span dir="ltr">{tk.ticketNumber}</span>
                </TableCell>
                <TableCell className="max-w-[220px] sm:max-w-[280px]">
                  <div className="truncate font-medium text-foreground">
                    {tk.subject}
                  </div>
                  <div className="text-muted-foreground truncate text-xs sm:hidden">
                    {tk.ownerName}
                  </div>
                  <div className="text-muted-foreground hidden text-xs sm:block">
                    {formatLocalDateTime(tk.lastActivityAtUtc, i18n.language)}
                  </div>
                </TableCell>
                <TableCell className="hidden sm:table-cell">
                  <div className="text-sm font-medium text-foreground">
                    {tk.ownerName}
                  </div>
                  {tk.tenantName && (
                    <div className="text-muted-foreground text-xs">
                      {tk.tenantName}
                    </div>
                  )}
                </TableCell>
                <TableCell className="hidden xl:table-cell">
                  <TicketSourceBadge source={tk.source} />
                </TableCell>
                <TableCell className="hidden md:table-cell">
                  <TicketPriorityBadge priority={tk.priority} />
                </TableCell>
                <TableCell className="whitespace-nowrap">
                  <TicketStatusBadge status={tk.status} />
                </TableCell>
                <TableCell className="hidden lg:table-cell">
                  <TicketSlaBadge
                    firstResponseBreached={tk.firstResponseBreached}
                    resolutionBreached={tk.resolutionBreached}
                    isSlaPaused={false}
                  />
                </TableCell>
                <TableCell className="hidden text-sm lg:table-cell">
                  {tk.assignedAgentName ?? t('support:dialogs.unassigned')}
                </TableCell>
                <TableCell className="text-end">
                  <Button
                    type="button"
                    size="xs"
                    variant="ghost"
                    aria-label={t('support:actions.viewDetails', {
                      defaultValue: 'View details',
                    })}
                    onClick={(e) => {
                      e.stopPropagation()
                      onOpenTicket(tk.id)
                    }}
                  >
                    <EyeIcon className="size-4" />
                  </Button>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>

      {totalCount > 0 && (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-card px-4 py-2.5 text-sm">
          <div className="text-muted-foreground tabular-nums">
            {t('common:pagination.showing', {
              from,
              to,
              total: totalCount,
              defaultValue: `${from}–${to} / ${totalCount}`,
            })}
          </div>

          <div className="flex flex-wrap items-center gap-3">
            {onPageSizeChange && (
              <Select
                value={String(pageSize)}
                onValueChange={(v) => onPageSizeChange(Number(v ?? 20))}
              >
                <SelectTrigger className="h-8 w-[74px]">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {[10, 20, 50].map((size) => (
                    <SelectItem key={size} value={String(size)}>
                      {size}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}

            <div className="flex items-center gap-1.5">
              <Button
                type="button"
                variant="outline"
                size="icon"
                className="size-8"
                disabled={pageNumber <= 1}
                onClick={() => onPageChange(pageNumber - 1)}
              >
                <ChevronLeftIcon className="size-4 rtl:rotate-180" />
              </Button>
              <span className="min-w-[48px] text-center text-xs tabular-nums">
                {pageNumber} / {Math.max(1, totalPages)}
              </span>
              <Button
                type="button"
                variant="outline"
                size="icon"
                className="size-8"
                disabled={pageNumber >= totalPages}
                onClick={() => onPageChange(pageNumber + 1)}
              >
                <ChevronRightIcon className="size-4 rtl:rotate-180" />
              </Button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
