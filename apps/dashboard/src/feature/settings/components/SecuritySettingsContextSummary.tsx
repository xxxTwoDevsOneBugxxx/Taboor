import {
  CheckCircle2Icon,
  ClockIcon,
  LockIcon,
  ShieldCheckIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { formatPlatformDateTime } from '#/lib/platform-format'
import type { PlatformSettingSectionDetail } from '../types/platform-settings.types'
import { SECURITY_SETTING_KEYS } from './SecuritySettingsEditor'

interface SecuritySettingsContextSummaryProps {
  detail: PlatformSettingSectionDetail
  draft: Record<string, string>
  isDirty: boolean
}

function getBool(
  draft: Record<string, string>,
  key: string,
  fallback = false,
) {
  const raw = draft[key]
  if (raw === 'true') return true
  if (raw === 'false') return false
  return fallback
}

export function SecuritySettingsContextSummary({
  detail,
  draft,
  isDirty,
}: SecuritySettingsContextSummaryProps) {
  const { t, i18n } = useTranslation('platformSettings')

  const minLen = draft[SECURITY_SETTING_KEYS.passwordMinLength] ?? '8'
  const maxLen = draft[SECURITY_SETTING_KEYS.passwordMaxLength] ?? '128'
  const reqUpper = getBool(
    draft,
    SECURITY_SETTING_KEYS.passwordRequireUppercase,
    true,
  )
  const reqLower = getBool(
    draft,
    SECURITY_SETTING_KEYS.passwordRequireLowercase,
    false,
  )
  const reqDigit = getBool(
    draft,
    SECURITY_SETTING_KEYS.passwordRequireDigit,
    true,
  )
  const reqSpecial = getBool(
    draft,
    SECURITY_SETTING_KEYS.passwordRequireNonAlphanumeric,
    false,
  )
  const rejectCommon = getBool(
    draft,
    SECURITY_SETTING_KEYS.passwordRejectCommonPasswords,
    false,
  )
  const historyCount = draft[SECURITY_SETTING_KEYS.passwordHistoryCount] ?? '0'

  const lockoutEnabled = getBool(
    draft,
    SECURITY_SETTING_KEYS.accountLockoutEnabled,
    true,
  )
  const maxFailed = draft[SECURITY_SETTING_KEYS.maxFailedLoginAttempts] ?? '10'
  const lockoutMinutes =
    draft[SECURITY_SETTING_KEYS.accountLockoutMinutes] ?? '120'

  const accessExpiry =
    draft[SECURITY_SETTING_KEYS.accessTokenExpiryMinutes] ?? '15'
  const refreshExpiry =
    draft[SECURITY_SETTING_KEYS.refreshTokenExpiryDays] ?? '7'
  const rememberExpiry =
    draft[SECURITY_SETTING_KEYS.rememberMeExpiryDays] ?? '30'
  const maxSessions =
    (draft[SECURITY_SETTING_KEYS.maxConcurrentSessions] ?? '').trim() ||
    t('security.unlimitedPlaceholder')

  return (
    <div className="space-y-4">
      <div className="rounded-xl border border-border/80 bg-card p-4 space-y-3">
        <div className="flex items-start justify-between gap-2">
          <div className="flex items-center gap-2">
            <ShieldCheckIcon className="size-4 text-primary" />
            <h3 className="text-sm font-semibold text-foreground">
              {t('security.context.title')}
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

        <p className="text-xs leading-relaxed text-muted-foreground">
          {t('security.context.description')}
        </p>

        <div className="space-y-2 border-t border-border/60 pt-3 text-xs">
          <div className="font-medium text-foreground">
            {t('security.context.passwordSummary')}
          </div>
          <div className="flex items-center justify-between">
            <span className="text-muted-foreground">
              {t('security.context.lengthRange')}
            </span>
            <span className="font-medium tabular-nums" dir="ltr">
              {minLen}–{maxLen}
            </span>
          </div>
          <div className="flex flex-wrap gap-1.5 pt-0.5">
            {reqUpper && (
              <Badge variant="secondary" className="text-[10px]">
                A–Z
              </Badge>
            )}
            {reqLower && (
              <Badge variant="secondary" className="text-[10px]">
                a–z
              </Badge>
            )}
            {reqDigit && (
              <Badge variant="secondary" className="text-[10px]">
                0–9
              </Badge>
            )}
            {reqSpecial && (
              <Badge variant="secondary" className="text-[10px]">
                !@#
              </Badge>
            )}
            {rejectCommon && (
              <Badge variant="outline" className="text-[10px]">
                {t('security.context.commonBlocked')}
              </Badge>
            )}
            {Number(historyCount) > 0 && (
              <Badge variant="outline" className="text-[10px]">
                {t('security.context.historyBadge', { count: historyCount })}
              </Badge>
            )}
          </div>
        </div>

        <div className="space-y-1.5 border-t border-border/60 pt-3 text-xs">
          <div className="flex items-center justify-between">
            <span className="text-muted-foreground">
              {t('security.context.lockoutLabel')}
            </span>
            <Badge variant={lockoutEnabled ? 'default' : 'secondary'}>
              {lockoutEnabled
                ? t('security.context.lockoutSummary', {
                    attempts: maxFailed,
                    minutes: lockoutMinutes,
                  })
                : t('authentication.providerStatus.Disabled')}
            </Badge>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('security.context.tokenSummary')}
            </span>
            <span className="font-medium tabular-nums">
              {t('security.context.tokenSummaryValues', {
                access: accessExpiry,
                refresh: refreshExpiry,
                remember: rememberExpiry,
              })}
            </span>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('security.context.maxSessionsLabel')}
            </span>
            <span className="font-medium">{maxSessions}</span>
          </div>
        </div>

        <div className="space-y-1.5 border-t border-border/60 pt-3 text-xs text-muted-foreground">
          <div className="flex items-center justify-between gap-2">
            <span>{t('meta.version', { version: detail.version })}</span>
            {detail.updatedByDisplayName && (
              <span className="font-medium text-foreground">
                {detail.updatedByDisplayName}
              </span>
            )}
          </div>
          <div className="text-[11px] text-muted-foreground">
            {detail.updatedAtUtc
              ? t('meta.lastUpdated', {
                  date: formatPlatformDateTime(detail.updatedAtUtc, i18n.language),
                })
              : t('meta.neverModified')}
          </div>
        </div>
      </div>

      <div className="rounded-xl border border-border/80 bg-card p-4 space-y-2.5">
        <div className="flex items-center gap-2 text-xs font-semibold text-foreground">
          <LockIcon className="size-3.5 text-primary" />
          <span>{t('security.context.protectionsTitle')}</span>
        </div>
        <ul className="space-y-1.5 text-xs text-muted-foreground">
          <li className="flex items-start gap-1.5">
            <CheckCircle2Icon className="mt-0.5 size-3.5 shrink-0 text-primary" />
            <span>{t('security.context.protectionExistingPasswords')}</span>
          </li>
          <li className="flex items-start gap-1.5">
            <ClockIcon className="mt-0.5 size-3.5 shrink-0 text-primary" />
            <span>{t('security.context.protectionExistingTokens')}</span>
          </li>
        </ul>
      </div>
    </div>
  )
}
