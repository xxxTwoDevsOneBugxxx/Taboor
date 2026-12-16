import type { PublicPlatformLocalization } from '#/feature/settings/types/platform-settings.types'

export type PlatformLocalizationFormattingConfig = Pick<
  PublicPlatformLocalization,
  | 'defaultLanguage'
  | 'enabledLanguages'
  | 'defaultCountry'
  | 'defaultTimeZone'
  | 'defaultCurrency'
  | 'dateFormat'
  | 'timeFormat'
  | 'firstDayOfWeek'
  | 'numeralSystem'
>

export const DEFAULT_PLATFORM_LOCALIZATION: PlatformLocalizationFormattingConfig =
  {
    defaultLanguage: 'en',
    enabledLanguages: ['ar', 'en'],
    defaultCountry: 'EG',
    defaultTimeZone: 'Africa/Cairo',
    defaultCurrency: 'EGP',
    dateFormat: 'DD/MM/YYYY',
    timeFormat: '12h',
    firstDayOfWeek: 'Saturday',
    numeralSystem: 'Western',
  }

let activeLocalization: PlatformLocalizationFormattingConfig =
  DEFAULT_PLATFORM_LOCALIZATION

export function setActivePlatformLocalization(
  config: PlatformLocalizationFormattingConfig | null | undefined,
) {
  activeLocalization = config
    ? {
        ...DEFAULT_PLATFORM_LOCALIZATION,
        ...config,
      }
    : DEFAULT_PLATFORM_LOCALIZATION
}

export function getActivePlatformLocalization(): PlatformLocalizationFormattingConfig {
  return activeLocalization
}

const CANONICAL_WEEK_DAYS = [
  'Saturday',
  'Sunday',
  'Monday',
  'Tuesday',
  'Wednesday',
  'Thursday',
  'Friday',
] as const

export type PlatformWeekDay = (typeof CANONICAL_WEEK_DAYS)[number]

export function getOrderedWeekDays(
  firstDayOfWeek?: string | null,
): PlatformWeekDay[] {
  const target = (firstDayOfWeek ?? activeLocalization.firstDayOfWeek).trim()
  const idx = CANONICAL_WEEK_DAYS.findIndex(
    (d) => d.toLowerCase() === target.toLowerCase(),
  )
  const start = idx >= 0 ? idx : 0
  return [
    ...CANONICAL_WEEK_DAYS.slice(start),
    ...CANONICAL_WEEK_DAYS.slice(0, start),
  ]
}

const HAS_TIMEZONE_SUFFIX = /(?:Z|[+-]\d{2}:\d{2})$/i

export function parsePlatformUtcDate(value: string | Date): Date {
  if (value instanceof Date) return value
  const trimmed = value.trim()
  const normalized =
    trimmed.includes('T') && !HAS_TIMEZONE_SUFFIX.test(trimmed)
      ? `${trimmed}Z`
      : trimmed
  return new Date(normalized)
}

export function buildPlatformIntlLocale(
  language: string,
  numeralSystem: string = activeLocalization.numeralSystem,
): string {
  const isAr = language.toLowerCase().startsWith('ar')
  const nu = numeralSystem === 'ArabicIndic' ? 'arab' : 'latn'
  return isAr ? `ar-EG-u-ca-gregory-nu-${nu}` : `en-US-u-ca-gregory-nu-${nu}`
}

function resolveSafeTimeZone(timeZone: string | undefined): string {
  const candidate = timeZone?.trim() || activeLocalization.defaultTimeZone
  try {
    new Intl.DateTimeFormat('en-US', { timeZone: candidate }).format(new Date())
    return candidate
  } catch {
    return 'UTC'
  }
}

function getDateParts(
  date: Date,
  locale: string,
  timeZone: string,
  monthStyle: '2-digit' | 'short',
) {
  const formatter = new Intl.DateTimeFormat(locale, {
    calendar: 'gregory',
    timeZone,
    year: 'numeric',
    month: monthStyle,
    day: '2-digit',
  })
  const parts = formatter.formatToParts(date)
  const map: Record<string, string | undefined> = {}
  for (const part of parts) {
    if (part.type !== 'literal') {
      map[part.type] = part.value
    }
  }
  return {
    day: map.day ?? '',
    month: map.month ?? '',
    year: map.year ?? '',
  }
}

export function formatPlatformDate(
  value: string | Date,
  language: string,
  config: PlatformLocalizationFormattingConfig = activeLocalization,
): string {
  const date = parsePlatformUtcDate(value)
  if (Number.isNaN(date.getTime())) return '—'

  const locale = buildPlatformIntlLocale(language, config.numeralSystem)
  const timeZone = resolveSafeTimeZone(config.defaultTimeZone)
  const format = config.dateFormat || 'DD/MM/YYYY'

  if (format === 'DD MMM YYYY') {
    const { day, month, year } = getDateParts(date, locale, timeZone, 'short')
    return `${day} ${month} ${year}`.trim()
  }

  const { day, month, year } = getDateParts(date, locale, timeZone, '2-digit')
  if (format === 'MM/DD/YYYY') {
    return `${month}/${day}/${year}`
  }
  if (format === 'YYYY-MM-DD') {
    return `${year}-${month}-${day}`
  }
  return `${day}/${month}/${year}`
}

export function formatPlatformTime(
  value: string | Date,
  language: string,
  config: PlatformLocalizationFormattingConfig = activeLocalization,
  includeSeconds = false,
): string {
  const date = parsePlatformUtcDate(value)
  if (Number.isNaN(date.getTime())) return '—'

  const locale = buildPlatformIntlLocale(language, config.numeralSystem)
  const timeZone = resolveSafeTimeZone(config.defaultTimeZone)
  const hour12 = config.timeFormat !== '24h'

  return new Intl.DateTimeFormat(locale, {
    calendar: 'gregory',
    timeZone,
    hour: '2-digit',
    minute: '2-digit',
    ...(includeSeconds ? { second: '2-digit' } : {}),
    hour12,
  }).format(date)
}

export function formatPlatformDateTime(
  value: string | Date,
  language: string,
  config: PlatformLocalizationFormattingConfig = activeLocalization,
  includeSeconds = false,
): string {
  const d = formatPlatformDate(value, language, config)
  if (d === '—') return '—'
  const t = formatPlatformTime(value, language, config, includeSeconds)
  return `${d} ${t}`
}

export function formatPlatformNumber(
  amount: number,
  language: string,
  config: PlatformLocalizationFormattingConfig = activeLocalization,
  options?: Intl.NumberFormatOptions,
): string {
  const locale = buildPlatformIntlLocale(language, config.numeralSystem)
  return new Intl.NumberFormat(locale, options).format(amount)
}

export function formatPlatformPercent(
  amount: number,
  language: string,
  config: PlatformLocalizationFormattingConfig = activeLocalization,
  decimals = 1,
): string {
  const formatted = formatPlatformNumber(amount, language, config, {
    minimumFractionDigits: decimals,
    maximumFractionDigits: decimals,
  })
  return `${formatted}%`
}

export function formatPlatformCurrency(
  amount: number,
  language: string,
  config: PlatformLocalizationFormattingConfig = activeLocalization,
  currencyOverride?: string,
): string {
  const formattedNumber = formatPlatformNumber(amount, language, config, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })
  const currency = (currencyOverride || config.defaultCurrency || 'EGP')
    .trim()
    .toUpperCase()
  const isAr = language.toLowerCase().startsWith('ar')
  if (currency === 'EGP') {
    return isAr ? `${formattedNumber} ج.م.` : `EGP ${formattedNumber}`
  }
  return isAr ? `${formattedNumber} ${currency}` : `${currency} ${formattedNumber}`
}

interface WallClockParts {
  year: number
  month: number
  day: number
  hour: number
  minute: number
  second: number
}

function getWallClockPartsInTimeZone(
  date: Date,
  timeZone: string,
): WallClockParts {
  const formatter = new Intl.DateTimeFormat('en-CA', {
    timeZone,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  })
  const parts = formatter.formatToParts(date)
  const get = (type: Intl.DateTimeFormatPartTypes) =>
    Number(parts.find((p) => p.type === type)?.value ?? '0')
  const rawHour = get('hour')
  return {
    year: get('year'),
    month: get('month'),
    day: get('day'),
    hour: rawHour === 24 ? 0 : rawHour,
    minute: get('minute'),
    second: get('second'),
  }
}

export function formatUtcToPlatformDateTimeInput(
  utcIso?: string | null,
  timeZone?: string,
): string {
  if (!utcIso) return ''
  const d = parsePlatformUtcDate(utcIso)
  if (Number.isNaN(d.getTime())) return ''
  const tz = resolveSafeTimeZone(timeZone)
  const p = getWallClockPartsInTimeZone(d, tz)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${p.year}-${pad(p.month)}-${pad(p.day)}T${pad(p.hour)}:${pad(p.minute)}`
}

const DATE_TIME_LOCAL_REGEX = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})$/

export function parsePlatformDateTimeInputToUtcIso(
  localVal?: string | null,
  timeZone?: string,
): string | null {
  if (!localVal) return null
  const match = DATE_TIME_LOCAL_REGEX.exec(localVal.trim())
  if (!match) return null

  const year = Number(match[1])
  const month = Number(match[2])
  const day = Number(match[3])
  const hour = Number(match[4])
  const minute = Number(match[5])
  if (month < 1 || month > 12 || day < 1 || day > 31 || hour > 23 || minute > 59) {
    return null
  }

  const tz = resolveSafeTimeZone(timeZone)
  const targetWallMs = Date.UTC(year, month - 1, day, hour, minute, 0, 0)
  let guessUtc = targetWallMs

  for (let i = 0; i < 3; i++) {
    const obs = getWallClockPartsInTimeZone(new Date(guessUtc), tz)
    const obsMs = Date.UTC(
      obs.year,
      obs.month - 1,
      obs.day,
      obs.hour,
      obs.minute,
      obs.second,
      0,
    )
    const diff = targetWallMs - obsMs
    if (diff === 0) break
    guessUtc += diff
  }

  const verified = getWallClockPartsInTimeZone(new Date(guessUtc), tz)
  if (
    verified.year !== year ||
    verified.month !== month ||
    verified.day !== day ||
    verified.hour !== hour ||
    verified.minute !== minute
  ) {
    // Non-existent local wall-clock time (e.g., DST spring-forward gap)
    return null
  }

  // Deterministic handling of DST fall-back overlap: prefer the earlier (first) instant
  const earlierUtc = guessUtc - 3600_000
  const earlierParts = getWallClockPartsInTimeZone(new Date(earlierUtc), tz)
  if (
    earlierParts.year === year &&
    earlierParts.month === month &&
    earlierParts.day === day &&
    earlierParts.hour === hour &&
    earlierParts.minute === minute
  ) {
    guessUtc = earlierUtc
  }

  return new Date(guessUtc).toISOString()
}
