import { useMemo } from 'react'
import {
  AlertTriangleIcon,
  Building2Icon,
  ClockIcon,
  InfoIcon,
  KeyRoundIcon,
  MailCheckIcon,
  PhoneOffIcon,
  ShieldAlertIcon,
  ShieldCheckIcon,
  UserPlusIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  SettingsGroup,
  SettingsRow,
  SettingsUnitInput,
} from '#/components/settings'
import { cn } from '@/lib/utils'
import { Badge } from '#/components/ui/badge'
import { usePublicPlatformConfig } from '../hooks/use-platform-settings'
import type {
  AuthenticationProviderStatusItem,
  AuthenticationSettingsStatus,
  PlatformSettingItem,
} from '../types/platform-settings.types'

export const AUTH_SETTING_KEYS = {
  customerRegistrationEnabled: 'authentication.customerRegistrationEnabled',
  businessRegistrationEnabled: 'authentication.businessRegistrationEnabled',
  invitationRegistrationEnabled: 'authentication.invitationRegistrationEnabled',
  emailPasswordEnabled: 'authentication.emailPasswordEnabled',
  googleEnabled: 'authentication.googleEnabled',
  facebookEnabled: 'authentication.facebookEnabled',
  emailVerificationRequired: 'authentication.emailVerificationRequired',
  otpExpiryMinutes: 'authentication.otpExpiryMinutes',
  otpResendCooldownSeconds: 'authentication.otpResendCooldownSeconds',
  otpMaxVerificationAttempts: 'authentication.otpMaxVerificationAttempts',
  otpVerifiedWindowMinutes: 'authentication.otpVerifiedWindowMinutes',
  invitationExpiryHours: 'authentication.invitationExpiryHours',
  passwordResetExpiryMinutes: 'authentication.passwordResetExpiryMinutes',
  emailChangeExpiryHours: 'authentication.emailChangeExpiryHours',
} as const

interface AuthenticationSettingsEditorProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  status?: AuthenticationSettingsStatus | null
  onChange: (key: string, nextValue: string) => void
}

function getBool(draft: Record<string, string>, key: string, fallback = true): boolean {
  const raw = draft[key]
  if (raw === 'true') return true
  if (raw === 'false') return false
  return fallback
}

export function AuthenticationSettingsEditor({
  settings,
  draft,
  errors,
  status,
  onChange,
}: AuthenticationSettingsEditorProps) {
  const { t } = useTranslation('platformSettings')
  const { data: publicConfig } = usePublicPlatformConfig()
  const businessRegistrationAvailable =
    publicConfig?.authentication?.businessRegistrationAvailable ?? false

  const byKey = useMemo(() => {
    const map = new Map<string, PlatformSettingItem>()
    for (const item of settings) {
      map.set(item.key, item)
    }
    return map
  }, [settings])

  const providerByKey = useMemo(() => {
    const map = new Map<string, AuthenticationProviderStatusItem>()
    for (const p of status?.providers ?? []) {
      map.set(p.providerKey, p)
    }
    return map
  }, [status?.providers])

  const renderSwitchRow = (
    key: string,
    icon: React.ComponentType<{ className?: string }>,
    extraContent?: React.ReactNode,
  ) => {
    const item = byKey.get(key)
    if (!item) return null
    const checked = getBool(draft, key, item.defaultValue === 'true')

    return (
      <SettingsRow
        key={key}
        icon={icon}
        htmlFor={key}
        title={item.title}
        description={item.description}
        error={errors[key]}
      >
        <div className="flex flex-col items-start gap-2 sm:items-end">
          <div className="flex items-center gap-2.5">
            <button
              id={key}
              type="button"
              role="switch"
              aria-checked={checked}
              aria-label={item.title}
              disabled={!item.isEditable}
              onClick={() => onChange(key, checked ? 'false' : 'true')}
              className={cn(
                'relative inline-flex h-5 w-9 shrink-0 cursor-pointer items-center rounded-full border-2 border-transparent transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50',
                checked ? 'bg-primary' : 'bg-input',
              )}
            >
              <span
                className={cn(
                  'pointer-events-none block size-4 rounded-full bg-background shadow-sm transition-transform',
                  checked ? 'translate-x-4 rtl:-translate-x-4' : 'translate-x-0',
                )}
              />
            </button>
            <span className="text-xs font-medium text-muted-foreground">
              {checked ? t('boolean.enabled') : t('boolean.disabled')}
            </span>
          </div>
          {extraContent}
        </div>
      </SettingsRow>
    )
  }

  const renderNumberRow = (
    key: string,
    unit: string,
    icon: React.ComponentType<{ className?: string }>,
  ) => {
    const item = byKey.get(key)
    if (!item) return null

    return (
      <SettingsRow
        key={key}
        icon={icon}
        htmlFor={key}
        title={item.title}
        description={item.description}
        required={item.constraints.required}
        error={errors[key]}
      >
        <SettingsUnitInput
          id={key}
          value={Number(
            key in draft ? draft[key] : (item.defaultValue ?? 0),
          )}
          onChange={(val) => onChange(key, val)}
          unit={unit}
          min={item.constraints.minValue ?? undefined}
          max={item.constraints.maxValue ?? undefined}
          disabled={!item.isEditable}
          invalid={Boolean(errors[key])}
        />
      </SettingsRow>
    )
  }

  const renderProviderBadges = (
    providerKey: string,
    draftEnabled: boolean,
  ) => {
    const info = providerByKey.get(providerKey)
    if (!info) return null

    const anyConfigured = info.isWebConfigured || info.isMobileConfigured
    const effective = !info.isSupported
      ? 'NotSupported'
      : !draftEnabled
        ? 'Disabled'
        : !anyConfigured
          ? 'NotConfigured'
          : 'Available'

    const badgeVariant =
      effective === 'Available'
        ? 'default'
        : effective === 'Disabled'
          ? 'secondary'
          : 'outline'

    return (
      <div className="flex flex-wrap items-center justify-end gap-1.5">
        <Badge variant={badgeVariant} className="text-[11px]">
          {t(`authentication.providerStatus.${effective}`)}
        </Badge>
        {info.isSupported && (
          <span className="text-[11px] text-muted-foreground">
            {t('authentication.providerConfigLabel', {
              web: info.isWebConfigured
                ? t('authentication.configuredYes')
                : t('authentication.configuredNo'),
              mobile: info.isMobileConfigured
                ? t('authentication.configuredYes')
                : t('authentication.configuredNo'),
            })}
          </span>
        )}
      </div>
    )
  }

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

  const accessibility = status?.accessibility
  const showPasswordImpactWarning =
    !emailPasswordEnabled &&
    accessibility &&
    accessibility.passwordOnlyUsers > 0

  return (
    <div className="space-y-5">
      {/* A. Registration */}
      <SettingsGroup
        title={t('authentication.groups.registration.title')}
        description={t('authentication.groups.registration.description')}
        divided
      >
        {renderSwitchRow(
          AUTH_SETTING_KEYS.customerRegistrationEnabled,
          UserPlusIcon,
        )}
        {renderSwitchRow(
          AUTH_SETTING_KEYS.businessRegistrationEnabled,
          Building2Icon,
          !businessRegistrationAvailable ? (
            <Badge variant="outline" className="text-[11px]">
              {t('authentication.businessRegistrationReserved')}
            </Badge>
          ) : undefined,
        )}
        {renderSwitchRow(
          AUTH_SETTING_KEYS.invitationRegistrationEnabled,
          MailCheckIcon,
        )}
      </SettingsGroup>

      {/* B. Authentication Methods */}
      <SettingsGroup
        title={t('authentication.groups.methods.title')}
        description={t('authentication.groups.methods.description')}
        divided
      >
        {showPasswordImpactWarning && (
          <div
            className="flex items-start gap-2.5 bg-amber-500/10 px-5 py-3 text-xs text-amber-900 dark:text-amber-200"
            role="alert"
          >
            <AlertTriangleIcon className="mt-0.5 size-4 shrink-0 text-amber-600" />
            <span>
              {t('authentication.warnings.passwordOnlyUsers', {
                count: accessibility.passwordOnlyUsers,
              })}
            </span>
          </div>
        )}

        {renderSwitchRow(
          AUTH_SETTING_KEYS.emailPasswordEnabled,
          KeyRoundIcon,
          renderProviderBadges('emailPassword', emailPasswordEnabled),
        )}
        {renderSwitchRow(
          AUTH_SETTING_KEYS.googleEnabled,
          ShieldCheckIcon,
          renderProviderBadges('google', googleEnabled),
        )}
        {renderSwitchRow(
          AUTH_SETTING_KEYS.facebookEnabled,
          ShieldCheckIcon,
          renderProviderBadges('facebook', facebookEnabled),
        )}

        <SettingsRow
          icon={ShieldAlertIcon}
          title={t('authentication.apple.title')}
          description={t('authentication.apple.description')}
        >
          <Badge variant="outline" className="text-[11px]">
            {t('authentication.providerStatus.NotSupported')}
          </Badge>
        </SettingsRow>
      </SettingsGroup>

      {/* C. Account Verification */}
      <SettingsGroup
        title={t('authentication.groups.verification.title')}
        description={t('authentication.groups.verification.description')}
        divided
      >
        {renderSwitchRow(
          AUTH_SETTING_KEYS.emailVerificationRequired,
          MailCheckIcon,
        )}

        <SettingsRow
          icon={PhoneOffIcon}
          title={t('authentication.phoneVerification.title')}
          description={t('authentication.phoneVerification.description')}
        >
          <Badge variant="outline" className="text-[11px]">
            {t('authentication.providerStatus.NotSupported')}
          </Badge>
        </SettingsRow>
      </SettingsGroup>

      {/* D. OTP Configuration */}
      <SettingsGroup
        title={t('authentication.groups.otp.title')}
        description={t('authentication.groups.otp.description')}
        divided
      >
        <div className="flex items-start gap-2.5 bg-primary/5 px-5 py-3 text-xs text-muted-foreground">
          <InfoIcon className="mt-0.5 size-4 shrink-0 text-primary" />
          <span>{t('authentication.otpRecommendationNote')}</span>
        </div>

        {renderNumberRow(
          AUTH_SETTING_KEYS.otpExpiryMinutes,
          t('authentication.units.minutes'),
          ClockIcon,
        )}
        {renderNumberRow(
          AUTH_SETTING_KEYS.otpResendCooldownSeconds,
          t('authentication.units.seconds'),
          ClockIcon,
        )}
        {renderNumberRow(
          AUTH_SETTING_KEYS.otpMaxVerificationAttempts,
          t('authentication.units.attempts'),
          ShieldCheckIcon,
        )}
        {renderNumberRow(
          AUTH_SETTING_KEYS.otpVerifiedWindowMinutes,
          t('authentication.units.minutes'),
          ClockIcon,
        )}
      </SettingsGroup>

      {/* E. Invitations & Recovery */}
      <SettingsGroup
        title={t('authentication.groups.recovery.title')}
        description={t('authentication.groups.recovery.description')}
        divided
      >
        {renderNumberRow(
          AUTH_SETTING_KEYS.invitationExpiryHours,
          t('authentication.units.hours'),
          ClockIcon,
        )}
        {renderNumberRow(
          AUTH_SETTING_KEYS.passwordResetExpiryMinutes,
          t('authentication.units.minutes'),
          ClockIcon,
        )}
        {renderNumberRow(
          AUTH_SETTING_KEYS.emailChangeExpiryHours,
          t('authentication.units.hours'),
          ClockIcon,
        )}
      </SettingsGroup>
    </div>
  )
}
