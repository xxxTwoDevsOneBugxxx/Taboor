import {
  buildPlatformIntlLocale,
  formatPlatformDate,
  formatPlatformDateTime,
  formatPlatformTime,
  parsePlatformUtcDate,
} from './platform-format'

/**
 * Parses an ISO timestamp string returned by the API as UTC, appending 'Z' if an
 * offset indicator is missing so local browser timezone conversion is always accurate.
 */
export function parseUtcDate(value: string | Date): Date {
  return parsePlatformUtcDate(value)
}

export function getGregorianLocale(language: string): string {
  return buildPlatformIntlLocale(language)
}

export function formatLocalDate(
  value: string | Date,
  language: string,
): string {
  return formatPlatformDate(value, language)
}

export function formatLocalTime(
  value: string | Date,
  language: string,
  includeSeconds = false,
): string {
  return formatPlatformTime(value, language, undefined, includeSeconds)
}

export function formatLocalDateTime(
  value: string | Date,
  language: string,
  includeSeconds = false,
): string {
  return formatPlatformDateTime(value, language, undefined, includeSeconds)
}
