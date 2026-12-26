import { createFileRoute, redirect } from '@tanstack/react-router'

import BrandPanel from '#/feature/auth/Components/BrandPanel'
import LoginForm from '#/feature/auth/Components/LoginForm'
import { useAuthStore } from '#/feature/auth/auth-store'
import {
  fetchPlatformPermissionsSafe,
  resolveSafeReturnTo,
  sanitizeRelativeReturnTo,
} from '#/lib/auth-routing'
import { ensureAuthInitialized } from '#/lib/client'
import { isEndUser, isPlatformAdmin } from '#/lib/isPlatformAdmin'

interface LoginSearch {
  email?: string
  status?: 'password-set' | 'password-reset'
  returnTo?: string
}

export const Route = createFileRoute('/login')({
  validateSearch: (search: Record<string, unknown>): LoginSearch => ({
    email:
      typeof search.email === 'string' && search.email.trim()
        ? search.email.trim()
        : undefined,
    status:
      search.status === 'password-set' || search.status === 'password-reset'
        ? search.status
        : undefined,
    returnTo: sanitizeRelativeReturnTo(search.returnTo),
  }),

  beforeLoad: async ({ search }) => {
    await ensureAuthInitialized()

    const { isAuthenticated, user } = useAuthStore.getState()

    if (isAuthenticated) {
      if (isEndUser(user)) {
        useAuthStore.getState().clearAuth()
        return
      }
      const permissions = isPlatformAdmin(user)
        ? await fetchPlatformPermissionsSafe(user)
        : null
      throw redirect({
        href: resolveSafeReturnTo(search.returnTo, user, permissions),
      })
    }
  },

  component: LoginPage,
})

function LoginPage() {
  const { email, status, returnTo } = Route.useSearch()

  return (
    <div className="flex h-dvh overflow-hidden">
      <BrandPanel />
      <LoginForm initialEmail={email} status={status} returnTo={returnTo} />
    </div>
  )
}
