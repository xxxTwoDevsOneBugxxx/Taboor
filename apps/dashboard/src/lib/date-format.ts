const HAS_TIMEZONE_SUFFIX = /(?:Z|[+-]\d{2}:\d{2})$/i

/**
 * Parses an ISO timestamp string returned by the API as UTC, appending 'Z' if an
 * offset indicator is missing so local browser timezone conversion is always accurate.
 */
export function parseUtcDate(value: string | Date): Date {
  if (value instanceof Date) return value
  const trimmed = value.trim()
  const normalized =
    trimmed.includes('T') && !HAS_TIMEZONE_SUFFIX.test(trimmed)
      ? `${trimmed}Z`
      : trimmed
  return new Date(normalized)
}

export function getGregorianLocale(language: string): string {
  return language.startsWith('ar') ? 'ar-EG-u-ca-gregory' : 'en-US'
}

export function formatLocalDate(
  value: string | Date,
  language: string,
): string {
  const date = parseUtcDate(value)
  return new Intl.DateTimeFormat(getGregorianLocale(language), {
    calendar: 'gregory',
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  }).format(date)
}

export function formatLocalTime(
  value: string | Date,
  language: string,
  includeSeconds = false,
): string {
  const date = parseUtcDate(value)
  return new Intl.DateTimeFormat(getGregorianLocale(language), {
    calendar: 'gregory',
    hour: 'numeric',
    minute: '2-digit',
    ...(includeSeconds ? { second: '2-digit' } : {}),
  }).format(date)
}

export function formatLocalDateTime(
  value: string | Date,
  language: string,
  includeSeconds = false,
): string {
  const date = parseUtcDate(value)
  return new Intl.DateTimeFormat(getGregorianLocale(language), {
    calendar: 'gregory',
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    ...(includeSeconds ? { second: '2-digit' } : {}),
  }).format(date)
}
