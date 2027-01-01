import { useMemo } from 'react'
import { BellOffIcon, InfoIcon, LockIcon, ShieldCheckIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsGroup, SettingsRow } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { cn } from '@/lib/utils'
import type {
  NotificationEventStatus,
  NotificationSettingsStatus,
  PlatformSettingItem,
} from '../types/platform-settings.types'

export const NOTIFICATION_SETTING_KEYS = {
  inAppEnabled: 'notifications.inAppEnabled',
  emailEnabled: 'notifications.emailEnabled',
  eventPoliciesJson: 'notifications.eventPoliciesJson',
} as const

interface EventPolicyOverride {
  inAppEnabled: boolean
  emailEnabled: boolean
}

interface NotificationSettingsEditorProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  status: NotificationSettingsStatus | null
  onChange: (key: string, value: string) => void
}

function parseBool(value: string | undefined, fallback = true): boolean {
  if (value == null) return fallback
  return value.toLowerCase() === 'true'
}

function parseEventPolicies(raw: string | undefined): Record<string, EventPolicyOverride> {
  if (!raw) return {}
  try {
    const parsed = JSON.parse(raw) as Record<string, Partial<EventPolicyOverride> | undefined> | null
    if (!parsed || typeof parsed !== 'object') return {}
    const out: Record<string, EventPolicyOverride> = {}
    for (const [k, v] of Object.entries(parsed)) {
      if (v) {
        out[k] = {
          inAppEnabled: v.inAppEnabled !== false,
          emailEnabled: v.emailEnabled !== false,
        }
      }
    }
    return out
  } catch {
    return {}
  }
}

function SwitchButton({
  checked,
  disabled,
  ariaLabel,
  onToggle,
}: {
  checked: boolean
  disabled?: boolean
  ariaLabel: string
  onToggle: (next: boolean) => void
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={ariaLabel}
      disabled={disabled}
      onClick={() => onToggle(!checked)}
      className={cn(
        'relative inline-flex h-6 w-11 shrink-0 cursor-pointer items-center rounded-full border-2 border-transparent transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50',
        checked ? 'bg-primary' : 'bg-muted-foreground/30',
      )}
    >
      <span
        className={cn(
          'pointer-events-none block size-5 rounded-full bg-background shadow-xs ring-0 transition-transform',
          checked ? 'ltr:translate-x-5 rtl:-translate-x-5' : 'translate-x-0',
        )}
      />
    </button>
  )
}

export function NotificationSettingsEditor({
  settings,
  draft,
  errors,
  status,
  onChange,
}: NotificationSettingsEditorProps) {
  const { t } = useTranslation('platformSettings')

  const byKey = useMemo(
    () => new Map(settings.map((item) => [item.key, item])),
    [settings],
  )

  const inAppItem = byKey.get(NOTIFICATION_SETTING_KEYS.inAppEnabled)
  const emailItem = byKey.get(NOTIFICATION_SETTING_KEYS.emailEnabled)
  const policiesItem = byKey.get(NOTIFICATION_SETTING_KEYS.eventPoliciesJson)

  const globalInApp = parseBool(draft[NOTIFICATION_SETTING_KEYS.inAppEnabled], true)
  const globalEmail = parseBool(draft[NOTIFICATION_SETTING_KEYS.emailEnabled], true)
  const policiesMap = useMemo(
    () => parseEventPolicies(draft[NOTIFICATION_SETTING_KEYS.eventPoliciesJson]),
    [draft],
  )

  const canManage = Boolean(
    inAppItem?.isEditable || emailItem?.isEditable || policiesItem?.isEditable,
  )

  const updateEventPolicy = (
    evt: NotificationEventStatus,
    channel: 'inAppEnabled' | 'emailEnabled',
    next: boolean,
  ) => {
    if (evt.isMandatory) return
    const current = policiesMap[evt.eventType] ?? {
      inAppEnabled: evt.configuredInAppEnabled,
      emailEnabled: evt.configuredEmailEnabled,
    }
    const updated: Record<string, EventPolicyOverride> = {
      ...policiesMap,
      [evt.eventType]: {
        ...current,
        [channel]: next,
      },
    }
    onChange(NOTIFICATION_SETTING_KEYS.eventPoliciesJson, JSON.stringify(updated))
  }

  return (
    <div className="space-y-5">
      {/* Global Optional Channels */}
      <SettingsGroup
        title={t('notifications.groups.channels.title')}
        description={t('notifications.groups.channels.description')}
        divided
      >
        {inAppItem && (
          <SettingsRow
            title={inAppItem.title}
            description={inAppItem.description}
            error={errors[inAppItem.key]}
          >
            <div className="flex items-center justify-end gap-2">
              <Badge variant={globalInApp ? 'default' : 'secondary'}>
                {globalInApp
                  ? t('notifications.status.enabled')
                  : t('notifications.status.disabled')}
              </Badge>
              <SwitchButton
                ariaLabel={inAppItem.title}
                checked={globalInApp}
                disabled={!inAppItem.isEditable}
                onToggle={(checked) =>
                  onChange(inAppItem.key, checked ? 'true' : 'false')
                }
              />
            </div>
          </SettingsRow>
        )}

        {emailItem && (
          <SettingsRow
            title={emailItem.title}
            description={emailItem.description}
            error={errors[emailItem.key]}
          >
            <div className="flex items-center justify-end gap-2">
              {status && !status.smtpConfigured && (
                <Badge variant="outline" className="text-amber-700 dark:text-amber-300">
                  {t('notifications.status.smtpMissing')}
                </Badge>
              )}
              <Badge variant={globalEmail ? 'default' : 'secondary'}>
                {globalEmail
                  ? t('notifications.status.enabled')
                  : t('notifications.status.disabled')}
              </Badge>
              <SwitchButton
                ariaLabel={emailItem.title}
                checked={globalEmail}
                disabled={!emailItem.isEditable}
                onToggle={(checked) =>
                  onChange(emailItem.key, checked ? 'true' : 'false')
                }
              />
            </div>
          </SettingsRow>
        )}

        <SettingsRow
          title={t('notifications.push.title')}
          description={status?.pushStatusReason ?? t('notifications.push.description')}
        >
          <div className="flex items-center justify-end gap-2">
            <Badge variant="outline" className="gap-1">
              <BellOffIcon className="size-3" />
              {t('notifications.push.unavailable')}
            </Badge>
          </div>
        </SettingsRow>
      </SettingsGroup>

      {/* Mandatory Security & Auth Flows Protection */}
      {status && status.mandatoryOperationalFlows.length > 0 && (
        <SettingsGroup
          title={t('notifications.groups.mandatory.title')}
          description={t('notifications.groups.mandatory.description')}
        >
          <div className="space-y-2 px-5 py-4 text-xs">
            <div className="flex items-start gap-2 rounded-lg border border-teal-600/20 bg-teal-600/5 p-3 text-teal-900 dark:text-teal-200">
              <ShieldCheckIcon className="mt-0.5 size-4 shrink-0 text-teal-700 dark:text-teal-300" />
              <div className="space-y-1">
                <p className="font-medium">{t('notifications.mandatoryNotice')}</p>
                <ul className="list-disc space-y-0.5 ps-4 text-muted-foreground">
                  {status.mandatoryOperationalFlows.map((flow) => (
                    <li key={flow}>{flow}</li>
                  ))}
                </ul>
              </div>
            </div>
          </div>
        </SettingsGroup>
      )}

      {/* Event-level Policies */}
      <SettingsGroup
        title={t('notifications.groups.events.title')}
        description={t('notifications.groups.events.description')}
      >
        {errors[NOTIFICATION_SETTING_KEYS.eventPoliciesJson] && (
          <div className="px-5 pt-3 text-xs text-destructive" role="alert">
            {errors[NOTIFICATION_SETTING_KEYS.eventPoliciesJson]}
          </div>
        )}
        <div className="divide-y divide-border/60">
          {(status?.events ?? []).map((evt) => {
            const ov = policiesMap[evt.eventType] as EventPolicyOverride | undefined
            const cfgInApp = evt.isMandatory
              ? true
              : (ov?.inAppEnabled ?? evt.configuredInAppEnabled)
            const cfgEmail = evt.isMandatory
              ? true
              : (ov?.emailEnabled ?? evt.configuredEmailEnabled)

            const effectiveInApp = evt.isMandatory || (globalInApp && cfgInApp)
            const effectiveEmail =
              (evt.isMandatory || (globalEmail && cfgEmail)) &&
              (status?.smtpConfigured ?? true)

            return (
              <div
                key={evt.eventType}
                className="flex flex-col gap-3 px-5 py-3.5 sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="min-w-0 space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-sm font-medium">{evt.title}</span>
                    <Badge variant="outline" className="text-[10px]">
                      {evt.category}
                    </Badge>
                    {evt.isMandatory && (
                      <Badge variant="secondary" className="gap-1 text-[10px]">
                        <LockIcon className="size-2.5" />
                        {t('notifications.status.mandatory')}
                      </Badge>
                    )}
                  </div>
                  <p className="text-xs text-muted-foreground">{evt.description}</p>
                  <div className="flex flex-wrap items-center gap-3 text-[11px] text-muted-foreground">
                    <span>
                      {t('notifications.labels.producer')}: {evt.producer}
                    </span>
                    <span>
                      {t('notifications.labels.audience')}: {evt.audience}
                    </span>
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-4 shrink-0">
                  <div className="flex items-center gap-2">
                    <span className="text-xs text-muted-foreground">
                      {t('notifications.channels.inApp')}
                    </span>
                    <SwitchButton
                      ariaLabel={`${evt.title} - ${t('notifications.channels.inApp')}`}
                      checked={cfgInApp}
                      disabled={evt.isMandatory || !canManage}
                      onToggle={(checked) =>
                        updateEventPolicy(evt, 'inAppEnabled', checked)
                      }
                    />
                    <Badge
                      variant={effectiveInApp ? 'outline' : 'secondary'}
                      className="text-[10px]"
                    >
                      {effectiveInApp
                        ? t('notifications.status.active')
                        : evt.inApp.reasonLabel}
                    </Badge>
                  </div>

                  <div className="flex items-center gap-2">
                    <span className="text-xs text-muted-foreground">
                      {t('notifications.channels.email')}
                    </span>
                    <SwitchButton
                      ariaLabel={`${evt.title} - ${t('notifications.channels.email')}`}
                      checked={cfgEmail}
                      disabled={evt.isMandatory || !canManage}
                      onToggle={(checked) =>
                        updateEventPolicy(evt, 'emailEnabled', checked)
                      }
                    />
                    <Badge
                      variant={effectiveEmail ? 'outline' : 'secondary'}
                      className="text-[10px]"
                    >
                      {effectiveEmail
                        ? t('notifications.status.active')
                        : evt.email.reasonLabel}
                    </Badge>
                  </div>
                </div>
              </div>
            )
          })}
          {!status && (
            <div className="flex items-center gap-2 px-5 py-4 text-xs text-muted-foreground">
              <InfoIcon className="size-4" />
              {t('states.loading')}
            </div>
          )}
        </div>
      </SettingsGroup>
    </div>
  )
}
