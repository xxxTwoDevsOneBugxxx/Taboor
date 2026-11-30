export const MAP_STYLE_URL =
  'https://basemaps.cartocdn.com/gl/voyager-gl-style/style.json'

/** Default Cairo coordinates in MapLibre [lng, lat] order. */
export const DEFAULT_MAP_CENTER: [number, number] = [31.2357, 30.0444]

const SEARCH_RADIUS_RINGS: ReadonlyArray<number | null> = [0.15, 0.5, 1.5, null]

export interface GeocodedAddress {
  address: string
  city: string
  displayName: string
}

export interface PlaceSearchResult {
  placeId: number
  latitude: number
  longitude: number
  displayName: string
  address: string
  city: string
  distanceKm?: number
}

export interface PlaceSearchPageResult {
  items: PlaceSearchResult[]
  nextRingIndex: number
  hasMore: boolean
}

export type PlaceSearchErrorCode = 'rate_limited' | 'network'

export class PlaceSearchError extends Error {
  constructor(
    public readonly code: PlaceSearchErrorCode,
    message?: string,
  ) {
    super(message ?? code)
    this.name = 'PlaceSearchError'
  }
}

export type GeolocationErrorCode =
  | 'denied'
  | 'unavailable'
  | 'timeout'
  | 'unsupported'

export class GeolocationError extends Error {
  constructor(
    public readonly code: GeolocationErrorCode,
    message?: string,
  ) {
    super(message ?? code)
    this.name = 'GeolocationError'
  }
}

export async function getLocationPermissionState(): Promise<
  'granted' | 'prompt' | 'denied' | 'unknown'
> {
  if (typeof navigator === 'undefined' || !('permissions' in navigator)) {
    return 'unknown'
  }
  try {
    const status = await navigator.permissions.query({ name: 'geolocation' })
    return status.state
  } catch {
    return 'unknown'
  }
}

interface NominatimAddress {
  house_number?: string
  road?: string
  pedestrian?: string
  neighbourhood?: string
  suburb?: string
  city_district?: string
  city?: string
  town?: string
  village?: string
  state?: string
  governorate?: string
}

interface NominatimItem {
  place_id?: number
  lat: string
  lon: string
  display_name?: string
  address?: NominatimAddress
}

export function calculateDistanceKm(
  lat1: number,
  lng1: number,
  lat2: number,
  lng2: number,
): number {
  const toRad = (deg: number) => (deg * Math.PI) / 180
  const earthRadiusKm = 6371
  const dLat = toRad(lat2 - lat1)
  const dLng = toRad(lng2 - lng1)

  const a =
    Math.sin(dLat / 2) ** 2 +
    Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLng / 2) ** 2

  return earthRadiusKm * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a))
}

function formatNominatimAddress(
  addr?: NominatimAddress,
  displayName?: string,
): { address: string; city: string } {
  if (!addr) {
    return {
      address: displayName ?? '',
      city: '',
    }
  }

  const streetParts = [
    addr.house_number,
    addr.road ?? addr.pedestrian,
    addr.neighbourhood ?? addr.suburb ?? addr.city_district,
  ].filter((part): part is string => Boolean(part && part.trim().length > 0))

  const city =
    addr.city ?? addr.town ?? addr.village ?? addr.state ?? addr.governorate ?? ''

  const address =
    streetParts.length > 0
      ? streetParts.join(', ')
      : (displayName?.split(',').slice(0, 2).join(',').trim() ?? '')

  return { address, city }
}

function requestPosition(
  options: PositionOptions,
): Promise<{ latitude: number; longitude: number }> {
  return new Promise((resolve, reject) => {
    if (typeof navigator === 'undefined' || !('geolocation' in navigator)) {
      reject(
        new GeolocationError(
          'unsupported',
          'Geolocation is not supported by this browser.',
        ),
      )
      return
    }

    navigator.geolocation.getCurrentPosition(
      (position) => {
        resolve({
          latitude: Number(position.coords.latitude.toFixed(6)),
          longitude: Number(position.coords.longitude.toFixed(6)),
        })
      },
      (error) => {
        reject(error)
      },
      options,
    )
  })
}

function toGeolocationError(err: unknown): GeolocationError {
  if (err instanceof GeolocationError) {
    return err
  }
  const geoErr = err as Partial<GeolocationPositionError>
  if (geoErr?.code === 1) {
    return new GeolocationError(
      'denied',
      geoErr.message || 'Location permission denied.',
    )
  }
  if (geoErr?.code === 3) {
    return new GeolocationError(
      'timeout',
      geoErr.message || 'Location request timed out.',
    )
  }
  return new GeolocationError(
    'unavailable',
    geoErr?.message || 'Unable to detect current location.',
  )
}

export async function getCurrentPosition(): Promise<{
  latitude: number
  longitude: number
}> {
  try {
    return await requestPosition({
      enableHighAccuracy: true,
      timeout: 6_000,
      maximumAge: 30_000,
    })
  } catch (err) {
    const geoErr = err as Partial<GeolocationPositionError>
    if (err instanceof GeolocationError || geoErr?.code === 1) {
      throw toGeolocationError(err)
    }

    // Retry with coarse/network accuracy on POSITION_UNAVAILABLE (2) or TIMEOUT (3)
    if (geoErr?.code === 2 || geoErr?.code === 3) {
      try {
        return await requestPosition({
          enableHighAccuracy: false,
          timeout: 10_000,
          maximumAge: 300_000,
        })
      } catch (retryErr) {
        throw toGeolocationError(retryErr)
      }
    }

    throw toGeolocationError(err)
  }
}

export async function reverseGeocode(
  lat: number,
  lng: number,
  lang: string,
): Promise<GeocodedAddress | null> {
  const acceptLang = lang.startsWith('ar') ? 'ar' : 'en'
  const url = `https://nominatim.openstreetmap.org/reverse?lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}&format=json&addressdetails=1&accept-language=${acceptLang}`

  const response = await fetch(url, {
    headers: { Accept: 'application/json' },
  })

  if (!response.ok) {
    return null
  }

  const data = (await response.json()) as NominatimItem
  const formatted = formatNominatimAddress(data.address, data.display_name)

  return {
    address: formatted.address,
    city: formatted.city,
    displayName: data.display_name ?? formatted.address,
  }
}

async function fetchNominatimSearch(
  query: string,
  acceptLang: string,
  limit: number,
  near: { latitude: number; longitude: number } | null | undefined,
  delta: number | null,
  excludePlaceIds: number[],
  signal?: AbortSignal,
): Promise<PlaceSearchResult[]> {
  const params = new URLSearchParams({
    q: query,
    format: 'json',
    addressdetails: '1',
    limit: String(limit),
    'accept-language': acceptLang,
  })

  if (excludePlaceIds.length > 0) {
    params.set('exclude_place_ids', excludePlaceIds.join(','))
  }

  if (near) {
    const { latitude, longitude } = near
    const boxDelta = delta ?? 0.6
    params.set(
      'viewbox',
      `${longitude - boxDelta},${latitude + boxDelta},${longitude + boxDelta},${latitude - boxDelta}`,
    )
    params.set('bounded', delta !== null ? '1' : '0')
  }

  const response = await fetch(
    `https://nominatim.openstreetmap.org/search?${params.toString()}`,
    {
      headers: { Accept: 'application/json' },
      signal,
    },
  )

  if (response.status === 429) {
    throw new PlaceSearchError('rate_limited', 'Rate limit exceeded')
  }

  if (!response.ok) {
    throw new PlaceSearchError(
      'network',
      `Search request failed with status ${response.status}`,
    )
  }

  const items = (await response.json()) as NominatimItem[]
  return items
    .map((item): PlaceSearchResult | null => {
      const latitude = Number.parseFloat(item.lat)
      const longitude = Number.parseFloat(item.lon)
      if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) {
        return null
      }

      const formatted = formatNominatimAddress(item.address, item.display_name)
      const distanceKm = near
        ? calculateDistanceKm(near.latitude, near.longitude, latitude, longitude)
        : undefined
      const placeId =
        typeof item.place_id === 'number'
          ? item.place_id
          : Math.round(latitude * 1e6) * 1000 + Math.round(longitude * 1e6)

      return {
        placeId,
        latitude,
        longitude,
        displayName: item.display_name ?? formatted.address,
        address: formatted.address,
        city: formatted.city,
        distanceKm,
      }
    })
    .filter((item): item is PlaceSearchResult => item !== null)
}

export async function searchPlacesPage(
  query: string,
  lang: string,
  options?: {
    near?: { latitude: number; longitude: number } | null
    ringIndex?: number
    excludePlaceIds?: number[]
    limit?: number
    signal?: AbortSignal
  },
): Promise<PlaceSearchPageResult> {
  const trimmed = query.trim()
  if (trimmed.length < 2) {
    return { items: [], nextRingIndex: 0, hasMore: false }
  }

  const acceptLang = lang.startsWith('ar') ? 'ar' : 'en'
  const limit = options?.limit ?? 10
  const near = options?.near ?? null
  let currentRing = near
    ? (options?.ringIndex ?? 0)
    : SEARCH_RADIUS_RINGS.length - 1

  const seenIds = new Set<number>(options?.excludePlaceIds ?? [])
  const collected: PlaceSearchResult[] = []
  let requestsMade = 0

  while (
    currentRing < SEARCH_RADIUS_RINGS.length &&
    collected.length < limit &&
    requestsMade < 2
  ) {
    const delta = SEARCH_RADIUS_RINGS[currentRing]
    let rawItems: PlaceSearchResult[]
    try {
      rawItems = await fetchNominatimSearch(
        trimmed,
        acceptLang,
        limit,
        near,
        delta,
        Array.from(seenIds),
        options?.signal,
      )
    } catch (err) {
      if (collected.length > 0 && !(err instanceof DOMException && err.name === 'AbortError')) {
        break
      }
      throw err
    }
    requestsMade += 1

    for (const item of rawItems) {
      if (!seenIds.has(item.placeId)) {
        seenIds.add(item.placeId)
        collected.push(item)
      }
    }

    if (rawItems.length < limit) {
      currentRing += 1
    } else {
      break
    }

    if (collected.length >= 5) {
      break
    }
  }

  if (near) {
    collected.sort(
      (a, b) => (a.distanceKm ?? Infinity) - (b.distanceKm ?? Infinity),
    )
  }

  const hasMore =
    currentRing < SEARCH_RADIUS_RINGS.length &&
    !(currentRing === SEARCH_RADIUS_RINGS.length - 1 && collected.length === 0)

  return {
    items: collected,
    nextRingIndex: currentRing,
    hasMore,
  }
}

export function parseGoogleMapsUrlClient(
  url: string,
): { latitude: number; longitude: number; placeName?: string } | null {
  const trimmed = url.trim()
  if (!trimmed) return null

  const patterns = [
    /!3d(-?\d+\.\d+)!4d(-?\d+\.\d+)/,
    /@(-?\d+\.\d+),(-?\d+\.\d+)/,
    /[?&](?:q|ll|query)=(-?\d+\.\d+)(?:,|%2C)(-?\d+\.\d+)/i,
  ]

  for (const pattern of patterns) {
    const match = trimmed.match(pattern)
    if (!match) continue

    const latitude = Number.parseFloat(match[1])
    const longitude = Number.parseFloat(match[2])
    if (
      Number.isFinite(latitude) &&
      Number.isFinite(longitude) &&
      latitude >= -90 &&
      latitude <= 90 &&
      longitude >= -180 &&
      longitude <= 180
    ) {
      const placeMatch = trimmed.match(/\/maps\/place\/([^/]+)\//i)
      const placeName = placeMatch
        ? decodeURIComponent(placeMatch[1].replace(/\+/g, ' ')).trim() ||
          undefined
        : undefined

      return { latitude, longitude, placeName }
    }
  }

  return null
}
