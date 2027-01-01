import {
  AlertTriangleIcon,
  CheckCircle2Icon,
  KeyRoundIcon,
  ShieldAlertIcon,
  UsersIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { formatPlatformDateTime } from '#/lib/platform-format'
import type {
  AuthenticationSettingsStatus,
  PlatformSettingSectionDetail,
} from '../types/platform-settings.types'
import { AUTH_SETTING_KEYS } from './AuthenticationSettingsEditor'

interface AuthenticationSettingsContextSummaryProps {
  detail: PlatformSettingSectionDetail
  draft: Record<string, string>
  isDirty: boolean
  status?: AuthenticationSettingsStatus | null
}

function getBool(draft: Record<string, string>, key: string, fallback = true) {
  const raw = draft[key]
  if (raw === 'true') return true
  if (raw === 'false') return false
  return fallback
}

export function AuthenticationSettingsContextSummary({
  detail,
  draft,
  isDirty,
  status,
}: AuthenticationSettingsContextSummaryProps) {
  const { t, i18n } = useTranslation('platformSettings')

  const emailPasswordEnabled = getBool(
    draft,
    AUTH_SETTING_KEYS.emailPasswordEnabled,
    true,
  )
  const googleEnabled = getBool(draft, AUTH_SETTING_KEYS.googleEnabled, true)
  const facebookEnabled = getBool(
    draft,
    AUTH_SETTING_KEYS.facebookEnabled,
    true,
  )
  const customerRegEnabled = getBool(
    draft,
    AUTH_SETTING_KEYS.customerRegistrationEnabled,
    true,
  )
  const businessRegEnabled = getBool(
    draft,
    AUTH_SETTING_KEYS.businessRegistrationEnabled,
    true,
  )
  const emailVerificationRequired = getBool(
    draft,
    AUTH_SETTING_KEYS.emailVerificationRequired,
    true,
  )

  const otpExpiry = draft[AUTH_SETTING_KEYS.otpExpiryMinutes] ?? '10'
  const otpCooldown = draft[AUTH_SETTING_KEYS.otpResendCooldownSeconds] ?? '0'
  const inviteExpiry = draft[AUTH_SETTING_KEYS.invitationExpiryHours] ?? '48'

  const googleInfo = status?.providers.find((p) => p.providerKey === 'google')
  const facebookInfo = status?.providers.find(
    (p) => p.providerKey === 'facebook',
  )
  const googleAvailable =
    googleEnabled &&
    Boolean(googleInfo?.isWebConfigured || googleInfo?.isMobileConfigured)
  const facebookAvailable =
    facebookEnabled &&
    Boolean(facebookInfo?.isWebConfigured || facebookInfo?.isMobileConfigured)

  const accessibility = status?.accessibility

  return (
    <div className="space-y-4">
      <div className="rounded-xl border border-border/80 bg-card p-4 space-y-3">
        <div className="flex items-start justify-between gap-2">
          <div className="flex items-center gap-2">
            <KeyRoundIcon className="size-4 text-primary" />
            <h3 className="text-sm font-semibold text-foreground">
              {t('authentication.context.title')}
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
          {isDirty
            ? t('authentication.context.draftNotice')
            : t('authentication.context.persistedNotice')}
        </p>

        <div className="space-y-2 border-t border-border/60 pt-3 text-xs">
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('authentication.context.emailPassword')}
            </span>
            <Badge variant={emailPasswordEnabled ? 'default' : 'secondary'}>
              {emailPasswordEnabled
                ? t('authentication.providerStatus.Available')
                : t('authentication.providerStatus.Disabled')}
            </Badge>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('authentication.context.google')}
            </span>
            <Badge variant={googleAvailable ? 'default' : 'outline'}>
              {googleAvailable
                ? t('authentication.providerStatus.Available')
                : googleEnabled
                  ? t('authentication.providerStatus.NotConfigured')
                  : t('authentication.providerStatus.Disabled')}
            </Badge>
          </div>
          <div className="flex items-center justify-between gap-2">
            <span className="text-muted-foreground">
              {t('authentication.context.facebook')}
            </span>
            <Badge variant={facebookAvailable ? 'default' : 'outline'}>
              {facebookAvailable
                ? t('authentication.providerStatus.Available')
                : facebookEnabled
                  ? t('authentication.providerStatus.NotConfigured')
                  : t('authentication.providerStatus.Disabled')}
            </Badge>
          </div>
        </div>

        <div className="space-y-1.5 border-t border-border/60 pt-3 text-xs">
          <div className="flex items-center gap-2 text-foreground/80">
            <CheckCircle2Icon className="size-3.5 shrink-0 text-primary" />
            <span>
              {t('authentication.context.customerReg', {
                state: customerRegEnabled
                  ? t('boolean.enabled')
                  : t('boolean.disabled'),
              })}
            </span>
          </div>
          <div className="flex items-center gap-2 text-foreground/80">
            <CheckCircle2Icon className="size-3.5 shrink-0 text-primary" />
            <span>
              {t('authentication.context.businessReg', {
                state: businessRegEnabled
                  ? t('boolean.enabled')
                  : t('boolean.disabled'),
              })}
            </span>
          </div>
          <div className="flex items-center gap-2 text-foreground/80">
            <CheckCircle2Icon className="size-3.5 shrink-0 text-primary" />
            <span>
              {t('authentication.context.emailVerify', {
                state: emailVerificationRequired
                  ? t('boolean.enabled')
                  : t('boolean.disabled'),
              })}
            </span>
          </div>
          <div className="flex items-center gap-2 text-foreground/80">
            <CheckCircle2Icon className="size-3.5 shrink-0 text-primary" />
            <span>
              {t('authentication.context.otpSummary', {
                expiry: otpExpiry,
                cooldown: otpCooldown,
              })}
            </span>
          </div>
          <div className="flex items-center gap-2 text-foreground/80">
            <CheckCircle2Icon className="size-3.5 shrink-0 text-primary" />
            <span>
              {t('authentication.context.inviteExpiry', {
                hours: inviteExpiry,
              })}
            </span>
          </div>
        </div>

        {detail.updatedAtUtc && (
          <div className="border-t border-border/60 pt-2.5 text-[11px] text-muted-foreground">
            {t('meta.lastUpdated', {
              date: formatPlatformDateTime(detail.updatedAtUtc, i18n.language),
            })}
          </div>
        )}
      </div>

      {accessibility && (
        <div className="rounded-xl border border-border/80 bg-card p-4 space-y-2.5">
          <div className="flex items-center gap-2">
            <UsersIcon className="size-4 text-primary" />
            <h4 className="text-xs font-semibold text-foreground">
              {t('authentication.context.accessibilityTitle')}
            </h4>
          </div>
          <ul className="space-y-1 text-xs text-muted-foreground">
            <li>
              {t('authentication.context.activeUsersCount', {
                count: accessibility.totalActiveUsers,
              })}
            </li>
            <li>
              {t('authentication.context.passwordOnlyCount', {
                count: accessibility.passwordOnlyUsers,
              })}
            </li>
            <li>
              {t('authentication.context.activeAdminsCount', {
                count: accessibility.activeAdminsCount,
              })}
            </li>
          </ul>
          {!emailPasswordEnabled && accessibility.passwordOnlyUsers > 0 && (
            <div className="flex items-start gap-2 rounded-lg bg-amber-500/10 p-2 text-xs text-amber-800 dark:text-amber-200">
              <AlertTriangleIcon className="mt-0.5 size-3.5 shrink-0" />
              <span>
                {t('authentication.warnings.passwordOnlyUsers', {
                  count: accessibility.passwordOnlyUsers,
                })}
              </span>
            </div>
          )}
          <div className="flex items-start gap-2 text-[11px] text-muted-foreground">
            <ShieldAlertIcon className="mt-0.5 size-3.5 shrink-0 text-primary" />
            <span>{t('authentication.context.adminRecoveryNote')}</span>
          </div>
        </div>
      )}
    </div>
  )
}
