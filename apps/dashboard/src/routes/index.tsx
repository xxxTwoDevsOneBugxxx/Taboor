import { createFileRoute, redirect } from '@tanstack/react-router'
import { useAuthStore } from '#/feature/auth/auth-store'
import {
  fetchPlatformPermissionsSafe,
  getDefaultAuthenticatedRoute,
} from '#/lib/auth-routing'
import { ensureAuthInitialized } from '#/lib/client'
import { isEndUser, isPlatformAdmin } from '#/lib/isPlatformAdmin'

export const Route = createFileRoute('/')({
  beforeLoad: async () => {
    await ensureAuthInitialized()

    const { isAuthenticated, user } = useAuthStore.getState()

    if (!isAuthenticated || isEndUser(user)) {
      throw redirect({ to: '/login' })
    }

    const permissions = isPlatformAdmin(user)
      ? await fetchPlatformPermissionsSafe(user)
      : null

    throw redirect({
      to: getDefaultAuthenticatedRoute(user, permissions),
    })
  },
  component: () => null,
})
