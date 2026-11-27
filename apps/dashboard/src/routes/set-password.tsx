import { createFileRoute, redirect } from '@tanstack/react-router'

import BrandPanel from '#/feature/auth/Components/BrandPanel'
import PasswordFlowForm from '#/feature/auth/Components/PasswordFlowForm'
import { useAuthStore } from '#/feature/auth/auth-store'
import { ensureAuthInitialized } from '#/lib/client'
import { isEndUser, isPlatformAdmin } from '#/lib/isPlatformAdmin'

interface SetPasswordSearch {
  email?: string
  code?: string
}

export const Route = createFileRoute('/set-password')({
  validateSearch: (search: Record<string, unknown>): SetPasswordSearch => ({
    email:
      typeof search.email === 'string' && search.email.trim()
        ? search.email.trim()
        : undefined,
    code:
      typeof search.code === 'string' && search.code.trim()
        ? search.code.trim()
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

  component: SetPasswordPage,
})

function SetPasswordPage() {
  const { email, code } = Route.useSearch()

  return (
    <div className="flex h-dvh overflow-hidden">
      <BrandPanel />
      <PasswordFlowForm
        key="set"
        mode="set"
        initialEmail={email}
        initialCode={code}
      />
    </div>
  )
}
