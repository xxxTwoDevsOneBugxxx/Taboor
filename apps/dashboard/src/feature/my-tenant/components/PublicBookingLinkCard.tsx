import * as React from 'react'
import { CheckIcon, CopyIcon, Link2Icon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { toast } from '#/components/ui/toast'

interface PublicBookingLinkCardProps {
  slug: string
}

export function PublicBookingLinkCard({ slug }: PublicBookingLinkCardProps) {
  const { t } = useTranslation('common')
  const [copied, setCopied] = React.useState(false)

  const origin = typeof window !== 'undefined' ? window.location.origin : ''
  const bookingUrl = `${origin}/t/${slug}`

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(bookingUrl)
      setCopied(true)
      toast.add({
        title: t('workspace.bookingLinkCopied'),
        description: bookingUrl,
        type: 'success',
      })
      window.setTimeout(() => setCopied(false), 2000)
    } catch {
      toast.add({
        title: bookingUrl,
        type: 'info',
      })
    }
  }

  return (
    <section className="rounded-xl border bg-card p-5 shadow-2xs space-y-4">
      <div className="flex items-start gap-3 border-b pb-3.5">
        <div className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
          <Link2Icon className="size-4" />
        </div>
        <div>
          <h2 className="text-base font-semibold text-foreground">
            {t('workspace.settings.bookingLinkTitle')}
          </h2>
          <p className="text-xs text-muted-foreground">
            {t('workspace.settings.bookingLinkSubtitle')}
          </p>
        </div>
      </div>

      <div className="space-y-3">
        <div>
          <span className="text-[11px] font-medium text-muted-foreground block mb-1">
            {t('workspace.settings.slugLabel')}
          </span>
          <span
            dir="ltr"
            className="inline-flex items-center rounded-md border bg-muted/60 px-2.5 py-1 font-mono text-xs text-foreground"
          >
            {slug}
          </span>
        </div>

        <div>
          <span className="text-[11px] font-medium text-muted-foreground block mb-1">
            {t('workspace.settings.publicUrlLabel')}
          </span>
          <div className="flex items-center gap-2">
            <div
              dir="ltr"
              className="min-w-0 flex-1 truncate rounded-lg border bg-background px-3 py-2 font-mono text-xs text-foreground"
            >
              {bookingUrl}
            </div>
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => void handleCopy()}
              className="shrink-0"
            >
              {copied ? (
                <>
                  <CheckIcon className="text-emerald-600" />
                  <span>{t('workspace.settings.copied')}</span>
                </>
              ) : (
                <>
                  <CopyIcon />
                  <span>{t('workspace.settings.copy')}</span>
                </>
              )}
            </Button>
          </div>
        </div>

        <p className="text-[11px] leading-relaxed text-muted-foreground">
          {t('tenantForm.hints.slugImmutable')}
        </p>
      </div>
    </section>
  )
}
