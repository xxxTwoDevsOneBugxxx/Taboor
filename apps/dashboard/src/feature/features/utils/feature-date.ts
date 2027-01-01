const pad2 = (n: number): string => String(n).padStart(2, '0')

/** Returns the start of tomorrow (00:00:00.000) in the user's local timezone. */
export function getTomorrowStart(): Date {
  const date = new Date()
  date.setHours(0, 0, 0, 0)
  date.setDate(date.getDate() + 1)
  return date
}

/** Formats a Date or ISO timestamp into a local `YYYY-MM-DDTHH:mm` string for `datetime-local` inputs. */
export function toLocalDateTimeInputValue(value: Date | string | null | undefined): string {
  if (!value) return ''
  const date = value instanceof Date ? value : new Date(value)
  if (Number.isNaN(date.getTime())) return ''
  return `${date.getFullYear()}-${pad2(date.getMonth() + 1)}-${pad2(date.getDate())}T${pad2(date.getHours())}:${pad2(date.getMinutes())}`
}

/** Returns the minimum `datetime-local` value allowed for custom expiration dates (tomorrow 00:00 local). */
export function getMinFutureCustomDateTime(): string {
  return toLocalDateTimeInputValue(getTomorrowStart())
}

/** Validates that a `datetime-local` string represents tomorrow or later in local time. */
export function isCustomDateAfterToday(value: string): boolean {
  if (!value) return false
  const parsed = new Date(value)
  if (Number.isNaN(parsed.getTime())) return false
  return parsed >= getTomorrowStart()
}
