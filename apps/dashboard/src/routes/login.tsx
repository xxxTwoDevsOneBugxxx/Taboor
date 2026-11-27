import { createFileRoute, redirect } from '@tanstack/react-router'

import BrandPanel from '#/feature/auth/Components/BrandPanel'
import LoginForm from '#/feature/auth/Components/LoginForm'
import { useAuthStore } from '#/feature/auth/auth-store'
import { ensureAuthInitialized } from '#/lib/client'
import { isPlatformAdmin, isEndUser } from '#/lib/isPlatformAdmin'

interface LoginSearch {
  email?: string
  status?: 'password-set' | 'password-reset'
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
  }),

  beforeLoad: async () => {
    await ensureAuthInitialized()

    const { isAuthenticated, user } = useAuthStore.getState()

    if (isAuthenticated) {
      if (isEndUser(user)) {
        useAuthStore.getState().clearAuth()
        return
      }
      throw redirect({
        to: isPlatformAdmin(user) ? '/plans' : '/dashboard',
      })
    }
  },

  component: LoginPage,
})

function LoginPage() {
  const { email, status } = Route.useSearch()

  return (
    <div className="flex h-dvh overflow-hidden">
      <BrandPanel />
      <LoginForm initialEmail={email} status={status} />
    </div>
  )
}
