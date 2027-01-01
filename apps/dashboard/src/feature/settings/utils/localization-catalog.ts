export interface CountryOption {
  code: string
  nameEn: string
  nameAr: string
}

export interface TimeZoneOption {
  id: string
  offsetLabel: string
}

const ISO_COUNTRY_CODES = [
  'EG', 'SA', 'AE', 'KW', 'QA', 'BH', 'OM', 'JO', 'LB', 'IQ', 'PS', 'SY',
  'YE', 'LY', 'TN', 'DZ', 'MA', 'SD', 'MR', 'SO', 'DJ', 'KM',
  'US', 'GB', 'CA', 'AU', 'NZ', 'IE',
  'DE', 'FR', 'ES', 'IT', 'NL', 'BE', 'CH', 'AT', 'SE', 'NO', 'DK', 'FI',
  'PL', 'PT', 'GR', 'TR', 'CY', 'RU', 'UA',
  'IN', 'PK', 'BD', 'ID', 'MY', 'SG', 'TH', 'PH', 'VN', 'CN', 'JP', 'KR',
  'BR', 'MX', 'AR', 'CL', 'CO', 'ZA', 'NG', 'KE', 'GH', 'ET',
] as const

const FALLBACK_TIMEZONES = [
  'Africa/Cairo',
  'Asia/Riyadh',
  'Asia/Dubai',
  'Asia/Kuwait',
  'Asia/Qatar',
  'Asia/Bahrain',
  'Asia/Muscat',
  'Asia/Amman',
  'Asia/Beirut',
  'Asia/Baghdad',
  'Africa/Casablanca',
  'Africa/Tunis',
  'Africa/Algiers',
  'Europe/London',
  'Europe/Paris',
  'Europe/Berlin',
  'Europe/Istanbul',
  'America/New_York',
  'America/Chicago',
  'America/Los_Angeles',
  'Asia/Tokyo',
  'Asia/Singapore',
  'UTC',
]

function createRegionDisplayName(locale: string): Intl.DisplayNames | null {
  try {
    return new Intl.DisplayNames([locale], { type: 'region' })
  } catch {
    return null
  }
}

let cachedCountries: CountryOption[] | null = null

export function getCountryOptions(): CountryOption[] {
  if (cachedCountries) return cachedCountries

  const enNames = createRegionDisplayName('en')
  const arNames = createRegionDisplayName('ar')

  cachedCountries = ISO_COUNTRY_CODES.map((code) => ({
    code,
    nameEn: enNames?.of(code) ?? code,
    nameAr: arNames?.of(code) ?? code,
  }))

  return cachedCountries
}

function getTimeZoneOffsetLabel(timeZone: string): string {
  try {
    const parts = new Intl.DateTimeFormat('en-US', {
      timeZone,
      timeZoneName: 'shortOffset',
    }).formatToParts(new Date())
    const tzPart = parts.find((p) => p.type === 'timeZoneName')?.value
    return tzPart || 'UTC'
  } catch {
    return 'UTC'
  }
}

let cachedTimeZones: TimeZoneOption[] | null = null

export function getTimeZoneOptions(): TimeZoneOption[] {
  if (cachedTimeZones) return cachedTimeZones

  let ids: string[] = FALLBACK_TIMEZONES
  try {
    if (typeof Intl.supportedValuesOf === 'function') {
      const supported = Intl.supportedValuesOf('timeZone')
      if (supported.length > 0) {
        ids = supported.includes('UTC') ? supported : ['UTC', ...supported]
      }
    }
  } catch {
    ids = FALLBACK_TIMEZONES
  }

  cachedTimeZones = ids.map((id) => ({
    id,
    offsetLabel: getTimeZoneOffsetLabel(id),
  }))

  return cachedTimeZones
}
