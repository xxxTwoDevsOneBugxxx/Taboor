import * as React from 'react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Spinner } from '#/components/ui/spinner'
import { formatLocalDateTime } from '#/lib/date-format'
import { useFeatureActivity } from '../hooks/use-features'

interface FeatureActivityDialogProps {
  featureKey: string | null
  featureName?: string
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function FeatureActivityDialog({
  featureKey,
  featureName,
  open,
  onOpenChange,
}: FeatureActivityDialogProps) {
  const { t, i18n } = useTranslation('features')
  const [page, setPage] = React.useState(1)

  React.useEffect(() => {
    if (open) setPage(1)
  }, [open, featureKey])

  const { data, isLoading } = useFeatureActivity(
    featureKey ?? undefined,
    undefined,
    page,
    open,
  )

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="w-[min(95vw,680px)] max-w-[min(95vw,680px)] sm:max-w-[min(95vw,680px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('activityDialog.title')}</DialogTitle>
          {featureName && (
            <DialogDescription>{featureName}</DialogDescription>
          )}
        </DialogHeader>

        <div className="max-h-[60vh] space-y-3 overflow-y-auto pe-1">
          {isLoading ? (
            <div className="flex justify-center py-8">
              <Spinner className="size-6" />
            </div>
          ) : !data?.items.length ? (
            <p className="py-8 text-center text-sm text-muted-foreground">
              {t('activityDialog.empty')}
            </p>
          ) : (
            data.items.map((item) => (
              <div
                key={item.id}
                className="rounded-xl border border-border/70 bg-card/60 p-3 text-sm"
              >
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="font-medium text-foreground">
                    {item.eventTitle}
                  </span>
                  <Badge variant="outline">{item.actionLabel}</Badge>
                </div>
                <div className="mt-1 flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                  <span>{item.actorName}</span>
                  {item.actorEmail && <span>({item.actorEmail})</span>}
                  <span>•</span>
                  <span>
                    {formatLocalDateTime(item.createdAt, i18n.language)}
                  </span>
                </div>
                {item.reason && (
                  <p className="mt-1.5 text-xs text-muted-foreground">
                    {t('table.reason')}: {item.reason}
                  </p>
                )}
              </div>
            ))
          )}
        </div>
      </DialogContent>
    </Dialog>
  )
}
