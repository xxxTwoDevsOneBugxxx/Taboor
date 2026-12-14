import type { SupportSettingsDto, TicketPriority } from '../../types/support-types'

export type SupportSettingsSectionId =
  | 'general'
  | 'sla'
  | 'working-hours'
  | 'teams'
  | 'agents'
  | 'categories'
  | 'assignment'
  | 'canned-responses'
  | 'notifications'
  | 'attachments'
  | 'temp-access'
  | 'feedback'
  | 'abuse'

export const ALL_SUPPORT_SETTINGS_SECTIONS: readonly SupportSettingsSectionId[] = [
  'general',
  'sla',
  'working-hours',
  'teams',
  'agents',
  'categories',
  'assignment',
  'canned-responses',
  'notifications',
  'attachments',
  'temp-access',
  'feedback',
  'abuse',
]

export const CONFIGURATION_SECTION_IDS = new Set<SupportSettingsSectionId>([
  'general',
  'sla',
  'working-hours',
  'assignment',
  'notifications',
  'attachments',
  'temp-access',
  'feedback',
  'abuse',
])

export type DayKey =
  | 'sunday'
  | 'monday'
  | 'tuesday'
  | 'wednesday'
  | 'thursday'
  | 'friday'
  | 'saturday'

export const DAY_KEYS: readonly DayKey[] = [
  'sunday',
  'monday',
  'tuesday',
  'wednesday',
  'thursday',
  'friday',
  'saturday',
]

export interface DayWorkingHours {
  isWorkingDay: boolean
  start: string
  end: string
}

export type WeeklyWorkingHours = Record<DayKey, DayWorkingHours>

export const DEFAULT_WEEKLY_WORKING_HOURS: WeeklyWorkingHours = {
  sunday: { isWorkingDay: true, start: '09:00', end: '17:00' },
  monday: { isWorkingDay: true, start: '09:00', end: '17:00' },
  tuesday: { isWorkingDay: true, start: '09:00', end: '17:00' },
  wednesday: { isWorkingDay: true, start: '09:00', end: '17:00' },
  thursday: { isWorkingDay: true, start: '09:00', end: '17:00' },
  friday: { isWorkingDay: false, start: '09:00', end: '17:00' },
  saturday: { isWorkingDay: false, start: '09:00', end: '17:00' },
}

export interface SlaTargetEntry {
  firstResponseMinutes: number
  resolutionMinutes: number
}

export type SlaTargetsMap = Record<TicketPriority, SlaTargetEntry>

export const PRIORITY_ORDER: readonly TicketPriority[] = [
  'Low',
  'Medium',
  'High',
  'Urgent',
]

export const DEFAULT_SLA_TARGETS: SlaTargetsMap = {
  Low: { firstResponseMinutes: 240, resolutionMinutes: 2880 },
  Medium: { firstResponseMinutes: 120, resolutionMinutes: 1440 },
  High: { firstResponseMinutes: 60, resolutionMinutes: 480 },
  Urgent: { firstResponseMinutes: 15, resolutionMinutes: 120 },
}

export function parseWorkingHoursJson(
  raw: string | null | undefined,
): WeeklyWorkingHours {
  const result: WeeklyWorkingHours = {
    sunday: { ...DEFAULT_WEEKLY_WORKING_HOURS.sunday },
    monday: { ...DEFAULT_WEEKLY_WORKING_HOURS.monday },
    tuesday: { ...DEFAULT_WEEKLY_WORKING_HOURS.tuesday },
    wednesday: { ...DEFAULT_WEEKLY_WORKING_HOURS.wednesday },
    thursday: { ...DEFAULT_WEEKLY_WORKING_HOURS.thursday },
    friday: { ...DEFAULT_WEEKLY_WORKING_HOURS.friday },
    saturday: { ...DEFAULT_WEEKLY_WORKING_HOURS.saturday },
  }
  if (!raw) return result
  try {
    const parsed = JSON.parse(raw) as Record<
      string,
      Partial<DayWorkingHours> | undefined
    >
    for (const day of DAY_KEYS) {
      const entry = parsed[day]
      if (entry && typeof entry === 'object') {
        result[day] = {
          isWorkingDay:
            typeof entry.isWorkingDay === 'boolean'
              ? entry.isWorkingDay
              : result[day].isWorkingDay,
          start:
            typeof entry.start === 'string' && entry.start.trim()
              ? entry.start
              : result[day].start,
          end:
            typeof entry.end === 'string' && entry.end.trim()
              ? entry.end
              : result[day].end,
        }
      }
    }
  } catch {
    // Fallback to defaults if malformed JSON
  }
  return result
}

export function parseHolidaysJson(raw: string | null | undefined): string[] {
  if (!raw) return []
  try {
    const parsed = JSON.parse(raw) as unknown
    if (!Array.isArray(parsed)) return []
    return parsed
      .filter((item): item is string => typeof item === 'string')
      .map((item) => item.trim())
      .filter(Boolean)
  } catch {
    return []
  }
}

export function parseSlaTargetsJson(
  raw: string | null | undefined,
): SlaTargetsMap {
  const result: SlaTargetsMap = {
    Low: { ...DEFAULT_SLA_TARGETS.Low },
    Medium: { ...DEFAULT_SLA_TARGETS.Medium },
    High: { ...DEFAULT_SLA_TARGETS.High },
    Urgent: { ...DEFAULT_SLA_TARGETS.Urgent },
  }
  if (!raw) return result
  try {
    const parsed = JSON.parse(raw) as Record<
      string,
      Partial<SlaTargetEntry> | undefined
    >
    for (const priority of PRIORITY_ORDER) {
      const entry = parsed[priority]
      if (entry && typeof entry === 'object') {
        result[priority] = {
          firstResponseMinutes:
            typeof entry.firstResponseMinutes === 'number' &&
            Number.isFinite(entry.firstResponseMinutes)
              ? entry.firstResponseMinutes
              : result[priority].firstResponseMinutes,
          resolutionMinutes:
            typeof entry.resolutionMinutes === 'number' &&
            Number.isFinite(entry.resolutionMinutes)
              ? entry.resolutionMinutes
              : result[priority].resolutionMinutes,
        }
      }
    }
  } catch {
    // Fallback to defaults if malformed JSON
  }
  return result
}

export const COMMON_TIMEZONES: readonly string[] = [
  'Africa/Cairo',
  'Asia/Riyadh',
  'Asia/Dubai',
  'Asia/Kuwait',
  'Asia/Qatar',
  'Asia/Amman',
  'Europe/London',
  'UTC',
]

export function pickSectionSettingsFields(
  sectionId: SupportSettingsSectionId,
  base: SupportSettingsDto,
  draft: SupportSettingsDto,
): SupportSettingsDto {
  switch (sectionId) {
    case 'general':
      return {
        ...base,
        autoCloseResolvedHours: draft.autoCloseResolvedHours,
        archiveAfterClosedDays: draft.archiveAfterClosedDays,
        attachmentRetentionDays: draft.attachmentRetentionDays,
      }
    case 'sla':
      return {
        ...base,
        slaTargetsJson: draft.slaTargetsJson,
        slaWarningThresholdPercent: draft.slaWarningThresholdPercent,
      }
    case 'working-hours':
      return {
        ...base,
        timezoneId: draft.timezoneId,
        workingHoursJson: draft.workingHoursJson,
        holidaysJson: draft.holidaysJson,
      }
    case 'assignment':
      return {
        ...base,
        autoAssignmentEnabled: draft.autoAssignmentEnabled,
        autoEscalationEnabled: draft.autoEscalationEnabled,
      }
    case 'notifications':
      return {
        ...base,
        inAppNotificationsEnabled: draft.inAppNotificationsEnabled,
        emailNotificationsEnabled: draft.emailNotificationsEnabled,
        suppressEmailWhenViewing: draft.suppressEmailWhenViewing,
      }
    case 'attachments':
      return {
        ...base,
        maxImageMb: draft.maxImageMb,
        maxDocumentMb: draft.maxDocumentMb,
        maxVideoMb: draft.maxVideoMb,
        maxAudioMb: draft.maxAudioMb,
        maxAttachmentsPerMessage: draft.maxAttachmentsPerMessage,
      }
    case 'temp-access':
      return {
        ...base,
        maxTempAccessHours: draft.maxTempAccessHours,
      }
    case 'feedback':
      return {
        ...base,
        csatEnabled: draft.csatEnabled,
        csatWindowDays: draft.csatWindowDays,
      }
    case 'abuse':
      return {
        ...base,
        maxNewTicketsPerDay: draft.maxNewTicketsPerDay,
        maxSimultaneousActiveTickets: draft.maxSimultaneousActiveTickets,
        maxMessagesPerMinute: draft.maxMessagesPerMinute,
        maxMessageLength: draft.maxMessageLength,
        maxSubjectLength: draft.maxSubjectLength,
      }
    default:
      return base
  }
}
