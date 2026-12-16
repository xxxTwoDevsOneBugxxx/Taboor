import { useMemo } from 'react'
import { AlertTriangleIcon, ShieldCheckIcon, WrenchIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsGroup, SettingsRow } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Textarea } from '#/components/ui/textarea'
import { usePublicLocalization } from '../hooks/use-public-localization'
import { PlatformTimeZoneGuardNotice } from './PlatformTimeZoneGuardNotice'
import type { PlatformSettingItem } from '../types/platform-settings.types'
import {
  fromLocalDateTimeInput,
  toLocalDateTimeInput,
} from '../utils/platform-settings-config'

export const MAINTENANCE_SETTING_KEYS = {
  mode: 'maintenance.mode',
  scheduledStartUtc: 'maintenance.scheduledStartUtc',
  scheduledEndUtc: 'maintenance.scheduledEndUtc',
  messageEn: 'maintenance.messageEn',
  messageAr: 'maintenance.messageAr',
  reason: 'maintenance.reason',
  notifyBeforeMinutes: 'maintenance.notifyBeforeMinutes',
} as const

interface MaintenanceSettingsEditorProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  onChange: (key: string, value: string) => void
}

const MODES = [
  'None',
  'FullPublicService',
  'MobileOnly',
  'BusinessDashboardOnly',
  'ReadOnly',
] as const

export function MaintenanceSettingsEditor({
  settings,
  draft,
  errors,
  onChange,
}: MaintenanceSettingsEditorProps) {
  const { t } = useTranslation('platformSettings')
  const byKey = useMemo(
    () => new Map(settings.map((item) => [item.key, item])),
    [settings],
  )

  const modeItem = byKey.get(MAINTENANCE_SETTING_KEYS.mode)
  const startItem = byKey.get(MAINTENANCE_SETTING_KEYS.scheduledStartUtc)
  const endItem = byKey.get(MAINTENANCE_SETTING_KEYS.scheduledEndUtc)
  const msgEnItem = byKey.get(MAINTENANCE_SETTING_KEYS.messageEn)
  const msgArItem = byKey.get(MAINTENANCE_SETTING_KEYS.messageAr)
  const reasonItem = byKey.get(MAINTENANCE_SETTING_KEYS.reason)
  const notifyItem = byKey.get(MAINTENANCE_SETTING_KEYS.notifyBeforeMinutes)

  const currentMode = draft[MAINTENANCE_SETTING_KEYS.mode] || 'None'
  const isNonNormal = currentMode !== 'None'

  const {
    localization,
    isLoaded,
    isFetching: isLocalizationFetching,
    isError: isLocalizationError,
    refetch: refetchLocalization,
  } = usePublicLocalization()
  const activeTimeZone = localization.defaultTimeZone
  const toLocalInput = (utcIso: string | undefined) =>
    !isLoaded ? '' : toLocalDateTimeInput(utcIso, activeTimeZone)

  const fromLocalInput = (localVal: string) =>
    !isLoaded ? '' : (fromLocalDateTimeInput(localVal, activeTimeZone) ?? '')

  return (
    <div className="space-y-5">
      <PlatformTimeZoneGuardNotice
        isError={isLocalizationError}
        isLoaded={isLoaded}
        isRetrying={isLocalizationFetching}
        onRetry={() => void refetchLocalization()}
      />
      <SettingsGroup
        title={t('maintenance.groups.mode.title')}
        description={t('maintenance.groups.mode.description')}
        divided
      >
        <div className="flex items-start gap-2.5 bg-teal-600/5 px-5 py-3 text-xs text-teal-900 dark:text-teal-200">
          <ShieldCheckIcon className="mt-0.5 size-4 shrink-0 text-teal-700 dark:text-teal-300" />
          <span>{t('maintenance.recoveryNotice')}</span>
        </div>

        {isNonNormal && (
          <div
            className="flex items-start gap-2.5 bg-amber-500/10 px-5 py-3 text-xs text-amber-900 dark:text-amber-200"
            role="alert"
          >
            <AlertTriangleIcon className="mt-0.5 size-4 shrink-0" />
            <span>{t(`maintenance.modeWarning.${currentMode}`)}</span>
          </div>
        )}

        {modeItem && (
          <SettingsRow
            icon={WrenchIcon}
            title={modeItem.title}
            description={modeItem.description}
            error={errors[modeItem.key]}
          >
            <div className="flex items-center justify-end gap-2">
              <Badge variant={isNonNormal ? 'destructive' : 'secondary'}>
                {t(`maintenance.modes.${currentMode}`)}
              </Badge>
              <Select
                value={currentMode}
                disabled={!modeItem.isEditable}
                onValueChange={(val) => onChange(modeItem.key, val ?? 'None')}
              >
                <SelectTrigger className="w-[220px]" aria-label={modeItem.title}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {MODES.map((m) => (
                    <SelectItem key={m} value={m}>
                      {t(`maintenance.modes.${m}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          </SettingsRow>
        )}

        {startItem && (
          <SettingsRow
            title={`${startItem.title} (${activeTimeZone})`}
            description={startItem.description}
            error={errors[startItem.key]}
          >
            <Input
              type="datetime-local"
              aria-label={`${startItem.title} (${activeTimeZone})`}
              value={toLocalInput(draft[startItem.key])}
              disabled={!startItem.isEditable || !isLoaded}
              onChange={(e) => {
                if (!isLoaded) return
                onChange(startItem.key, fromLocalInput(e.target.value))
              }}
            />
          </SettingsRow>
        )}

        {endItem && (
          <SettingsRow
            title={`${endItem.title} (${activeTimeZone})`}
            description={endItem.description}
            error={errors[endItem.key]}
          >
            <Input
              type="datetime-local"
              aria-label={`${endItem.title} (${activeTimeZone})`}
              value={toLocalInput(draft[endItem.key])}
              disabled={!endItem.isEditable || !isLoaded}
              onChange={(e) => {
                if (!isLoaded) return
                onChange(endItem.key, fromLocalInput(e.target.value))
              }}
            />
          </SettingsRow>
        )}
      </SettingsGroup>

      <SettingsGroup
        title={t('maintenance.groups.messages.title')}
        description={t('maintenance.groups.messages.description')}
        divided
      >
        {msgEnItem && (
          <SettingsRow
            title={msgEnItem.title}
            description={msgEnItem.description}
            error={errors[msgEnItem.key]}
          >
            <Textarea
              rows={3}
              aria-label={msgEnItem.title}
              value={draft[msgEnItem.key] ?? ''}
              disabled={!msgEnItem.isEditable}
              onChange={(e) => onChange(msgEnItem.key, e.target.value)}
            />
          </SettingsRow>
        )}

        {msgArItem && (
          <SettingsRow
            title={msgArItem.title}
            description={msgArItem.description}
            error={errors[msgArItem.key]}
          >
            <Textarea
              rows={3}
              dir="rtl"
              aria-label={msgArItem.title}
              value={draft[msgArItem.key] ?? ''}
              disabled={!msgArItem.isEditable}
              onChange={(e) => onChange(msgArItem.key, e.target.value)}
            />
          </SettingsRow>
        )}

        {reasonItem && (
          <SettingsRow
            title={reasonItem.title}
            description={reasonItem.description}
            error={errors[reasonItem.key]}
          >
            <Input
              aria-label={reasonItem.title}
              value={draft[reasonItem.key] ?? ''}
              disabled={!reasonItem.isEditable}
              onChange={(e) => onChange(reasonItem.key, e.target.value)}
            />
          </SettingsRow>
        )}

        {notifyItem && (
          <SettingsRow
            title={notifyItem.title}
            description={notifyItem.description}
            error={errors[notifyItem.key]}
          >
            <Input
              type="number"
              min={0}
              max={1440}
              aria-label={notifyItem.title}
              value={draft[notifyItem.key] ?? '0'}
              disabled={!notifyItem.isEditable}
              onChange={(e) => onChange(notifyItem.key, e.target.value)}
            />
          </SettingsRow>
        )}
      </SettingsGroup>
    </div>
  )
}
