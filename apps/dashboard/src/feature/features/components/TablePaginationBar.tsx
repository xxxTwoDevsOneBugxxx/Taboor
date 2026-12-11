import { ChevronLeftIcon, ChevronRightIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'

interface TablePaginationBarProps {
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
  onPageChange: (page: number) => void
}

export function TablePaginationBar({
  pageNumber,
  pageSize,
  totalCount,
  totalPages,
  onPageChange,
}: TablePaginationBarProps) {
  const { t } = useTranslation('features')

  if (totalCount <= 0) return null

  const safeTotalPages = Math.max(1, totalPages)
  const from = (pageNumber - 1) * pageSize + 1
  const to = Math.min(pageNumber * pageSize, totalCount)

  return (
    <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border bg-surface-subtle/35 px-4 py-3 text-xs text-muted-foreground">
      <span className="font-medium tabular-nums">
        {t('pagination.showing', { from, to, total: totalCount })}
      </span>
      <div className="flex items-center gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={pageNumber <= 1}
          onClick={() => onPageChange(Math.max(1, pageNumber - 1))}
        >
          <ChevronLeftIcon className="size-3.5 rtl:rotate-180" />
          {t('pagination.previous')}
        </Button>
        <span className="rounded-md border border-border bg-card px-2.5 py-1 text-xs font-medium text-foreground tabular-nums">
          {t('pagination.page', {
            page: pageNumber,
            totalPages: safeTotalPages,
          })}
        </span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={pageNumber >= safeTotalPages}
          onClick={() => onPageChange(Math.min(safeTotalPages, pageNumber + 1))}
        >
          {t('pagination.next')}
          <ChevronRightIcon className="size-3.5 rtl:rotate-180" />
        </Button>
      </div>
    </div>
  )
}
