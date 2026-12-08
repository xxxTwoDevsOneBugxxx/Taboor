import { ArrowLeftIcon, ArrowRightIcon, LockIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import type { HistoryChangeItem } from '../history-types'

interface HistoryChangeListProps {
  changes: HistoryChangeItem[]
  emptyMessage?: string
  compact?: boolean
}

export function HistoryChangeList({
  changes,
  emptyMessage,
  compact = false,
}: HistoryChangeListProps) {
  const { t, i18n } = useTranslation('history')
  const isRtl = i18n.dir() === 'rtl'
  const ArrowIcon = isRtl ? ArrowLeftIcon : ArrowRightIcon

  if (changes.length === 0) {
    if (!emptyMessage) return null
    return (
      <div className="rounded-xl border border-dashed border-border bg-muted/20 p-4 text-center text-xs text-muted-foreground">
        {emptyMessage}
      </div>
    )
  }

  return (
    <div className={compact ? 'space-y-2' : 'space-y-2.5'}>
      {changes.map((change) => {
        const hasPrevious = change.previousValue !== null
        const hasNew = change.newValue !== null

        return (
          <div
            key={change.fieldKey}
            className="rounded-xl border border-border bg-card p-3.5 text-xs shadow-2xs"
          >
            <div className="mb-2 flex items-center justify-between gap-2">
              <span className="font-semibold text-foreground">
                {change.fieldLabel}
              </span>
              {change.isSensitive && (
                <LockIcon className="size-3.5 shrink-0 text-muted-foreground" />
              )}
            </div>

            {!hasPrevious && hasNew ? (
              <div className="min-w-0 rounded-lg border border-success/25 bg-success/5 px-3 py-2 text-foreground">
                <div className="mb-0.5 text-[10px] font-medium uppercase tracking-wide text-success-foreground/80">
                  {t('detail.newValue')}
                </div>
                <div className="break-words font-mono text-[11px]">
                  {change.newValue}
                </div>
              </div>
            ) : (
              <div className="grid grid-cols-1 gap-2 sm:grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)] sm:items-center">
                <div className="min-w-0 rounded-lg border border-destructive/20 bg-destructive/5 px-3 py-2 text-muted-foreground">
                  <div className="mb-0.5 text-[10px] font-medium uppercase tracking-wide text-muted-foreground/80">
                    {t('detail.previousValue')}
                  </div>
                  <div className="break-words font-mono text-[11px]">
                    {change.previousValue ?? '—'}
                  </div>
                </div>
                <div className="hidden justify-center sm:flex">
                  <ArrowIcon className="size-3.5 text-muted-foreground" />
                </div>
                <div className="min-w-0 rounded-lg border border-success/25 bg-success/5 px-3 py-2 text-foreground">
                  <div className="mb-0.5 text-[10px] font-medium uppercase tracking-wide text-success-foreground/80">
                    {t('detail.newValue')}
                  </div>
                  <div className="break-words font-mono text-[11px]">
                    {change.newValue ?? '—'}
                  </div>
                </div>
              </div>
            )}
          </div>
        )
      })}
    </div>
  )
}
