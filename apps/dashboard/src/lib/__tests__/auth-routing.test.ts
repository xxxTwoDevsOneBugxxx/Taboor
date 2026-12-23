import { describe, expect, it } from 'vitest'
import type { AppUser } from '#/feature/auth/auth-types'
import {
  DASHBOARD_VIEW_PERMISSION,
  PLATFORM_DEFAULT_ROUTE,
  TENANT_DEFAULT_ROUTE,
  getDefaultAuthenticatedRoute,
  getDefaultPlatformRoute,
  getFirstAccessiblePlatformRoute,
  isPlatformPath,
  isTenantPath,
  resolveSafeReturnTo,
  sanitizeRelativeReturnTo,
} from '../auth-routing'

const platformAdminUser: AppUser = {
  id: 'admin-1',
  email: 'admin@taboor.com',
  fullName: 'Taboor Admin',
  role: 'PlatformAdmin',
}

const customPlatformUser: AppUser = {
  id: 'staff-1',
  email: 'staff@taboor.com',
  fullName: 'Support Agent',
  role: 'SupportAgent',
}

const businessTenantUser: AppUser = {
  id: 'tenant-1',
  email: 'owner@clinic.com',
  fullName: 'Clinic Owner',
  role: 'Business',
}

describe('auth-routing', () => {
  describe('workspace path helpers', () => {
    it('recognizes /platform-dashboard as a platform path', () => {
      expect(isPlatformPath('/platform-dashboard')).toBe(true)
      expect(isPlatformPath('/platform-dashboard/overview')).toBe(true)
      expect(isPlatformPath('/plans')).toBe(true)
      expect(isPlatformPath('/dashboard')).toBe(false)
    })

    it('recognizes /dashboard as a tenant path', () => {
      expect(isTenantPath('/dashboard')).toBe(true)
      expect(isTenantPath('/dashboard/queues/active')).toBe(true)
      expect(isTenantPath('/platform-dashboard')).toBe(false)
    })
  })

  describe('default route resolution', () => {
    it('lands Platform Admin with Platform.Dashboard.View on /platform-dashboard', () => {
      const permissions = [DASHBOARD_VIEW_PERMISSION, 'Platform.Plans.View']
      expect(getDefaultPlatformRoute(permissions)).toBe(PLATFORM_DEFAULT_ROUTE)
      expect(
        getDefaultAuthenticatedRoute(platformAdminUser, permissions),
      ).toBe(PLATFORM_DEFAULT_ROUTE)
    })

    it('falls back to first permitted platform route when Platform.Dashboard.View is missing', () => {
      const permissions = ['Platform.Plans.View', 'Platform.Tenants.View']
      expect(getFirstAccessiblePlatformRoute(permissions)).toBe('/tenants')
      expect(getDefaultPlatformRoute(permissions)).toBe('/tenants')
      expect(
        getDefaultAuthenticatedRoute(customPlatformUser, permissions),
      ).toBe('/tenants')
    })

    it('falls back to /platform-dashboard without looping when admin has zero permissions', () => {
      expect(getFirstAccessiblePlatformRoute([])).toBeNull()
      expect(getDefaultPlatformRoute([])).toBe(PLATFORM_DEFAULT_ROUTE)
    })

    it('defaults Platform Admin to /platform-dashboard when permissions are unavailable', () => {
      expect(getDefaultAuthenticatedRoute(platformAdminUser, null)).toBe(
        PLATFORM_DEFAULT_ROUTE,
      )
    })

    it('always lands Business Tenant users on /dashboard', () => {
      expect(
        getDefaultAuthenticatedRoute(businessTenantUser, [
          DASHBOARD_VIEW_PERMISSION,
        ]),
      ).toBe(TENANT_DEFAULT_ROUTE)
    })
  })

  describe('sanitizeRelativeReturnTo', () => {
    it('accepts valid local paths with query and hash', () => {
      expect(sanitizeRelativeReturnTo('/plans?page=2#top')).toBe(
        '/plans?page=2#top',
      )
      expect(sanitizeRelativeReturnTo('/dashboard/queues/active')).toBe(
        '/dashboard/queues/active',
      )
    })

    it('rejects external URLs, protocol-relative URLs, backslashes, and encoded bypasses', () => {
      expect(sanitizeRelativeReturnTo('https://evil.example/plans')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('http://evil.example/dashboard')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('//evil.example/plans')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('///evil.example')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/\\evil.example')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/%2f%2fevil.example')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/%5cevil.example')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('javascript:alert(1)')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('%zz-invalid')).toBeUndefined()
    })

    it('rejects auth routes and API paths to prevent loops', () => {
      expect(sanitizeRelativeReturnTo('/login')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/login?returnTo=/plans')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/set-password')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/reset-password')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/accept-invitation')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/verify-email-change')).toBeUndefined()
      expect(sanitizeRelativeReturnTo('/api/auth/refresh')).toBeUndefined()
    })
  })

  describe('resolveSafeReturnTo', () => {
    it('preserves valid same-workspace returnTo for Platform Admin', () => {
      const permissions = [DASHBOARD_VIEW_PERMISSION, 'Platform.Plans.View']
      expect(
        resolveSafeReturnTo('/plans?tab=active', platformAdminUser, permissions),
      ).toBe('/plans?tab=active')
    })

    it('rejects unauthorized platform returnTo for Platform Admin lacking permission', () => {
      const permissions = ['Platform.Tenants.View']
      expect(
        resolveSafeReturnTo('/plans', customPlatformUser, permissions),
      ).toBe('/tenants')
      expect(
        resolveSafeReturnTo(
          '/platform-dashboard',
          customPlatformUser,
          permissions,
        ),
      ).toBe('/tenants')
    })

    it('rejects cross-workspace /dashboard returnTo for Platform Admin', () => {
      const permissions = [DASHBOARD_VIEW_PERMISSION]
      expect(
        resolveSafeReturnTo('/dashboard', platformAdminUser, permissions),
      ).toBe(PLATFORM_DEFAULT_ROUTE)
      expect(
        resolveSafeReturnTo(
          '/dashboard/queues/active',
          platformAdminUser,
          permissions,
        ),
      ).toBe(PLATFORM_DEFAULT_ROUTE)
    })

    it('preserves valid same-workspace returnTo for Business Tenant', () => {
      expect(
        resolveSafeReturnTo('/dashboard/queues/active?view=list', businessTenantUser),
      ).toBe('/dashboard/queues/active?view=list')
    })

    it('rejects cross-workspace platform returnTo for Business Tenant', () => {
      expect(
        resolveSafeReturnTo('/platform-dashboard', businessTenantUser),
      ).toBe(TENANT_DEFAULT_ROUTE)
      expect(resolveSafeReturnTo('/plans', businessTenantUser)).toBe(
        TENANT_DEFAULT_ROUTE,
      )
      expect(resolveSafeReturnTo('/tenants', businessTenantUser)).toBe(
        TENANT_DEFAULT_ROUTE,
      )
    })

    it('falls back to default landing route when returnTo is external or invalid', () => {
      const permissions = [DASHBOARD_VIEW_PERMISSION]
      expect(
        resolveSafeReturnTo(
          '//evil.example/plans',
          platformAdminUser,
          permissions,
        ),
      ).toBe(PLATFORM_DEFAULT_ROUTE)
      expect(
        resolveSafeReturnTo('https://evil.example', businessTenantUser),
      ).toBe(TENANT_DEFAULT_ROUTE)
    })
  })
})
