import { useTranslation } from 'react-i18next'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from '#/components/ui/button'

interface ReportTablePaginationProps {
  pageNumber: number
  totalPages: number
  totalCount: number
  onPageChange: (nextPage: number) => void
}

export function ReportTablePagination({
  pageNumber,
  totalPages,
  totalCount,
  onPageChange,
}: ReportTablePaginationProps) {
  const { t, i18n } = useTranslation('reports')
  const isArabic = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
  const locale = isArabic ? 'ar-EG' : 'en-US'
  const fmt = (n: number) => new Intl.NumberFormat(locale).format(n)

  const PrevIcon = isArabic ? ChevronRight : ChevronLeft
  const NextIcon = isArabic ? ChevronLeft : ChevronRight

  return (
    <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border/60 px-4 py-3 text-xs text-muted-foreground">
      <span>
        {t('table.totalRecords', { count: totalCount })} ({fmt(totalCount)})
      </span>
      <div className="flex items-center gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={pageNumber <= 1}
          onClick={() => onPageChange(pageNumber - 1)}
          className="h-8 gap-1 px-2.5"
        >
          <PrevIcon className="h-3.5 w-3.5" />
          {t('table.previous')}
        </Button>
        <span className="font-mono tabular-nums px-2 text-foreground">
          {fmt(pageNumber)} / {fmt(Math.max(1, totalPages))}
        </span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={pageNumber >= totalPages}
          onClick={() => onPageChange(pageNumber + 1)}
          className="h-8 gap-1 px-2.5"
        >
          {t('table.next')}
          <NextIcon className="h-3.5 w-3.5" />
        </Button>
      </div>
    </div>
  )
}
