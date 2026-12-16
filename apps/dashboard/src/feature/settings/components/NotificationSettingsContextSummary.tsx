import { BellRingIcon, CheckCircle2Icon, MailIcon, ShieldCheckIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import type { NotificationSettingsStatus } from '../types/platform-settings.types'
import { NOTIFICATION_SETTING_KEYS } from './NotificationSettingsEditor'

interface NotificationSettingsContextSummaryProps {
  draft: Record<string, string | null>
  status: NotificationSettingsStatus | null
}

export function NotificationSettingsContextSummary({
  draft,
  status,
}: NotificationSettingsContextSummaryProps) {
  const { t } = useTranslation('platformSettings')
  const inAppOn = (draft[NOTIFICATION_SETTING_KEYS.inAppEnabled] ?? 'true') === 'true'
  const emailOn = (draft[NOTIFICATION_SETTING_KEYS.emailEnabled] ?? 'true') === 'true'
  const mandatoryCount = status?.events.filter((e) => e.isMandatory).length ?? 0
  const optionalCount = status?.events.filter((e) => !e.isMandatory).length ?? 0

  return (
    <div className="space-y-3 rounded-xl border border-border/70 bg-card p-4 text-xs">
      <div className="flex items-center gap-2 font-medium text-foreground">
        <BellRingIcon className="size-4 text-primary" />
        <span>{t('notifications.summary.title')}</span>
      </div>

      <div className="space-y-2 text-muted-foreground">
        <div className="flex items-center justify-between">
          <span>{t('notifications.channels.inApp')}</span>
          <Badge variant={inAppOn ? 'default' : 'secondary'}>
            {inAppOn ? t('notifications.status.enabled') : t('notifications.status.disabled')}
          </Badge>
        </div>
        <div className="flex items-center justify-between">
          <span className="flex items-center gap-1">
            <MailIcon className="size-3.5" />
            {t('notifications.channels.email')}
          </span>
          <Badge variant={emailOn && (status?.smtpConfigured ?? true) ? 'default' : 'secondary'}>
            {!status?.smtpConfigured
              ? t('notifications.status.smtpMissing')
              : emailOn
                ? t('notifications.status.enabled')
                : t('notifications.status.disabled')}
          </Badge>
        </div>
        <div className="flex items-center justify-between">
          <span className="flex items-center gap-1">
            <ShieldCheckIcon className="size-3.5 text-teal-600" />
            {t('notifications.summary.mandatoryEvents')}
          </span>
          <span className="font-medium text-foreground">{mandatoryCount}</span>
        </div>
        <div className="flex items-center justify-between">
          <span className="flex items-center gap-1">
            <CheckCircle2Icon className="size-3.5" />
            {t('notifications.summary.optionalEvents')}
          </span>
          <span className="font-medium text-foreground">{optionalCount}</span>
        </div>
      </div>
    </div>
  )
}
