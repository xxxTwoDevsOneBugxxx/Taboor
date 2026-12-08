import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterAll, afterEach, beforeAll, beforeEach } from 'vitest'
import { useAuthStore } from '#/feature/auth/auth-store'
import i18n from '#/lib/i18n'
import { resetMockRolesStore, rolesServer } from './msw/roles-handlers'
import { resetMockUsersStore, usersHandlers } from './msw/users-handlers'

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
  rolesServer.use(...usersHandlers)
})

afterEach(async () => {
  cleanup()
  rolesServer.resetHandlers()
  resetMockRolesStore()
  resetMockUsersStore()
  seedTestAuth()
  await i18n.changeLanguage('en')
})

afterAll(() => {
  rolesServer.close()
})
