import { create } from 'zustand'

const ACTIVE_TENANT_STORAGE_KEY = 'taboor_active_tenant_id'

function readStoredTenantId(): string | null {
  if (typeof window === 'undefined') return null
  try {
    return window.localStorage.getItem(ACTIVE_TENANT_STORAGE_KEY)
  } catch {
    return null
  }
}

function writeStoredTenantId(tenantId: string | null): void {
  if (typeof window === 'undefined') return
  try {
    if (tenantId) {
      window.localStorage.setItem(ACTIVE_TENANT_STORAGE_KEY, tenantId)
    } else {
      window.localStorage.removeItem(ACTIVE_TENANT_STORAGE_KEY)
    }
  } catch {
    // Ignore storage errors (e.g., restricted/private mode)
  }
}

interface TenantState {
  activeTenantId: string | null
  setActiveTenantId: (tenantId: string | null) => void
  clearActiveTenant: () => void
}

export const useTenantStore = create<TenantState>((set) => ({
  activeTenantId: readStoredTenantId(),

  setActiveTenantId: (tenantId) => {
    writeStoredTenantId(tenantId)
    set({ activeTenantId: tenantId })
  },

  clearActiveTenant: () => {
    writeStoredTenantId(null)
    set({ activeTenantId: null })
  },
}))
