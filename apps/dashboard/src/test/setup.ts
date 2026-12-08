import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterAll, afterEach, beforeAll, beforeEach } from 'vitest'
import { useAuthStore } from '#/feature/auth/auth-store'
import i18n from '#/lib/i18n'
import { resetMockRolesStore, rolesServer } from './msw/roles-handlers'
import { resetMockUsersStore, usersHandlers } from './msw/users-handlers'
import { plansHandlers, resetMockPlansStore } from './msw/plans-handlers'

if (typeof globalThis.ResizeObserver === 'undefined') {
  globalThis.ResizeObserver = class ResizeObserver {
    observe() {}
    unobserve() {}
    disconnect() {}
  }
}

if (typeof window.matchMedia !== 'function') {
  Object.defineProperty(window, 'matchMedia', {
    writable: true,
    value: (query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addListener: () => {},
      removeListener: () => {},
      addEventListener: () => {},
      removeEventListener: () => {},
      dispatchEvent: () => false,
    }),
  })
}

const currentLocalStorage = (window as { localStorage?: Partial<Storage> })
  .localStorage
if (typeof currentLocalStorage?.clear !== 'function') {
  const store = new Map<string, string>()
  Object.defineProperty(window, 'localStorage', {
    configurable: true,
    value: {
      getItem: (key: string) => store.get(key) ?? null,
      setItem: (key: string, value: string) => {
        store.set(key, String(value))
      },
      removeItem: (key: string) => {
        store.delete(key)
      },
      clear: () => {
        store.clear()
      },
      key: (index: number) => Array.from(store.keys())[index] ?? null,
      get length() {
        return store.size
      },
    },
  })
}

function seedTestAuth() {
  useAuthStore.getState().setAccessToken('test-jwt-token', {
    id: 'u-1',
    fullName: 'Taboor Admin',
    email: 'admin@taboor.com',
    role: 'PlatformAdmin',
    isEmailConfirmed: true,
  } as never)
}

beforeAll(async () => {
  await i18n.changeLanguage('en')
  seedTestAuth()
  rolesServer.listen()
})

beforeEach(() => {
  rolesServer.use(...usersHandlers, ...plansHandlers)
})

afterEach(async () => {
  cleanup()
  rolesServer.resetHandlers()
  resetMockRolesStore()
  resetMockUsersStore()
  resetMockPlansStore()
  seedTestAuth()
  await i18n.changeLanguage('en')
})

afterAll(() => {
  rolesServer.close()
})
