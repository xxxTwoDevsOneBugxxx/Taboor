import { AlertTriangleIcon, RefreshCwIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'

interface PlatformTimeZoneGuardNoticeProps {
  isError: boolean
  isLoaded: boolean
  isRetrying: boolean
  onRetry: () => void
}

/**
 * Displays a localized alert with a Retry action whenever the public platform
 * timezone configuration failed to load, explaining why scheduling fields are locked.
 */
export function PlatformTimeZoneGuardNotice({
  isError,
  isLoaded,
  isRetrying,
  onRetry,
}: PlatformTimeZoneGuardNoticeProps) {
  const { t } = useTranslation('platformSettings')

  if (isLoaded || !isError) {
    return null
  }

  return (
    <div
      role="alert"
      className="flex flex-col gap-3 rounded-lg border border-destructive/40 bg-destructive/10 px-4 py-3 text-xs text-destructive sm:flex-row sm:items-center sm:justify-between"
    >
      <div className="flex items-start gap-2.5">
        <AlertTriangleIcon className="mt-0.5 size-4 shrink-0" />
        <div className="space-y-0.5">
          <p className="font-semibold">{t('messages.timeZoneConfigErrorTitle')}</p>
          <p className="text-destructive/90">
            {t('messages.timeZoneConfigErrorDescription')}
          </p>
        </div>
      </div>
      <Button
        type="button"
        size="sm"
        variant="outline"
        disabled={isRetrying}
        onClick={onRetry}
        className="shrink-0 border-destructive/40 bg-background text-foreground hover:bg-destructive/10"
      >
        <RefreshCwIcon
          className={`me-1.5 size-3.5 ${isRetrying ? 'animate-spin' : ''}`}
        />
        {t('messages.retryTimeZoneConfig')}
      </Button>
    </div>
  )
}
