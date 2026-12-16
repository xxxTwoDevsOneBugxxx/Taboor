import { MailIcon, ServerIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { formatPlatformDateTime } from '#/lib/platform-format'
import type {
  EmailServiceStatus,
  PlatformSettingSectionDetail,
} from '../../types/platform-settings.types'
import { EMAIL_SETTING_KEYS } from './EmailSettingsWorkspace'

interface EmailSettingsContextSummaryProps {
  detail: PlatformSettingSectionDetail
  draft: Record<string, string>
  isDirty: boolean
  status?: EmailServiceStatus | null
}

export function EmailSettingsContextSummary({
  detail,
  draft,
  isDirty,
  status,
}: EmailSettingsContextSummaryProps) {
  const { t, i18n } = useTranslation('platformSettings')

  const senderEn =
    (draft[EMAIL_SETTING_KEYS.senderNameEn] ?? '').trim() ||
    status?.effectiveSenderNameEn ||
    'Taboor'
  const senderAr =
    (draft[EMAIL_SETTING_KEYS.senderNameAr] ?? '').trim() ||
    status?.effectiveSenderNameAr ||
    'طابور'
  const senderEmail =
    (draft[EMAIL_SETTING_KEYS.senderEmail] ?? '').trim() ||
    status?.effectiveSenderEmail ||
    'taboor15@gmail.com'
  const replyTo = (draft[EMAIL_SETTING_KEYS.replyToEmail] ?? '').trim() || '—'

  return (
    <div className="space-y-4">
      <div className="rounded-xl border border-border/80 bg-card p-4 space-y-3">
        <div className="flex items-start justify-between gap-2">
          <div className="flex items-center gap-2">
            <MailIcon className="size-4 text-primary" />
            <h3 className="text-sm font-semibold text-foreground">
              {t('email.context.title')}
            </h3>
          </div>
          {isDirty && (
            <Badge
              variant="outline"
              className="border-amber-500/40 bg-amber-500/10 text-amber-700 dark:text-amber-300 text-[11px]"
            >
              {t('actions.unsavedChanges')}
            </Badge>
          )}
        </div>

        <div className="space-y-1.5 border-t border-border/60 pt-3 text-xs">
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('email.context.senderEn')}
            </span>
            <span className="font-medium text-foreground" dir="ltr">
              {senderEn}
            </span>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('email.context.senderAr')}
            </span>
            <span className="font-medium text-foreground" dir="rtl">
              {senderAr}
            </span>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('email.context.senderEmail')}
            </span>
            <span className="font-mono text-[11px] text-foreground" dir="ltr">
              {senderEmail}
            </span>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('email.context.replyTo')}
            </span>
            <span className="font-mono text-[11px] text-foreground" dir="ltr">
              {replyTo}
            </span>
          </div>
        </div>

        {status && (
          <div className="space-y-1.5 border-t border-border/60 pt-3 text-xs">
            <div className="flex items-center justify-between gap-2">
              <span className="flex items-center gap-1 text-muted-foreground">
                <ServerIcon className="size-3.5" />
                {t('email.context.smtpStatus')}
              </span>
              <Badge
                variant={status.credentialsConfigured ? 'default' : 'secondary'}
              >
                {status.effectiveStatus}
              </Badge>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-muted-foreground">
                {t('email.context.templatesCount')}
              </span>
              <span className="font-medium tabular-nums">
                {status.registeredTemplatesCount} ({status.customPublishedTemplatesCount}{' '}
                {t('email.context.customCount')}, {status.draftTemplatesCount}{' '}
                {t('email.context.draftCount')})
              </span>
            </div>
          </div>
        )}

        <div className="space-y-1 border-t border-border/60 pt-3 text-[11px] text-muted-foreground">
          <div>{t('meta.version', { version: detail.version })}</div>
          <div>
            {detail.updatedAtUtc
              ? t('meta.lastUpdated', {
                  date: formatPlatformDateTime(
                    detail.updatedAtUtc,
                    i18n.language,
                  ),
                })
              : t('meta.neverModified')}
          </div>
        </div>
      </div>
    </div>
  )
}
