import { Button } from '#/components/ui/button'
import { Field, FieldError, FieldLabel } from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import { Spinner } from '#/components/ui/spinner'
import { Link2, LocateFixed, MapPin, Search, X } from 'lucide-react'
import * as maplibregl from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { useCallback, useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useResolveMapUrl } from '../hooks/use-branches'
import {
  DEFAULT_MAP_CENTER,
  GeolocationError,
  MAP_STYLE_URL,
  PlaceSearchError,
  getCurrentPosition,
  getLocationPermissionState,
  parseGoogleMapsUrlClient,
  reverseGeocode,
  searchPlacesPage,
} from '../utils/location-helpers'
import type {
  PlaceSearchErrorCode,
  PlaceSearchResult,
} from '../utils/location-helpers'

const MAX_SEARCH_RESULTS = 50

export interface LocationUpdate {
  latitude: number
  longitude: number
  address?: string
  city?: string
  googleMapsUrl?: string
}

interface BranchLocationPickerProps {
  latitude: number | null | undefined
  longitude: number | null | undefined
  googleMapsUrl: string
  autoDetectOnMount?: boolean
  onLocationChange: (update: LocationUpdate) => void
  onGoogleMapsUrlChange: (url: string) => void
  googleMapsUrlError?: string
  coordinatesError?: string
}

function formatDistance(distanceKm: number, isArabic: boolean): string {
  const rounded =
    distanceKm < 10 ? distanceKm.toFixed(1) : Math.round(distanceKm).toString()
  return isArabic ? `${rounded} كم` : `${rounded} km`
}

export function BranchLocationPicker({
  latitude,
  longitude,
  googleMapsUrl,
  autoDetectOnMount = false,
  onLocationChange,
  onGoogleMapsUrlChange,
  googleMapsUrlError,
  coordinatesError,
}: BranchLocationPickerProps) {
  const { t, i18n } = useTranslation('branches')
  const isArabic = i18n.language.startsWith('ar')
  const resolveMapUrl = useResolveMapUrl()

  const mapContainerRef = useRef<HTMLDivElement | null>(null)
  const mapRef = useRef<maplibregl.Map | null>(null)
  const markerRef = useRef<maplibregl.Marker | null>(null)
  const hasAutoDetectedRef = useRef(false)
  const skipNextSearchRef = useRef(false)
  const dropdownRef = useRef<HTMLDivElement | null>(null)
  const sentinelRef = useRef<HTMLDivElement | null>(null)
  const loadMoreAbortRef = useRef<AbortController | null>(null)
  const lastLoadMoreAtRef = useRef(0)

  const onLocationChangeRef = useRef(onLocationChange)
  onLocationChangeRef.current = onLocationChange

  const languageRef = useRef(i18n.language)
  languageRef.current = i18n.language

  const [userLocation, setUserLocation] = useState<{
    latitude: number
    longitude: number
  } | null>(null)
  const [isDetecting, setIsDetecting] = useState(false)
  const [isSearching, setIsSearching] = useState(false)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [searchQuery, setSearchQuery] = useState('')
  const [searchResults, setSearchResults] = useState<PlaceSearchResult[]>([])
  const [nextRingIndex, setNextRingIndex] = useState(0)
  const [hasMoreResults, setHasMoreResults] = useState(false)
  const [hasSearched, setHasSearched] = useState(false)
  const [searchError, setSearchError] = useState<PlaceSearchErrorCode | null>(
    null,
  )
  const [permissionState, setPermissionState] = useState<
    'granted' | 'prompt' | 'denied' | 'unknown'
  >('unknown')
  const [latInput, setLatInput] = useState(() =>
    typeof latitude === 'number' ? String(latitude) : '',
  )
  const [lngInput, setLngInput] = useState(() =>
    typeof longitude === 'number' ? String(longitude) : '',
  )
  const [statusMessage, setStatusMessage] = useState<{
    type: 'success' | 'error'
    text: string
  } | null>(null)

  const hasCoords =
    typeof latitude === 'number' && typeof longitude === 'number'

  const searchReferencePoint =
    userLocation ??
    (hasCoords
      ? { latitude, longitude }
      : { latitude: DEFAULT_MAP_CENTER[1], longitude: DEFAULT_MAP_CENTER[0] })

  const searchReferencePointRef = useRef(searchReferencePoint)
  searchReferencePointRef.current = searchReferencePoint

  const applyCoordinatesFromMap = useCallback(
    async (lat: number, lng: number) => {
      const roundedLat = Number(lat.toFixed(6))
      const roundedLng = Number(lng.toFixed(6))

      onLocationChangeRef.current({
        latitude: roundedLat,
        longitude: roundedLng,
      })

      try {
        const geocoded = await reverseGeocode(
          roundedLat,
          roundedLng,
          languageRef.current,
        )
        if (geocoded) {
          onLocationChangeRef.current({
            latitude: roundedLat,
            longitude: roundedLng,
            address: geocoded.address,
            city: geocoded.city,
          })
        }
      } catch {
        // Coordinates were already applied; reverse-geocode failure is non-fatal.
      }
    },
    [],
  )

  // Initialize MapLibre instance once
  useEffect(() => {
    const container = mapContainerRef.current
    if (!container || mapRef.current) return

    const initialCenter: [number, number] =
      typeof longitude === 'number' && typeof latitude === 'number'
        ? [longitude, latitude]
        : DEFAULT_MAP_CENTER

    const map = new maplibregl.Map({
      container,
      style: MAP_STYLE_URL,
      center: initialCenter,
      zoom:
        typeof longitude === 'number' && typeof latitude === 'number' ? 15 : 11,
      attributionControl: false,
    })

    map.addControl(
      new maplibregl.NavigationControl({ showCompass: false }),
      'top-right',
    )

    map.on('load', () => {
      map.resize()
    })

    map.on('click', (e) => {
      void applyCoordinatesFromMap(e.lngLat.lat, e.lngLat.lng)
    })

    mapRef.current = map

    const resizeTimer = window.setTimeout(() => {
      map.resize()
    }, 200)

    return () => {
      window.clearTimeout(resizeTimer)
      markerRef.current?.remove()
      markerRef.current = null
      map.remove()
      mapRef.current = null
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [applyCoordinatesFromMap])

  // Sync marker and camera with external coordinate changes
  useEffect(() => {
    const map = mapRef.current
    if (!map) return

    if (typeof latitude !== 'number' || typeof longitude !== 'number') {
      markerRef.current?.remove()
      markerRef.current = null
      return
    }

    if (!markerRef.current) {
      const marker = new maplibregl.Marker({
        color: '#0d9488',
        draggable: true,
      })
        .setLngLat([longitude, latitude])
        .addTo(map)

      marker.on('dragend', () => {
        const lngLat = marker.getLngLat()
        void applyCoordinatesFromMap(lngLat.lat, lngLat.lng)
      })

      markerRef.current = marker
    } else {
      markerRef.current.setLngLat([longitude, latitude])
    }

    map.flyTo({
      center: [longitude, latitude],
      zoom: Math.max(map.getZoom(), 14),
      essential: true,
    })
  }, [latitude, longitude, applyCoordinatesFromMap])

  const handleDetectCurrentLocation = useCallback(
    async (silent = false) => {
      setIsDetecting(true)
      if (!silent) setStatusMessage(null)

      try {
        const coords = await getCurrentPosition()
        setPermissionState('granted')
        setUserLocation(coords)

        let geocoded = null
        try {
          geocoded = await reverseGeocode(
            coords.latitude,
            coords.longitude,
            languageRef.current,
          )
        } catch {
          // Non-fatal
        }

        onLocationChangeRef.current({
          latitude: coords.latitude,
          longitude: coords.longitude,
          address: geocoded?.address,
          city: geocoded?.city,
        })

        if (!silent) {
          setStatusMessage({
            type: 'success',
            text: t('form.locationDetected'),
          })
        }
      } catch (err) {
        const isDenied =
          err instanceof GeolocationError && err.code === 'denied'
        if (isDenied) {
          setPermissionState('denied')
        }
        if (!silent) {
          setStatusMessage({
            type: 'error',
            text: isDenied
              ? t('form.locationPermissionDenied')
              : t('form.locationError'),
          })
        }
      } finally {
        setIsDetecting(false)
      }
    },
    [t],
  )

  // Check geolocation permission state and auto-detect GPS once for new branches
  useEffect(() => {
    void getLocationPermissionState().then((state) => {
      setPermissionState(state)
    })
  }, [])

  useEffect(() => {
    if (!autoDetectOnMount || hasAutoDetectedRef.current || hasCoords) return
    hasAutoDetectedRef.current = true
    void handleDetectCurrentLocation(true)
  }, [autoDetectOnMount, hasCoords, handleDetectCurrentLocation])

  // Sync manual coordinate inputs when props change externally
  useEffect(() => {
    if (typeof latitude === 'number') {
      const parsed = Number.parseFloat(latInput)
      if (!Number.isFinite(parsed) || parsed !== latitude) {
        setLatInput(String(latitude))
      }
    } else if (latInput !== '') {
      setLatInput('')
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [latitude])

  useEffect(() => {
    if (typeof longitude === 'number') {
      const parsed = Number.parseFloat(lngInput)
      if (!Number.isFinite(parsed) || parsed !== longitude) {
        setLngInput(String(longitude))
      }
    } else if (lngInput !== '') {
      setLngInput('')
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [longitude])

  const handleManualCoordChange = (nextLatStr: string, nextLngStr: string) => {
    setLatInput(nextLatStr)
    setLngInput(nextLngStr)

    const parsedLat = Number.parseFloat(nextLatStr.trim())
    const parsedLng = Number.parseFloat(nextLngStr.trim())

    if (
      Number.isFinite(parsedLat) &&
      Number.isFinite(parsedLng) &&
      parsedLat >= -90 &&
      parsedLat <= 90 &&
      parsedLng >= -180 &&
      parsedLng <= 180
    ) {
      onLocationChangeRef.current({
        latitude: Number(parsedLat.toFixed(6)),
        longitude: Number(parsedLng.toFixed(6)),
      })
    }
  }

  const handleManualCoordBlur = async () => {
    const parsedLat = Number.parseFloat(latInput.trim())
    const parsedLng = Number.parseFloat(lngInput.trim())

    if (
      !Number.isFinite(parsedLat) ||
      !Number.isFinite(parsedLng) ||
      parsedLat < -90 ||
      parsedLat > 90 ||
      parsedLng < -180 ||
      parsedLng > 180
    ) {
      return
    }

    const roundedLat = Number(parsedLat.toFixed(6))
    const roundedLng = Number(parsedLng.toFixed(6))

    try {
      const geocoded = await reverseGeocode(
        roundedLat,
        roundedLng,
        languageRef.current,
      )
      if (geocoded) {
        onLocationChangeRef.current({
          latitude: roundedLat,
          longitude: roundedLng,
          address: geocoded.address,
          city: geocoded.city,
        })
      }
    } catch {
      // Non-fatal
    }
  }

  // Debounced live search-as-you-type starting from Ring 1 (closest radius)
  useEffect(() => {
    if (skipNextSearchRef.current) {
      skipNextSearchRef.current = false
      return
    }

    loadMoreAbortRef.current?.abort()
    loadMoreAbortRef.current = null
    setIsLoadingMore(false)
    setNextRingIndex(0)
    setHasMoreResults(false)
    setSearchError(null)

    const trimmed = searchQuery.trim()
    if (trimmed.length < 2) {
      setSearchResults([])
      setHasSearched(false)
      setIsSearching(false)
      return
    }

    const controller = new AbortController()
    setIsSearching(true)

    const timer = window.setTimeout(() => {
      void searchPlacesPage(trimmed, i18n.language, {
        near: searchReferencePointRef.current,
        ringIndex: 0,
        excludePlaceIds: [],
        limit: 10,
        signal: controller.signal,
      })
        .then((page) => {
          if (controller.signal.aborted) return
          setSearchError(null)
          setSearchResults(page.items)
          setNextRingIndex(page.nextRingIndex)
          setHasMoreResults(
            page.hasMore && page.items.length < MAX_SEARCH_RESULTS,
          )
          setHasSearched(true)
        })
        .catch((err) => {
          if (
            controller.signal.aborted ||
            (err instanceof DOMException && err.name === 'AbortError')
          ) {
            return
          }
          setSearchError(
            err instanceof PlaceSearchError ? err.code : 'network',
          )
          setSearchResults([])
          setHasMoreResults(false)
          setHasSearched(true)
        })
        .finally(() => {
          if (!controller.signal.aborted) {
            setIsSearching(false)
          }
        })
    }, 350)

    return () => {
      window.clearTimeout(timer)
      controller.abort()
    }
  }, [searchQuery, i18n.language])

  const loadMoreResults = useCallback(() => {
    const trimmed = searchQuery.trim()
    if (
      !hasMoreResults ||
      isLoadingMore ||
      isSearching ||
      searchResults.length >= MAX_SEARCH_RESULTS ||
      trimmed.length < 2
    ) {
      return
    }

    const now = Date.now()
    if (now - lastLoadMoreAtRef.current < 500) {
      return
    }
    lastLoadMoreAtRef.current = now

    loadMoreAbortRef.current?.abort()
    const controller = new AbortController()
    loadMoreAbortRef.current = controller
    setIsLoadingMore(true)
    setSearchError(null)

    const existingIds = searchResults.map((item) => item.placeId)

    void searchPlacesPage(trimmed, i18n.language, {
      near: searchReferencePointRef.current,
      ringIndex: nextRingIndex,
      excludePlaceIds: existingIds,
      limit: 10,
      signal: controller.signal,
    })
      .then((page) => {
        if (controller.signal.aborted) return

        const seen = new Set(existingIds)
        const appended = page.items.filter((item) => !seen.has(item.placeId))
        const nextTotal = searchResults.length + appended.length

        if (appended.length > 0) {
          setSearchResults((prev) => [...prev, ...appended])
        }
        setNextRingIndex(page.nextRingIndex)
        setHasMoreResults(
          page.hasMore &&
            nextTotal < MAX_SEARCH_RESULTS &&
            (appended.length > 0 || page.nextRingIndex !== nextRingIndex),
        )
      })
      .catch((err) => {
        if (
          controller.signal.aborted ||
          (err instanceof DOMException && err.name === 'AbortError')
        ) {
          return
        }

        const code: PlaceSearchErrorCode =
          err instanceof PlaceSearchError ? err.code : 'network'
        setSearchError(code)

        if (code === 'rate_limited') {
          lastLoadMoreAtRef.current = Date.now() + 1500
        } else {
          setHasMoreResults(false)
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setIsLoadingMore(false)
        }
      })
  }, [
    searchQuery,
    hasMoreResults,
    isLoadingMore,
    isSearching,
    searchResults,
    nextRingIndex,
    i18n.language,
  ])

  useEffect(() => {
    const root = dropdownRef.current
    const sentinel = sentinelRef.current
    if (!root || !sentinel || !hasMoreResults) return

    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) {
          loadMoreResults()
        }
      },
      { root, rootMargin: '80px' },
    )

    observer.observe(sentinel)
    return () => observer.disconnect()
  }, [hasMoreResults, searchResults.length, loadMoreResults])

  useEffect(() => {
    return () => {
      loadMoreAbortRef.current?.abort()
    }
  }, [])

  const handleSelectSearchResult = (item: PlaceSearchResult) => {
    skipNextSearchRef.current = true
    loadMoreAbortRef.current?.abort()
    loadMoreAbortRef.current = null
    onLocationChange({
      latitude: Number(item.latitude.toFixed(6)),
      longitude: Number(item.longitude.toFixed(6)),
      address: item.address || undefined,
      city: item.city || undefined,
    })
    setSearchResults([])
    setHasMoreResults(false)
    setNextRingIndex(0)
    setIsLoadingMore(false)
    setHasSearched(false)
    setSearchError(null)
    setSearchQuery(item.address || item.displayName)
  }

  const handleClearSearch = () => {
    skipNextSearchRef.current = false
    loadMoreAbortRef.current?.abort()
    loadMoreAbortRef.current = null
    setSearchQuery('')
    setSearchResults([])
    setHasMoreResults(false)
    setNextRingIndex(0)
    setIsLoadingMore(false)
    setHasSearched(false)
    setSearchError(null)
    setIsSearching(false)
  }

  const handleExtractFromGoogleMaps = async () => {
    const trimmed = googleMapsUrl.trim()
    if (!trimmed) return

    setStatusMessage(null)

    try {
      let extractedLat: number
      let extractedLng: number
      let finalUrl = trimmed
      let placeName: string | undefined

      const clientParsed = parseGoogleMapsUrlClient(trimmed)
      if (clientParsed) {
        extractedLat = clientParsed.latitude
        extractedLng = clientParsed.longitude
        placeName = clientParsed.placeName
      } else {
        const resolved = await resolveMapUrl.mutateAsync(trimmed)
        extractedLat = resolved.latitude
        extractedLng = resolved.longitude
        finalUrl = resolved.resolvedUrl || trimmed
        placeName = resolved.placeName ?? undefined
      }

      const roundedLat = Number(extractedLat.toFixed(6))
      const roundedLng = Number(extractedLng.toFixed(6))

      let geocoded = null
      try {
        geocoded = await reverseGeocode(roundedLat, roundedLng, i18n.language)
      } catch {
        // Non-fatal
      }

      onLocationChange({
        latitude: roundedLat,
        longitude: roundedLng,
        address: geocoded?.address || placeName,
        city: geocoded?.city,
        googleMapsUrl: finalUrl,
      })

      setStatusMessage({
        type: 'success',
        text: t('form.extractedSuccess'),
      })
    } catch {
      setStatusMessage({
        type: 'error',
        text: t('form.extractError'),
      })
    }
  }

  return (
    <div className="space-y-3 rounded-xl border bg-muted/20 p-3.5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="text-sm font-medium text-foreground">
          {t('form.locationSection')}
        </span>

        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={isDetecting}
          onClick={() => void handleDetectCurrentLocation(false)}
          className="gap-1.5"
        >
          {!isDetecting && <LocateFixed className="size-3.5 text-primary" />}
          {isDetecting ? t('form.detectingLocation') : t('form.detectLocation')}
          {isDetecting && <Spinner className="size-3.5" />}
        </Button>
      </div>

      {permissionState === 'denied' && (
        <div className="rounded-lg border border-amber-500/30 bg-amber-500/10 px-3 py-2 text-[11px] text-amber-800 dark:text-amber-300">
          {t('form.locationPermissionDenied')}
        </div>
      )}

      {/* Live Debounced Place Search + Infinite Scroll */}
      <div className="relative space-y-1.5">
        <div className="relative">
          <Search className="pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={searchQuery}
            onChange={(e) => {
              setSearchQuery(e.target.value)
              if (hasSearched) setHasSearched(false)
            }}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault()
              }
            }}
            placeholder={t('form.searchMapPlaceholder')}
            className="ps-8 pe-9 text-sm"
          />
          <div className="absolute end-2 top-1/2 -translate-y-1/2 flex items-center">
            {isSearching ? (
              <Spinner className="size-3.5 text-muted-foreground" />
            ) : (
              searchQuery.length > 0 && (
                <button
                  type="button"
                  onClick={handleClearSearch}
                  aria-label="Clear search"
                  className="rounded-sm p-0.5 text-muted-foreground hover:text-foreground"
                >
                  <X className="size-3.5" />
                </button>
              )
            )}
          </div>
        </div>

        {(searchResults.length > 0 ||
          searchError !== null ||
          (hasSearched && !isSearching)) && (
          <div
            ref={dropdownRef}
            className="max-h-72 overflow-y-auto rounded-lg border border-border/80 bg-card/95 p-1.5 shadow-md divide-y divide-border/50"
          >
            {searchResults.length === 0 ? (
              searchError === 'rate_limited' ? (
                <p className="px-3 py-2.5 text-xs text-amber-700 dark:text-amber-400">
                  {t('form.searchRateLimited')}
                </p>
              ) : searchError === 'network' ? (
                <p className="px-3 py-2.5 text-xs text-destructive">
                  {t('form.searchError')}
                </p>
              ) : (
                <p className="px-3 py-2.5 text-xs text-muted-foreground">
                  {t('form.noSearchResults')}
                </p>
              )
            ) : (
              <>
                {searchResults.map((item) => (
                  <button
                    key={item.placeId}
                    type="button"
                    onClick={() => handleSelectSearchResult(item)}
                    className="flex w-full items-start justify-between gap-2.5 rounded-md px-3 py-2 text-start text-xs transition-colors hover:bg-primary/6"
                  >
                    <div className="flex min-w-0 flex-1 items-start gap-2">
                      <MapPin className="mt-0.5 size-3.5 shrink-0 text-primary" />
                      <div className="min-w-0 flex-1 space-y-0.5">
                        <p
                          dir="auto"
                          className="truncate font-semibold text-foreground"
                        >
                          {item.address || item.displayName}
                        </p>
                        <p
                          dir="auto"
                          className="line-clamp-2 text-[11px] text-muted-foreground"
                        >
                          {item.displayName}
                        </p>
                      </div>
                    </div>
                    {typeof item.distanceKm === 'number' && (
                      <span
                        dir="ltr"
                        className="mt-0.5 shrink-0 rounded-full bg-primary/8 px-2 py-0.5 font-mono text-[10px] font-medium text-foreground/75"
                      >
                        {formatDistance(item.distanceKm, isArabic)}
                      </span>
                    )}
                  </button>
                ))}

                {searchError !== null && (
                  <p
                    className={
                      searchError === 'rate_limited'
                        ? 'px-3 py-2 text-[11px] text-amber-700 dark:text-amber-400'
                        : 'px-3 py-2 text-[11px] text-destructive'
                    }
                  >
                    {searchError === 'rate_limited'
                      ? t('form.searchRateLimited')
                      : t('form.searchError')}
                  </p>
                )}

                {hasMoreResults && (
                  <div ref={sentinelRef} className="py-2 text-center">
                    {isLoadingMore ? (
                      <div className="inline-flex items-center gap-1.5 text-[11px] text-muted-foreground">
                        <span>{t('form.searchingPlaces')}</span>
                        <Spinner className="size-3.5" />
                      </div>
                    ) : (
                      <div className="h-2" />
                    )}
                  </div>
                )}
              </>
            )}
          </div>
        )}
      </div>

      {/* Interactive MapLibre Map */}
      <div className="relative overflow-hidden rounded-xl border bg-muted">
        <div ref={mapContainerRef} className="h-64 w-full" />
        {hasCoords && (
          <div
            dir="ltr"
            className="pointer-events-none absolute bottom-2 start-2 rounded-md bg-background/90 px-2 py-1 font-mono text-[11px] font-medium text-foreground shadow-xs backdrop-blur-xs"
          >
            {latitude.toFixed(5)}, {longitude.toFixed(5)}
          </div>
        )}
      </div>

      <p className="text-[11px] text-muted-foreground">
        {t('form.clickMapHint')}
      </p>

      {/* Manual Latitude & Longitude Inputs */}
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field data-invalid={Boolean(coordinatesError)}>
          <FieldLabel htmlFor="branch-latitude" className="text-xs">
            {t('form.latitudeLabel')}
          </FieldLabel>
          <Input
            id="branch-latitude"
            type="number"
            step="any"
            dir="ltr"
            value={latInput}
            onChange={(e) => handleManualCoordChange(e.target.value, lngInput)}
            onBlur={() => void handleManualCoordBlur()}
            placeholder={t('form.latitudePlaceholder')}
            className="font-mono text-xs"
          />
        </Field>

        <Field data-invalid={Boolean(coordinatesError)}>
          <FieldLabel htmlFor="branch-longitude" className="text-xs">
            {t('form.longitudeLabel')}
          </FieldLabel>
          <Input
            id="branch-longitude"
            type="number"
            step="any"
            dir="ltr"
            value={lngInput}
            onChange={(e) => handleManualCoordChange(latInput, e.target.value)}
            onBlur={() => void handleManualCoordBlur()}
            placeholder={t('form.longitudePlaceholder')}
            className="font-mono text-xs"
          />
        </Field>
      </div>

      {coordinatesError && (
        <p className="text-xs text-destructive">{coordinatesError}</p>
      )}

      {/* Google Maps URL + Extract */}
      <Field data-invalid={Boolean(googleMapsUrlError)}>
        <FieldLabel htmlFor="branch-google-maps-url" className="text-xs">
          {t('form.googleMapsUrlLabel')}
        </FieldLabel>
        <div className="flex gap-2">
          <div className="relative flex-1">
            <Link2 className="pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground" />
            <Input
              id="branch-google-maps-url"
              dir="ltr"
              value={googleMapsUrl}
              onChange={(e) => onGoogleMapsUrlChange(e.target.value)}
              placeholder={t('form.googleMapsUrlPlaceholder')}
              className="ps-8 text-xs"
            />
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={!googleMapsUrl.trim() || resolveMapUrl.isPending}
            onClick={() => void handleExtractFromGoogleMaps()}
          >
            {resolveMapUrl.isPending ? (
              <>
                {t('form.extractingLocation')}
                <Spinner className="ms-1.5 size-3.5" />
              </>
            ) : (
              t('form.extractLocation')
            )}
          </Button>
        </div>
        {googleMapsUrlError && <FieldError>{googleMapsUrlError}</FieldError>}
      </Field>

      {statusMessage && (
        <p
          className={
            statusMessage.type === 'success'
              ? 'text-xs text-emerald-600 dark:text-emerald-400'
              : 'text-xs text-destructive'
          }
        >
          {statusMessage.text}
        </p>
      )}
    </div>
  )
}
