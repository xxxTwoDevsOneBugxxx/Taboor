import { useMemo } from 'react'
import {
  BellRingIcon,
  ClockIcon,
  HistoryIcon,
  KeyRoundIcon,
  LockIcon,
  MonitorSmartphoneIcon,
  ShieldAlertIcon,
  ShieldCheckIcon,
  TimerIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  SettingsGroup,
  SettingsRow,
  SettingsUnitInput,
} from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { cn } from '@/lib/utils'
import type { PlatformSettingItem } from '../types/platform-settings.types'

export const SECURITY_SETTING_KEYS = {
  passwordMinLength: 'security.passwordMinLength',
  passwordMaxLength: 'security.passwordMaxLength',
  passwordRequireUppercase: 'security.passwordRequireUppercase',
  passwordRequireLowercase: 'security.passwordRequireLowercase',
  passwordRequireDigit: 'security.passwordRequireDigit',
  passwordRequireNonAlphanumeric: 'security.passwordRequireNonAlphanumeric',
  passwordRejectCommonPasswords: 'security.passwordRejectCommonPasswords',
  passwordHistoryCount: 'security.passwordHistoryCount',
  accountLockoutEnabled: 'security.accountLockoutEnabled',
  maxFailedLoginAttempts: 'security.maxFailedLoginAttempts',
  accountLockoutMinutes: 'security.accountLockoutMinutes',
  accessTokenExpiryMinutes: 'security.accessTokenExpiryMinutes',
  refreshTokenExpiryDays: 'security.refreshTokenExpiryDays',
  rememberMeExpiryDays: 'security.rememberMeExpiryDays',
  maxConcurrentSessions: 'security.maxConcurrentSessions',
  notifyNewSession: 'security.notifyNewSession',
  notifyPasswordChanged: 'security.notifyPasswordChanged',
  notifyAccountLockout: 'security.notifyAccountLockout',
  notifySessionRevoked: 'security.notifySessionRevoked',
} as const

interface SecuritySettingsEditorProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  onChange: (key: string, nextValue: string) => void
}

function getBool(
  draft: Record<string, string>,
  key: string,
  fallback = false,
): boolean {
  const raw = draft[key]
  if (raw === 'true') return true
  if (raw === 'false') return false
  return fallback
}

export function SecuritySettingsEditor({
  settings,
  draft,
  errors,
  onChange,
}: SecuritySettingsEditorProps) {
  const { t } = useTranslation('platformSettings')

  const byKey = useMemo(() => {
    const map = new Map<string, PlatformSettingItem>()
    for (const item of settings) {
      map.set(item.key, item)
    }
    return map
  }, [settings])

  const lockoutEnabled = getBool(
    draft,
    SECURITY_SETTING_KEYS.accountLockoutEnabled,
    true,
  )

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
        error={errors[key] ?? null}
      >
        <div className="flex flex-col items-end gap-1.5">
          <div className="flex items-center gap-2.5">
            {extraContent}
            <button
              id={key}
              type="button"
              role="switch"
              aria-checked={checked}
              aria-label={item.title}
              disabled={!item.isEditable}
              onClick={() => onChange(key, checked ? 'false' : 'true')}
              className={cn(
                'relative inline-flex h-6 w-11 shrink-0 cursor-pointer items-center rounded-full border-2 border-transparent transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50',
                checked ? 'bg-primary' : 'bg-muted-foreground/30',
              )}
            >
              <span
                className={cn(
                  'pointer-events-none block size-5 rounded-full bg-background shadow-xs ring-0 transition-transform',
                  checked
                    ? 'ltr:translate-x-5 rtl:-translate-x-5'
                    : 'translate-x-0',
                )}
              />
            </button>
          </div>
          {item.isOverridden && (
            <Badge variant="outline" className="h-5 px-1.5 text-[11px]">
              {t('badges.overridden')}
            </Badge>
          )}
        </div>
      </SettingsRow>
    )
  }

  const renderNumberRow = (
    key: string,
    icon: React.ComponentType<{ className?: string }>,
    unit: string,
    allowBlank = false,
    disabledOverride = false,
  ) => {
    const item = byKey.get(key)
    if (!item) return null

    const rawVal = draft[key] ?? ''
    const isBlank = rawVal.trim() === ''
    const numVal = isBlank ? 0 : Number(rawVal)

    return (
      <SettingsRow
        key={key}
        icon={icon}
        htmlFor={key}
        title={item.title}
        description={item.description}
        required={item.constraints.required}
        error={errors[key] ?? null}
      >
        <div className="flex flex-col items-end gap-1.5">
          {allowBlank ? (
            <div className="flex items-center gap-2">
              <input
                id={key}
                type="number"
                dir="ltr"
                min={item.constraints.minValue ?? undefined}
                max={item.constraints.maxValue ?? undefined}
                value={rawVal}
                disabled={!item.isEditable || disabledOverride}
                placeholder={t('security.unlimitedPlaceholder')}
                onChange={(e) => onChange(key, e.target.value)}
                aria-label={item.title}
                className={cn(
                  'flex h-9 w-36 rounded-md border border-input bg-background px-3 py-1 text-sm tabular-nums shadow-xs transition-colors placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50',
                  errors[key] && 'border-destructive',
                )}
              />
              <span className="text-xs text-muted-foreground">{unit}</span>
            </div>
          ) : (
            <SettingsUnitInput
              id={key}
              value={Number.isNaN(numVal) ? 0 : numVal}
              onChange={(next) => onChange(key, next)}
              unit={unit}
              min={item.constraints.minValue ?? undefined}
              max={item.constraints.maxValue ?? undefined}
              disabled={!item.isEditable || disabledOverride}
              invalid={Boolean(errors[key])}
              ariaLabel={item.title}
            />
          )}
          <div className="flex items-center gap-2 text-xs text-muted-foreground">
            {item.isOverridden && (
              <Badge variant="outline" className="h-5 px-1.5 text-[11px]">
                {t('badges.overridden')}
              </Badge>
            )}
            <span>
              {t('meta.defaultValue', {
                value:
                  item.defaultValue ?? t('security.unlimitedPlaceholder'),
              })}
            </span>
          </div>
        </div>
      </SettingsRow>
    )
  }

  return (
    <div className="space-y-5">
      {/* A. Password Policy */}
      <SettingsGroup
        title={t('security.groups.passwordPolicy.title')}
        description={t('security.groups.passwordPolicy.description')}
        divided
      >
        {renderNumberRow(
          SECURITY_SETTING_KEYS.passwordMinLength,
          KeyRoundIcon,
          t('security.units.characters'),
        )}
        {renderNumberRow(
          SECURITY_SETTING_KEYS.passwordMaxLength,
          KeyRoundIcon,
          t('security.units.characters'),
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.passwordRequireUppercase,
          ShieldCheckIcon,
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.passwordRequireLowercase,
          ShieldCheckIcon,
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.passwordRequireDigit,
          ShieldCheckIcon,
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.passwordRequireNonAlphanumeric,
          ShieldCheckIcon,
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.passwordRejectCommonPasswords,
          ShieldAlertIcon,
        )}
        {renderNumberRow(
          SECURITY_SETTING_KEYS.passwordHistoryCount,
          HistoryIcon,
          t('security.units.passwords'),
        )}
      </SettingsGroup>

      {/* B. Account Lockout */}
      <SettingsGroup
        title={t('security.groups.lockout.title')}
        description={t('security.groups.lockout.description')}
        divided
      >
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.accountLockoutEnabled,
          LockIcon,
        )}
        {renderNumberRow(
          SECURITY_SETTING_KEYS.maxFailedLoginAttempts,
          ShieldAlertIcon,
          t('security.units.attempts'),
          false,
          !lockoutEnabled,
        )}
        {renderNumberRow(
          SECURITY_SETTING_KEYS.accountLockoutMinutes,
          ClockIcon,
          t('authentication.units.minutes'),
          false,
          !lockoutEnabled,
        )}
      </SettingsGroup>

      {/* C. Token Configuration */}
      <SettingsGroup
        title={t('security.groups.tokens.title')}
        description={t('security.groups.tokens.description')}
        divided
      >
        {renderNumberRow(
          SECURITY_SETTING_KEYS.accessTokenExpiryMinutes,
          TimerIcon,
          t('authentication.units.minutes'),
        )}
        {renderNumberRow(
          SECURITY_SETTING_KEYS.refreshTokenExpiryDays,
          ClockIcon,
          t('security.units.days'),
        )}
        {renderNumberRow(
          SECURITY_SETTING_KEYS.rememberMeExpiryDays,
          ClockIcon,
          t('security.units.days'),
        )}
      </SettingsGroup>

      {/* D. Session Management */}
      <SettingsGroup
        title={t('security.groups.sessions.title')}
        description={t('security.groups.sessions.description')}
        divided
      >
        {renderNumberRow(
          SECURITY_SETTING_KEYS.maxConcurrentSessions,
          MonitorSmartphoneIcon,
          t('security.units.sessions'),
          true,
        )}
        <SettingsRow
          icon={LockIcon}
          title={t('security.mandatoryRevocation.title')}
          description={t('security.mandatoryRevocation.description')}
        >
          <Badge variant="secondary" className="text-[11px]">
            {t('security.mandatoryRevocation.badge')}
          </Badge>
        </SettingsRow>
      </SettingsGroup>

      {/* E. Security Notifications */}
      <SettingsGroup
        title={t('security.groups.notifications.title')}
        description={t('security.groups.notifications.description')}
        divided
      >
        {renderSwitchRow(SECURITY_SETTING_KEYS.notifyNewSession, BellRingIcon)}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.notifyPasswordChanged,
          BellRingIcon,
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.notifyAccountLockout,
          BellRingIcon,
        )}
        {renderSwitchRow(
          SECURITY_SETTING_KEYS.notifySessionRevoked,
          BellRingIcon,
        )}
      </SettingsGroup>
    </div>
  )
}
