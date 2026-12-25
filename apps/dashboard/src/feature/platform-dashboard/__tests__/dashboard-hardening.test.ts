import { describe, expect, it } from 'vitest'
import {
  buildDashboardQueryKey,
  computePermissionScopeKey,
} from '../hooks/use-platform-dashboard'

describe('Step 07 Dashboard Cache & Permission Scope Hardening', () => {
  it('computePermissionScopeKey is deterministic and order-independent', () => {
    const k1 = computePermissionScopeKey([
      'Platform.Billing.View',
      'Platform.Dashboard.View',
      'Platform.Tenants.View',
    ])
    const k2 = computePermissionScopeKey([
      'Platform.Tenants.View',
      'Platform.Dashboard.View',
      'Platform.Billing.View',
      'Platform.Billing.View',
    ])
    expect(k1).toBe(k2)
  })

  it('computePermissionScopeKey produces distinct keys when permissions change', () => {
    const withBilling = computePermissionScopeKey([
      'Platform.Dashboard.View',
      'Platform.Billing.View',
    ])
    const withoutBilling = computePermissionScopeKey([
      'Platform.Dashboard.View',
    ])
    expect(withBilling).not.toBe(withoutBilling)
    expect(computePermissionScopeKey([])).toBe('none')
    expect(computePermissionScopeKey(null)).toBe('none')
  })

  it('buildDashboardQueryKey isolates cache across user, permScope, env, period, and currency', () => {
    const base = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Live',
      'EGP',
    ])
    const diffUser = buildDashboardQueryKey('summary', 'u2', 'p2-abc', [
      'Last30Days',
      'Live',
      'EGP',
    ])
    const diffPerm = buildDashboardQueryKey('summary', 'u1', 'p1-xyz', [
      'Last30Days',
      'Live',
      'EGP',
    ])
    const diffEnv = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Test',
      'EGP',
    ])
    const diffCurrency = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Live',
      'USD',
    ])
    const diffPeriod = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last7Days',
      'Live',
      'EGP',
    ])

    expect(base).not.toEqual(diffUser)
    expect(base).not.toEqual(diffPerm)
    expect(base).not.toEqual(diffEnv)
    expect(base).not.toEqual(diffCurrency)
    expect(base).not.toEqual(diffPeriod)
  })

  it('A-01: isolates Test Preview cache keys by interactionId across Test -> Live -> Test', () => {
    const testRun1 = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Test',
      'EGP',
      'pdash-id-1',
    ])
    const testRun1Retry = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Test',
      'EGP',
      'pdash-id-1',
    ])
    const liveRun = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Live',
      'EGP',
      'live',
    ])
    const testRun2 = buildDashboardQueryKey('summary', 'u1', 'p2-abc', [
      'Last30Days',
      'Test',
      'EGP',
      'pdash-id-2',
    ])

    expect(testRun1).toEqual(testRun1Retry)
    expect(testRun1).not.toEqual(liveRun)
    expect(testRun1).not.toEqual(testRun2)
    expect(liveRun).not.toEqual(testRun2)
  })
})
