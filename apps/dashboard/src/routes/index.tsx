import { createFileRoute, redirect } from '@tanstack/react-router'
import { useAuthStore } from '#/feature/auth/auth-store'
import { ensureAuthInitialized } from '#/lib/client'
import { isEndUser, isPlatformAdmin } from '#/lib/isPlatformAdmin'

export const Route = createFileRoute('/')({
  beforeLoad: async () => {
    await ensureAuthInitialized()

    const { isAuthenticated, user } = useAuthStore.getState()

    if (!isAuthenticated || isEndUser(user)) {
      throw redirect({ to: '/login' })
    }

    if (isPlatformAdmin(user)) {
      throw redirect({ to: '/plans' })
    }

    throw redirect({ to: '/dashboard' })
  },
  component: () => null,
})
