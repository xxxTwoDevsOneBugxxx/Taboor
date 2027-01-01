import * as React from 'react'
import { historyApi } from '../api/history-api'
import type { RecordHistoryViewPayload } from '../history-types'

const RELOAD_STORAGE_PREFIX = 'taboor:intentional-view:'
const handledInitialReloadKeys = new Set<string>()

function isBrowserReloadNavigation(): boolean {
  const perf =
    typeof window !== 'undefined' ? window.performance : globalThis.performance
  if (!perf || typeof perf.getEntriesByType !== 'function') {
    return false
  }
  const navEntry = perf.getEntriesByType('navigation')[0] as
    | PerformanceNavigationTiming
    | undefined
  return navEntry?.type === 'reload'
}

export interface IntentionalViewTrackingOptions {
  /**
   * When true, skips recording a duplicate page-visit view if the browser was just
   * refreshed (F5 / reload) on a page already recorded in this tab's sessionStorage.
   */
  skipOnReload?: boolean
}

/**
 * Records a single intentional view event per logical interaction (e.g., opening a detail dialog
 * or navigating to a module list) without causing React StrictMode duplicates or History self-refresh loops.
 */
export function useIntentionalViewTracking(
  enabled: boolean,
  payload: Omit<RecordHistoryViewPayload, 'interactionId'> | null,
  interactionKey: string | null,
  options?: IntentionalViewTrackingOptions,
) {
  const recordedKeysRef = React.useRef<Set<string>>(new Set())
  const skipOnReload = options?.skipOnReload ?? false

  React.useEffect(() => {
    if (!enabled || !payload || !interactionKey) {
      return
    }

    if (recordedKeysRef.current.has(interactionKey)) {
      return
    }

    if (skipOnReload && typeof window !== 'undefined') {
      const storageKey = `${RELOAD_STORAGE_PREFIX}${interactionKey}`
      let alreadyRecordedInTab = false
      try {
        alreadyRecordedInTab =
          window.sessionStorage.getItem(storageKey) === window.location.pathname
      } catch {
        alreadyRecordedInTab = false
      }

      if (
        alreadyRecordedInTab &&
        isBrowserReloadNavigation() &&
        !handledInitialReloadKeys.has(interactionKey)
      ) {
        handledInitialReloadKeys.add(interactionKey)
        recordedKeysRef.current.add(interactionKey)
        return
      }

      handledInitialReloadKeys.add(interactionKey)
      try {
        window.sessionStorage.setItem(storageKey, window.location.pathname)
      } catch {
        // Ignore storage quota / privacy mode errors.
      }
    }

    recordedKeysRef.current.add(interactionKey)
    const interactionId =
      typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? `${interactionKey}:${crypto.randomUUID()}`
        : `${interactionKey}:${Date.now()}`

    void historyApi
      .recordView({
        ...payload,
        interactionId,
      })
      .catch(() => {
        // Intentional view telemetry must never break or block the primary UI flow.
      })
  }, [enabled, interactionKey, payload, skipOnReload])
}
