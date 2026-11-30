import * as maplibregl from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { useEffect, useMemo, useRef } from 'react'
import type { Branch } from '#/feature/branches/branches-types'
import {
  DEFAULT_MAP_CENTER,
  MAP_STYLE_URL,
} from '#/feature/branches/utils/location-helpers'

interface TenantBranchesMapProps {
  branches: Branch[]
  selectedBranchId: string | null
  onSelectBranch: (branchId: string) => void
}

interface MarkerEntry {
  branch: Branch
  marker: maplibregl.Marker
  popup: maplibregl.Popup
}

export function TenantBranchesMap({
  branches,
  selectedBranchId,
  onSelectBranch,
}: TenantBranchesMapProps) {
  const containerRef = useRef<HTMLDivElement | null>(null)
  const mapRef = useRef<maplibregl.Map | null>(null)
  const markersRef = useRef<Map<string, MarkerEntry>>(new Map())

  const onSelectBranchRef = useRef(onSelectBranch)
  onSelectBranchRef.current = onSelectBranch

  const mappedBranches = useMemo(
    () =>
      branches.filter(
        (b): b is Branch & { latitude: number; longitude: number } =>
          typeof b.latitude === 'number' && typeof b.longitude === 'number',
      ),
    [branches],
  )

  useEffect(() => {
    const container = containerRef.current
    if (!container || mappedBranches.length === 0) return

    const first = mappedBranches[0]
    const map = new maplibregl.Map({
      container,
      style: MAP_STYLE_URL,
      center: [first.longitude, first.latitude] as [number, number],
      zoom: 14,
      attributionControl: false,
    })

    map.addControl(
      new maplibregl.NavigationControl({ showCompass: false }),
      'top-right',
    )

    map.on('load', () => {
      map.resize()
    })

    const resizeTimer = window.setTimeout(() => {
      map.resize()
    }, 150)

    mapRef.current = map

    return () => {
      window.clearTimeout(resizeTimer)
      markersRef.current.forEach((entry) => {
        entry.popup.remove()
        entry.marker.remove()
      })
      markersRef.current.clear()
      map.remove()
      mapRef.current = null
    }
    // Re-create only if mapped availability toggles from 0 to >0 or back
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mappedBranches.length > 0])

  useEffect(() => {
    const map = mapRef.current
    if (!map) return

    markersRef.current.forEach((entry) => {
      entry.popup.remove()
      entry.marker.remove()
    })
    markersRef.current.clear()

    if (mappedBranches.length === 0) return

    const bounds = new maplibregl.LngLatBounds()

    mappedBranches.forEach((branch) => {
      const popup = new maplibregl.Popup({
        offset: 22,
        closeButton: false,
        className: 'text-xs font-medium text-foreground',
      }).setText(branch.name)

      const marker = new maplibregl.Marker({
        color: branch.isActive ? '#0d9488' : '#94a3b8',
      })
        .setLngLat([branch.longitude, branch.latitude])
        .setPopup(popup)
        .addTo(map)

      marker.getElement().style.cursor = 'pointer'
      marker.getElement().addEventListener('click', (e) => {
        e.stopPropagation()
        onSelectBranchRef.current(branch.id)
      })

      markersRef.current.set(branch.id, { branch, marker, popup })
      bounds.extend([branch.longitude, branch.latitude])
    })

    if (mappedBranches.length === 1) {
      map.jumpTo({
        center: [
          mappedBranches[0].longitude ?? DEFAULT_MAP_CENTER[0],
          mappedBranches[0].latitude ?? DEFAULT_MAP_CENTER[1],
        ],
        zoom: 14,
      })
    } else {
      map.fitBounds(bounds, {
        padding: 48,
        maxZoom: 15,
        duration: 0,
      })
    }
  }, [mappedBranches])

  useEffect(() => {
    const map = mapRef.current
    if (!map || !selectedBranchId) return

    const entry = markersRef.current.get(selectedBranchId)
    if (!entry) return

    markersRef.current.forEach((item, id) => {
      if (id !== selectedBranchId && item.popup.isOpen()) {
        item.popup.remove()
      }
    })

    map.flyTo({
      center: [entry.branch.longitude!, entry.branch.latitude!],
      zoom: 15,
      essential: true,
    })

    if (!entry.popup.isOpen()) {
      entry.marker.togglePopup()
    }
  }, [selectedBranchId])

  if (mappedBranches.length === 0) {
    return null
  }

  return (
    <div className="overflow-hidden rounded-lg border bg-muted">
      <div ref={containerRef} className="h-52 w-full" />
    </div>
  )
}
