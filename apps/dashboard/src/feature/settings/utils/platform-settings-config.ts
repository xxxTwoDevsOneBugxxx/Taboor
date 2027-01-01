import {
  ActivityIcon,
  BellRingIcon,
  Building2Icon,
  FileTextIcon,
  KeyRoundIcon,
  LanguagesIcon,
  MailIcon,
  MegaphoneIcon,
  SettingsIcon,
  ShieldCheckIcon,
  SmartphoneIcon,
  WrenchIcon,
} from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import {
  formatUtcToPlatformDateTimeInput,
  parsePlatformDateTimeInputToUtcIso,
} from '#/lib/platform-format'
import type {
  PlatformSettingItem,
  PlatformSettingsSectionId,
} from '../types/platform-settings.types'

export const VALID_PLATFORM_SETTING_SECTIONS: readonly PlatformSettingsSectionId[] =
  [
    'general',
    'localization',
    'authentication',
    'security',
    'email',
    'notifications',
    'announcements',
    'maintenance',
    'legal',
    'systemHealth',
    'mobileApp',
  ] as const

export function parsePlatformSettingsSectionSearch(
  raw: unknown,
): PlatformSettingsSectionId {
  if (
    typeof raw === 'string' &&
    VALID_PLATFORM_SETTING_SECTIONS.includes(raw as PlatformSettingsSectionId)
  ) {
    return raw as PlatformSettingsSectionId
  }
  return 'general'
}

const ICON_MAP: Record<string, LucideIcon> = {
  Building2: Building2Icon,
  Languages: LanguagesIcon,
  KeyRound: KeyRoundIcon,
  ShieldCheck: ShieldCheckIcon,
  Mail: MailIcon,
  BellRing: BellRingIcon,
  Megaphone: MegaphoneIcon,
  Wrench: WrenchIcon,
  FileText: FileTextIcon,
  Activity: ActivityIcon,
  Smartphone: SmartphoneIcon,
}

export function getPlatformSettingsIcon(iconName: string): LucideIcon {
  return ICON_MAP[iconName] ?? SettingsIcon
}

export function buildDraftFromSettings(
  settings: PlatformSettingItem[],
): Record<string, string> {
  const draft: Record<string, string> = {}
  for (const item of settings) {
    draft[item.key] = item.effectiveValue ?? ''
  }
  return draft
}

export function computeDirtySettings(
  settings: PlatformSettingItem[],
  draft: Record<string, string>,
): Record<string, string | null> {
  const changed: Record<string, string | null> = {}
  for (const item of settings) {
    if (!item.isEditable) continue
    const original = item.effectiveValue ?? ''
    const current = draft[item.key] ?? ''
    if (original !== current) {
      changed[item.key] = current.trim() === '' ? null : current
    }
  }
  return changed
}

export function getSettingsErrorMessage(err: unknown, fallback: string): string {
  const responseData = (
    err as
      | {
          response?: {
            data?: {
              message?: string
              error?: string
              errorCode?: string
              validationErrors?: Record<string, string[]>
            }
          }
        }
      | null
      | undefined
  )?.response?.data

  if (responseData?.validationErrors) {
    for (const messages of Object.values(responseData.validationErrors)) {
      if (Array.isArray(messages) && messages.length > 0 && messages[0]) {
        return messages[0]
      }
    }
  }

  if (responseData?.message && responseData.message.trim().length > 0) {
    if (
      !responseData.message.includes(' ') &&
      responseData.errorCode &&
      responseData.errorCode.includes(' ')
    ) {
      return responseData.errorCode
    }
    return responseData.message
  }

  if (responseData?.errorCode && responseData.errorCode.includes(' ')) {
    return responseData.errorCode
  }

  return err instanceof Error && err.message ? err.message : fallback
}

export function toLocalDateTimeInput(
  utcIso?: string | null,
  timeZone?: string,
): string {
  return formatUtcToPlatformDateTimeInput(utcIso, timeZone)
}

export function fromLocalDateTimeInput(
  localVal?: string | null,
  timeZone?: string,
): string | null {
  return parsePlatformDateTimeInputToUtcIso(localVal, timeZone)
}
