import { createFileRoute, redirect, useLocation } from '@tanstack/react-router'
import { useAuthStore } from '#/feature/auth/auth-store'
import { ensureAuthInitialized } from '#/lib/client'
import { DashboardShell } from '#/components/layout/DashboardShell'
import {
  tenantNavConfig,
  platformNavConfig,
} from '#/components/layout/sidebarConfig'
import {
  fetchPlatformPermissionsSafe,
  getDefaultPlatformRoute,
  isPlatformPath,
  isTenantPath,
  sanitizeRelativeReturnTo,
} from '#/lib/auth-routing'
import { isPlatformAdmin, isEndUser } from '#/lib/isPlatformAdmin'

export const Route = createFileRoute('/_authenticated')({
  beforeLoad: async ({ location }) => {
    await ensureAuthInitialized()

    const { isAuthenticated, user } = useAuthStore.getState()

    if (!isAuthenticated) {
      const safeReturnTo = sanitizeRelativeReturnTo(location.href)
      throw redirect({
        to: '/login',
        search: safeReturnTo ? { returnTo: safeReturnTo } : undefined,
      })
    }

    // End-user mobile accounts ('Customer' / 'User') are not permitted on the web dashboard
    if (isEndUser(user)) {
      useAuthStore.getState().clearAuth()
      throw redirect({ to: '/login' })
    }

    const isPlatformRoute = isPlatformPath(location.pathname)
    const isTenantRoute = isTenantPath(location.pathname)
    const isAdmin = isPlatformAdmin(user)

    // Strict binary workspace isolation: Admin ONLY on platform layout, Business Tenant ONLY on tenant layout
    if (isAdmin && isTenantRoute) {
      const permissions = await fetchPlatformPermissionsSafe(user)
      throw redirect({ to: getDefaultPlatformRoute(permissions) })
    }
    if (!isAdmin && isPlatformRoute) {
      // At this point isAdmin==false means Business Tenant (End-User already handled above)
      throw redirect({ to: '/dashboard' })
    }
  },

  component: AuthenticatedLayout,
})

function AuthenticatedLayout() {
  const pathname = useLocation({
    select: (location) => location.pathname,
  })

  const isPlatformRoute = isPlatformPath(pathname)

  const navConfig = isPlatformRoute ? platformNavConfig : tenantNavConfig

  return (
    <DashboardShell
      navConfig={navConfig}
      isTenantLayout={!isPlatformRoute}
    />
  )
}
