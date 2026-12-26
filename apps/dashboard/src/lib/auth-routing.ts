import {
  PLATFORM_PATHS,
  platformNavConfig,
} from '#/components/layout/sidebarConfig'
import type { NavItem } from '#/components/layout/sidebarConfig'
import type { AppUser } from '#/feature/auth/auth-types'
import { rolesApi } from '#/feature/roles/api/roles-api'
import { isBusinessTenant, isPlatformAdmin } from '#/lib/isPlatformAdmin'

export const DASHBOARD_VIEW_PERMISSION = 'Platform.Dashboard.View'
export const PLATFORM_DEFAULT_ROUTE = '/platform-dashboard'
export const TENANT_DEFAULT_ROUTE = '/dashboard'

const AUTH_ROUTE_PREFIXES = [
  '/login',
  '/set-password',
  '/reset-password',
  '/accept-invitation',
  '/verify-email-change',
  '/api',
]

const LOCAL_ORIGIN = 'http://taboor.local'

export function isPlatformPath(pathname: string): boolean {
  return PLATFORM_PATHS.some(
    (p) => pathname === p || pathname.startsWith(`${p}/`),
  )
}

export function isTenantPath(pathname: string): boolean {
  return pathname === '/dashboard' || pathname.startsWith('/dashboard/')
}

function hasPermissionForNavItem(
  item: NavItem,
  permissions: readonly string[],
): boolean {
  if (item.requiredPermission) {
    return permissions.includes(item.requiredPermission)
  }
  if (item.requiredAnyPermissions && item.requiredAnyPermissions.length > 0) {
    return item.requiredAnyPermissions.some((p) => permissions.includes(p))
  }
  return true
}

export function getFirstAccessiblePlatformRoute(
  permissions: readonly string[],
): string | null {
  for (const section of platformNavConfig) {
    for (const item of section.items) {
      if (item.isFuture) continue
      if (hasPermissionForNavItem(item, permissions)) {
        return item.url
      }
    }
  }
  return null
}

export function getDefaultPlatformRoute(
  permissions?: readonly string[] | null,
): string {
  if (permissions == null) {
    return PLATFORM_DEFAULT_ROUTE
  }
  if (permissions.includes(DASHBOARD_VIEW_PERMISSION)) {
    return PLATFORM_DEFAULT_ROUTE
  }
  return getFirstAccessiblePlatformRoute(permissions) ?? PLATFORM_DEFAULT_ROUTE
}

export function getDefaultAuthenticatedRoute(
  user: AppUser | null,
  permissions?: readonly string[] | null,
): string {
  if (isPlatformAdmin(user)) {
    return getDefaultPlatformRoute(permissions)
  }
  return TENANT_DEFAULT_ROUTE
}

function canAccessPlatformPath(
  pathname: string,
  permissions: readonly string[],
): boolean {
  if (
    pathname === PLATFORM_DEFAULT_ROUTE ||
    pathname.startsWith(`${PLATFORM_DEFAULT_ROUTE}/`)
  ) {
    return permissions.includes(DASHBOARD_VIEW_PERMISSION)
  }

  let bestMatch: NavItem | null = null
  for (const section of platformNavConfig) {
    for (const item of section.items) {
      if (item.isFuture) continue
      if (pathname === item.url || pathname.startsWith(`${item.url}/`)) {
        if (!bestMatch || item.url.length > bestMatch.url.length) {
          bestMatch = item
        }
      }
    }
  }

  if (!bestMatch) {
    return true
  }

  return hasPermissionForNavItem(bestMatch, permissions)
}

function hasControlCharsOrBackslash(value: string): boolean {
  if (value.includes('\\')) return true
  for (let i = 0; i < value.length; i++) {
    const code = value.charCodeAt(i)
    if (code <= 0x1f || code === 0x7f) {
      return true
    }
  }
  return false
}

export function sanitizeRelativeReturnTo(raw: unknown): string | undefined {
  if (typeof raw !== 'string') return undefined
  const trimmed = raw.trim()
  if (!trimmed) return undefined
  if (!trimmed.startsWith('/') || trimmed.startsWith('//')) return undefined
  if (hasControlCharsOrBackslash(trimmed)) return undefined

  let decoded = trimmed
  for (let i = 0; i < 2; i++) {
    try {
      const next = decodeURIComponent(decoded)
      if (hasControlCharsOrBackslash(next)) return undefined
      if (!next.startsWith('/') || next.startsWith('//')) return undefined
      if (/^[a-zA-Z][a-zA-Z0-9+.-]*:/.test(next)) return undefined
      if (next === decoded) break
      decoded = next
    } catch {
      return undefined
    }
  }

  let parsed: URL
  try {
    parsed = new URL(trimmed, LOCAL_ORIGIN)
  } catch {
    return undefined
  }

  if (parsed.origin !== LOCAL_ORIGIN) return undefined

  const pathname = parsed.pathname
  if (
    AUTH_ROUTE_PREFIXES.some(
      (prefix) => pathname === prefix || pathname.startsWith(`${prefix}/`),
    )
  ) {
    return undefined
  }

  return `${parsed.pathname}${parsed.search}${parsed.hash}`
}

export function resolveSafeReturnTo(
  raw: unknown,
  user: AppUser | null,
  permissions?: readonly string[] | null,
): string {
  const fallback = getDefaultAuthenticatedRoute(user, permissions)
  const sanitized = sanitizeRelativeReturnTo(raw)
  if (!sanitized || !user) return fallback

  let parsed: URL
  try {
    parsed = new URL(sanitized, LOCAL_ORIGIN)
  } catch {
    return fallback
  }

  if (isPlatformAdmin(user)) {
    if (!isPlatformPath(parsed.pathname)) {
      return fallback
    }
    if (
      permissions != null &&
      !canAccessPlatformPath(parsed.pathname, permissions)
    ) {
      return fallback
    }
    return sanitized
  }

  if (isBusinessTenant(user)) {
    if (!isTenantPath(parsed.pathname)) {
      return fallback
    }
    return sanitized
  }

  return fallback
}

export async function fetchPlatformPermissionsSafe(
  user: AppUser | null,
): Promise<string[] | null> {
  if (!isPlatformAdmin(user)) return null
  try {
    return await rolesApi.getMyPermissions()
  } catch {
    return null
  }
}
