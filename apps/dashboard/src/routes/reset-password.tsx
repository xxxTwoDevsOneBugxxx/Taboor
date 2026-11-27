import { createFileRoute, redirect } from '@tanstack/react-router'

import BrandPanel from '#/feature/auth/Components/BrandPanel'
import PasswordFlowForm from '#/feature/auth/Components/PasswordFlowForm'
import { useAuthStore } from '#/feature/auth/auth-store'
import { ensureAuthInitialized } from '#/lib/client'
import { isEndUser, isPlatformAdmin } from '#/lib/isPlatformAdmin'

interface ResetPasswordSearch {
  email?: string
}

export const Route = createFileRoute('/reset-password')({
  validateSearch: (search: Record<string, unknown>): ResetPasswordSearch => ({
    email:
      typeof search.email === 'string' && search.email.trim()
        ? search.email.trim()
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

  component: ResetPasswordPage,
})

function ResetPasswordPage() {
  const { email } = Route.useSearch()

  return (
    <div className="flex h-dvh overflow-hidden">
      <BrandPanel />
      <PasswordFlowForm key="reset" mode="reset" initialEmail={email} />
    </div>
  )
}
